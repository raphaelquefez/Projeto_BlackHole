using System.Diagnostics;
using System.IO;
using System.Runtime.Intrinsics.X86;
using System.Text;
using BlackHole.App.Models;
using NAudio.Wave;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace BlackHole.App.Services;

/// <summary>
/// Serviço Singleton totalmente desacoplado do KoboldCpp para transcrição de voz local via Whisper.net (.bin + Vulkan/CPU/NoAvx).
/// Suporta dois perfis (Small Default em Standby e Large-v3-Turbo Default em Efêmero) e gravação 100% em RAM via NAudio.
/// </summary>
public sealed class WhisperService : IDisposable
{
    private const int SampleRate = 16000;
    private const int BitsPerSample = 16;
    private const int Channels = 1;

    private readonly VoiceConfigService _config;
    private readonly VramGuardService _vramGuard;
    private readonly VoiceHistoryLogger _historyLogger;

    private readonly SemaphoreSlim _engineGate = new(1, 1);
    private readonly Lock _audioLock = new();

    private WaveInEvent? _waveIn;
    private MemoryStream? _pcmBuffer;
    private Stopwatch? _recordingWatch;
    private TaskCompletionSource<bool>? _recordingStoppedTcs;
    private string _currentOrigin = "Chat";

    private WhisperFactory? _factory;
    private string? _loadedModelFullPath;
    private bool _loadedOnGpu;
    private WhisperProfileKind? _loadedProfile;

    public bool IsRecording { get; private set; }
    public bool IsTranscribing { get; private set; }
    public bool IsModelLoaded => _factory is not null;
    public string? LoadedModelLabel => _loadedModelFullPath is not null ? Path.GetFileName(_loadedModelFullPath) : null;
    public WhisperProfileKind? LoadedProfile => _loadedProfile;
    public string ActiveBackendLabel => _factory is null
        ? "Descarregado"
        : $"{(_loadedProfile == WhisperProfileKind.LargeV3Turbo ? "Large-v3-Turbo" : "Small")} • {(_loadedOnGpu ? "GPU" : "CPU")} ({RuntimeOptions.LoadedLibrary?.ToString() ?? "Auto"})";

    public float CurrentInputLevel { get; private set; }
    public string LastTranscription { get; private set; } = string.Empty;
    public string? LastError { get; private set; }
    public string? LastVramNote { get; private set; }
    public TimeSpan LastTranscriptionElapsed { get; private set; }

    public event Action? OnStateChanged;
    public event Action<string, string>? OnTranscriptionCompleted;

    public WhisperService(
        VoiceConfigService config,
        VramGuardService vramGuard,
        VoiceHistoryLogger historyLogger)
    {
        _config = config;
        _vramGuard = vramGuard;
        _historyLogger = historyLogger;
    }

    public IReadOnlyList<AudioDeviceOption> GetInputDevices()
    {
        var devices = new List<AudioDeviceOption> { new(-1, "Padrão do Windows") };
        try
        {
            var count = WaveInEvent.DeviceCount;
            for (var i = 0; i < count; i++)
            {
                var caps = WaveInEvent.GetCapabilities(i);
                devices.Add(new AudioDeviceOption(i, caps.ProductName));
            }
        }
        catch
        {
        }
        return devices;
    }

    public async Task<(bool Ok, string Message)> PreloadActiveModelAsync(CancellationToken cancellationToken = default)
    {
        if (_config.Settings.ActiveWhisperMemoryMode == VoiceMemoryMode.Ephemeral)
        {
            return (false, "O perfil ativo está em modo Efêmero — ele sobe e libera a VRAM automaticamente sob demanda.");
        }

        await _engineGate.WaitAsync(cancellationToken);
        try
        {
            var (ok, msg) = await EnsureModelLoadedLockedAsync(cancellationToken);
            NotifyStateChanged();
            return (ok, msg);
        }
        finally
        {
            _engineGate.Release();
        }
    }

    public async Task UnloadModelAsync()
    {
        await _engineGate.WaitAsync();
        try
        {
            UnloadModelLocked();
            NotifyStateChanged();
        }
        finally
        {
            _engineGate.Release();
        }
    }

    public bool StartRecording(string origin = "Chat")
    {
        if (IsRecording || IsTranscribing)
        {
            return false;
        }

        LastError = null;
        _currentOrigin = origin;

        try
        {
            lock (_audioLock)
            {
                _pcmBuffer?.Dispose();
                _pcmBuffer = new MemoryStream(capacity: SampleRate * 2 * 15);
            }

            _recordingStoppedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var settings = _config.Settings;

            var waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, BitsPerSample, Channels),
                BufferMilliseconds = 50
            };

            if (settings.InputDeviceNumber >= 0 && settings.InputDeviceNumber < WaveInEvent.DeviceCount)
            {
                waveIn.DeviceNumber = settings.InputDeviceNumber;
            }

            waveIn.DataAvailable += HandleWaveDataAvailable;
            waveIn.RecordingStopped += HandleRecordingStopped;

            _waveIn = waveIn;
            _recordingWatch = Stopwatch.StartNew();
            waveIn.StartRecording();

            IsRecording = true;
            CurrentInputLevel = 0f;

            var profileLabel = settings.ActiveWhisperProfile == WhisperProfileKind.SmallFast
                ? "Small"
                : "Large-v3-Turbo";

            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Listening,
                $"Ouvindo ({profileLabel})...",
                origin == "Global" ? "Aperte o atalho ou Parar para transcrever e colar" : "Clique em Parar para finalizar e transcrever",
                CanStop: true,
                CanReplay: false,
                AudioLevel: 0f));

            NotifyStateChanged();
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"Falha ao abrir microfone: {ex.Message}";
            CleanupRecorder();
            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Error,
                "Erro no microfone",
                ex.Message,
                CanStop: false,
                CanReplay: false));
            NotifyStateChanged();
            return false;
        }
    }

    /// <summary>
    /// Encerra a gravação preservando tudo que foi captado e executa a transcrição imediatamente.
    /// (Parar nunca cancela/apaga o ditado — entrega o que foi falado até o momento.)
    /// </summary>
    public async Task<(bool Ok, string Text, string? Error)> StopRecordingAndTranscribeAsync(CancellationToken cancellationToken = default)
    {
        if (!IsRecording)
        {
            return (false, string.Empty, "Nenhuma gravação ativa.");
        }

        var origin = _currentOrigin;
        var audioDuration = _recordingWatch?.Elapsed ?? TimeSpan.Zero;
        _recordingWatch?.Stop();

        try
        {
            _waveIn?.StopRecording();
            if (_recordingStoppedTcs is not null)
            {
                using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await _recordingStoppedTcs.Task.WaitAsync(waitCts.Token);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }
        catch
        {
        }
        finally
        {
            IsRecording = false;
            CurrentInputLevel = 0f;
            CleanupRecorder();
        }

        byte[] pcmBytes;
        lock (_audioLock)
        {
            pcmBytes = _pcmBuffer?.ToArray() ?? [];
            _pcmBuffer?.Dispose();
            _pcmBuffer = null;
        }

        if (pcmBytes.Length < SampleRate / 5) // menos de ~0.1s
        {
            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Idle, "Ditado muito curto", string.Empty, false, false));
            NotifyStateChanged();
            return (false, string.Empty, "Áudio capturado foi muito curto para transcrição.");
        }

        var samples = ConvertPcm16ToFloat32(pcmBytes);
        return await TranscribeSamplesAsync(samples, audioDuration, origin, cancellationToken);
    }

    public void DiscardRecording()
    {
        if (!IsRecording)
        {
            return;
        }

        try
        {
            _waveIn?.StopRecording();
        }
        catch
        {
        }
        finally
        {
            IsRecording = false;
            CurrentInputLevel = 0f;
            CleanupRecorder();
            lock (_audioLock)
            {
                _pcmBuffer?.Dispose();
                _pcmBuffer = null;
            }
            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Idle, "Voz em Standby", string.Empty, false, false));
            NotifyStateChanged();
        }
    }

    private async Task<(bool Ok, string Text, string? Error)> TranscribeSamplesAsync(
        float[] samples,
        TimeSpan audioDuration,
        string origin,
        CancellationToken cancellationToken)
    {
        var settings = _config.Settings;
        var profile = settings.ActiveWhisperProfile;
        var profileLabel = profile == WhisperProfileKind.SmallFast ? "Small" : "Large-v3-Turbo";
        var memoryMode = settings.ActiveWhisperMemoryMode;

        IsTranscribing = true;
        LastError = null;
        _config.PublishOverlayStatus(new VoiceOverlayStatus(
            VoiceOverlayState.Transcribing,
            $"Transcrevendo ({profileLabel})...",
            memoryMode == VoiceMemoryMode.Ephemeral ? "Modo Efêmero (libera VRAM ao concluir)" : "Modo Standby na VRAM",
            CanStop: false,
            CanReplay: false));
        NotifyStateChanged();

        var sw = Stopwatch.StartNew();
        await _engineGate.WaitAsync(cancellationToken);
        try
        {
            var (loaded, loadMessage) = await EnsureModelLoadedLockedAsync(cancellationToken);
            if (!loaded || _factory is null)
            {
                LastError = loadMessage;
                _config.PublishOverlayStatus(new VoiceOverlayStatus(
                    VoiceOverlayState.Error,
                    "Modelo Whisper indisponível",
                    loadMessage,
                    CanStop: false,
                    CanReplay: false));
                return (false, string.Empty, loadMessage);
            }

            var builder = _factory.CreateBuilder();
            if (!string.IsNullOrWhiteSpace(settings.WhisperLanguage) &&
                !settings.WhisperLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                builder = builder.WithLanguage(settings.WhisperLanguage.Trim());
            }
            else
            {
                builder = builder.WithLanguageDetection();
            }

            if (settings.WhisperThreads > 0)
            {
                builder = builder.WithThreads(settings.WhisperThreads);
            }

            var sb = new StringBuilder();
            await using var processor = builder.Build();
            await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
            {
                if (!string.IsNullOrWhiteSpace(segment.Text))
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(segment.Text.Trim());
                }
            }

            sw.Stop();
            LastTranscriptionElapsed = sw.Elapsed;
            var finalText = sb.ToString().Trim();
            LastTranscription = finalText;

            if (settings.EnableWhisperHistoryLog && !string.IsNullOrWhiteSpace(finalText))
            {
                await _historyLogger.AppendWhisperAsync(
                    settings.WhisperHistoryLogPath,
                    origin,
                    profileLabel,
                    Path.GetFileName(_loadedModelFullPath ?? settings.ActiveWhisperModelPath),
                    audioDuration,
                    finalText,
                    cancellationToken);
            }

            if (memoryMode == VoiceMemoryMode.Ephemeral)
            {
                UnloadModelLocked();
            }

            // Oculta automaticamente a pílula flutuante assim que a transcrição termina
            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Idle,
                string.Empty,
                string.Empty,
                CanStop: false,
                CanReplay: false));

            if (!string.IsNullOrWhiteSpace(finalText))
            {
                OnTranscriptionCompleted?.Invoke(finalText, origin);
            }

            return (true, finalText, null);
        }
        catch (Exception ex)
        {
            LastError = $"Erro na transcrição Whisper: {ex.Message}";
            if (memoryMode == VoiceMemoryMode.Ephemeral)
            {
                UnloadModelLocked();
            }

            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Error,
                "Falha no Whisper",
                ex.Message,
                CanStop: false,
                CanReplay: false));

            return (false, string.Empty, LastError);
        }
        finally
        {
            IsTranscribing = false;
            _engineGate.Release();
            _vramGuard.ReadSnapshot(settings.WhisperGpuDevice);
            NotifyStateChanged();
        }
    }

    private async Task<(bool Ok, string Message)> EnsureModelLoadedLockedAsync(CancellationToken cancellationToken)
    {
        var settings = _config.Settings;
        var fullPath = _config.ResolvePath(settings.ActiveWhisperModelPath);
        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
        {
            return (false, $"Arquivo de modelo Whisper não encontrado: '{settings.ActiveWhisperModelPath}'. Baixe um .bin (ex: ggml-small.bin) e coloque em Models/.");
        }

        var wantGpu = settings.WhisperComputeDevice == VoiceComputeDevice.AutoGpu;
        if (_factory is not null &&
            string.Equals(_loadedModelFullPath, fullPath, StringComparison.OrdinalIgnoreCase) &&
            _loadedOnGpu == wantGpu &&
            _loadedProfile == settings.ActiveWhisperProfile)
        {
            return (true, "Modelo Whisper já ativo em Standby.");
        }

        // Descarrega modelo anterior antes de subir outro perfil para não duplicar VRAM
        UnloadModelLocked();

        // Estimativa realista de VRAM (pesos + buffers + tokenizers)
        var estimatedVramMb = settings.ActiveWhisperProfile == WhisperProfileKind.LargeV3Turbo ? 1150 : 850;
        var useGpu = wantGpu;

        if (useGpu)
        {
            var (_, recommendCpu, vramNote) = await _vramGuard.CheckHeadroomAsync(
                estimatedVramMb,
                settings,
                settings.WhisperGpuDevice,
                cancellationToken);
            LastVramNote = vramNote;

            if (recommendCpu)
            {
                useGpu = false;
            }
        }
        else
        {
            LastVramNote = "Executando em modo CPU por configuração.";
        }

        // Proteção contra 0xC000001D (STATUS_ILLEGAL_INSTRUCTION) em CPUs sem AVX2/FMA (ex: Core i5-3470 / Xeon DDR3)
        var cpuSupportsAvx2 = Avx2.IsSupported && Fma.IsSupported;
        var vulkanNoAvxPatched = !cpuSupportsAvx2 && EnsureNoAvxSafeVulkanRuntime();

        if (RuntimeOptions.LoadedLibrary is null)
        {
            if (useGpu && (cpuSupportsAvx2 || vulkanNoAvxPatched))
            {
                RuntimeOptions.RuntimeLibraryOrder = cpuSupportsAvx2
                    ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx]
                    : [RuntimeLibrary.Vulkan, RuntimeLibrary.CpuNoAvx];
            }
            else
            {
                RuntimeOptions.RuntimeLibraryOrder = cpuSupportsAvx2
                    ? [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx]
                    : [RuntimeLibrary.CpuNoAvx];
            }
        }

        try
        {
            var options = new WhisperFactoryOptions
            {
                UseGpu = useGpu && (cpuSupportsAvx2 || vulkanNoAvxPatched),
                GpuDevice = settings.WhisperGpuDevice,
                UseFlashAttention = settings.WhisperFlashAttention
            };

            _factory = await Task.Run(() => WhisperFactory.FromPath(fullPath, options), cancellationToken);
            _loadedModelFullPath = fullPath;
            _loadedOnGpu = options.UseGpu;
            _loadedProfile = settings.ActiveWhisperProfile;
            _vramGuard.ReadSnapshot(settings.WhisperGpuDevice);
            return (true, $"Whisper carregado ({ActiveBackendLabel}).");
        }
        catch (Exception ex) when (useGpu)
        {
            // Fallback seguro para CPU caso o driver Vulkan falhe na alocação
            LastVramNote = $"Fallback automático para CPU após erro na GPU: {ex.Message}";
            var cpuOptions = new WhisperFactoryOptions
            {
                UseGpu = false,
                UseFlashAttention = false
            };
            _factory = await Task.Run(() => WhisperFactory.FromPath(fullPath, cpuOptions), cancellationToken);
            _loadedModelFullPath = fullPath;
            _loadedOnGpu = false;
            _loadedProfile = settings.ActiveWhisperProfile;
            return (true, "Whisper carregado em CPU (fallback).");
        }
    }

    /// <summary>
    /// Em CPUs sem AVX2/FMA (ex: Intel 3ª Geração / DDR3), a ggml-cpu-whisper.dll empacotada dentro de
    /// runtimes/vulkan/win-x64 dispara 0xC000001D. Substituí-la pela versão noavx libera aceleração total
    /// na GPU via Vulkan sem derrubar o processo.
    /// </summary>
    private static bool EnsureNoAvxSafeVulkanRuntime()
    {
        try
        {
            var baseDir = AppContext.BaseDirectory;
            var noAvxCpuDll = Path.Combine(baseDir, "runtimes", "noavx", "win-x64", "ggml-cpu-whisper.dll");
            var vulkanCpuDll = Path.Combine(baseDir, "runtimes", "vulkan", "win-x64", "ggml-cpu-whisper.dll");

            if (!File.Exists(noAvxCpuDll) || !File.Exists(vulkanCpuDll))
            {
                return false;
            }

            var srcInfo = new FileInfo(noAvxCpuDll);
            var dstInfo = new FileInfo(vulkanCpuDll);
            if (srcInfo.Length != dstInfo.Length)
            {
                var backupPath = vulkanCpuDll + ".avx2.bak";
                if (!File.Exists(backupPath))
                {
                    File.Copy(vulkanCpuDll, backupPath, overwrite: false);
                }
                File.Copy(noAvxCpuDll, vulkanCpuDll, overwrite: true);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private void UnloadModelLocked()
    {
        if (_factory is not null)
        {
            try
            {
                _factory.Dispose();
            }
            catch
            {
            }
            _factory = null;
        }

        _loadedModelFullPath = null;
        _loadedProfile = null;
        _loadedOnGpu = false;
    }

    private void HandleWaveDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0)
        {
            return;
        }

        lock (_audioLock)
        {
            _pcmBuffer?.Write(e.Buffer, 0, e.BytesRecorded);
        }

        // Calcula pico simples (0..1) para feedback visual
        float maxSample = 0f;
        for (var i = 0; i + 1 < e.BytesRecorded; i += 2)
        {
            var sample = Math.Abs(BitConverter.ToInt16(e.Buffer, i) / 32768f);
            if (sample > maxSample) maxSample = sample;
        }

        CurrentInputLevel = maxSample;
    }

    private void HandleRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _recordingStoppedTcs?.TrySetResult(true);
    }

    private void CleanupRecorder()
    {
        if (_waveIn is not null)
        {
            _waveIn.DataAvailable -= HandleWaveDataAvailable;
            _waveIn.RecordingStopped -= HandleRecordingStopped;
            try
            {
                _waveIn.Dispose();
            }
            catch
            {
            }
            _waveIn = null;
        }
    }

    private static float[] ConvertPcm16ToFloat32(byte[] pcmBytes)
    {
        var sampleCount = pcmBytes.Length / 2;
        var samples = new float[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            samples[i] = BitConverter.ToInt16(pcmBytes, i * 2) / 32768f;
        }
        return samples;
    }

    private void NotifyStateChanged() => OnStateChanged?.Invoke();

    public void Dispose()
    {
        DiscardRecording();
        UnloadModelLocked();
        _engineGate.Dispose();
    }
}
