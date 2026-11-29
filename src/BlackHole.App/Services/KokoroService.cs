using System.IO;
using System.Text.RegularExpressions;
using BlackHole.App.Models;
using KokoroSharp;
using NAudio.Wave;

namespace BlackHole.App.Services;

/// <summary>
/// Orquestrador Singleton do Kokoro FP32 (ONNX CPU universal: 0 MB de VRAM, Intel/NVIDIA/Full AMD).
/// Delega DSP/Player/WAV ao KokoroAudioPlayer e inferência/Voice Mixer ao KokoroSharpOnnxEngine.
/// </summary>
public sealed class KokoroService : IDisposable
{
    private static readonly Regex MarkdownNoiseRegex = new(
        @"```[\s\S]*?```|`([^`]+)`|\*\*([^*]+)\*\*|\*([^*]+)\*|#{1,6}\s*|\[([^\]]+)\]\([^\)]+\)",
        RegexOptions.Compiled);

    private readonly VoiceConfigService _config;
    private readonly VramGuardService _vramGuard;
    private readonly VoiceHistoryLogger _historyLogger;
    private readonly KokoroAudioPlayer _player = new();
    private readonly SemaphoreSlim _engineGate = new(1, 1);

    private IKokoroEngine? _engine;
    private bool _loadedDisableMemPattern;
    private bool _loadedDisableCpuArena;
    private int _loadedCpuThreads;
    private CancellationTokenSource? _activeSpeakCts;

    public bool IsModelLoaded => _engine is not null;
    public bool IsSynthesizing { get; private set; }
    public bool IsSpeaking => _player.IsPlaying;
    public bool IsPaused => _player.IsPaused;
    public bool IsDownloadingModel { get; private set; }
    public float DownloadProgress { get; private set; }
    public bool HasReplayableAudio => _player.HasAudio || !string.IsNullOrWhiteSpace(LastSpokenText);
    public bool HasExportableWav => _player.HasAudio;
    public double CurrentPositionSeconds => _player.CurrentPositionSeconds;
    public double TotalDurationSeconds => _player.TotalDurationSeconds;

    public string LastSpokenText { get; private set; } = string.Empty;
    public string LastSpokenOrigin { get; private set; } = string.Empty;
    public string ActiveProgressLabel { get; private set; } = string.Empty;
    public string? LastError { get; private set; }
    public string ActiveBackendLabel => _engine is null
        ? "Descarregado"
        : (_engine.UsingCuda
            ? "CUDA GPU FP32"
            : $"ONNX CPU FP32 ({_engine.ThreadsUsed}T • 0 MB VRAM)");

    public event Action? OnStateChanged;

    public KokoroService(
        VoiceConfigService config,
        VramGuardService vramGuard,
        VoiceHistoryLogger historyLogger)
    {
        _config = config;
        _vramGuard = vramGuard;
        _historyLogger = historyLogger;
        _player.OnPlaybackStateChanged += NotifyStateChanged;
    }

    public IReadOnlyList<string> GetAvailableVoices() => KokoroSharpOnnxEngine.GetAvailableVoiceNames();

    public IReadOnlyList<AudioDeviceOption> GetOutputDevices()
    {
        var devices = new List<AudioDeviceOption> { new(-1, "Padrão do Windows") };
        try
        {
            var count = WaveOut.DeviceCount;
            for (var i = 0; i < count; i++)
            {
                devices.Add(new AudioDeviceOption(i, WaveOut.GetCapabilities(i).ProductName));
            }
        }
        catch
        {
        }
        return devices;
    }

    public async Task<(bool Ok, string Message)> PreloadModelAsync(CancellationToken cancellationToken = default)
    {
        if (_config.Settings.KokoroMemoryMode == VoiceMemoryMode.Ephemeral)
        {
            return (false, "Kokoro está em modo Efêmero — ele carrega e libera a memória automaticamente sob demanda.");
        }

        await _engineGate.WaitAsync(cancellationToken);
        try
        {
            var (ok, msg) = await EnsureEngineLoadedLockedAsync(cancellationToken);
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
            UnloadEngineLocked();
            NotifyStateChanged();
        }
        finally
        {
            _engineGate.Release();
        }
    }

    public (bool Ok, string Message, string? CreatedVoiceName) SaveCurrentVoiceMix(string customName)
    {
        try
        {
            var s = _config.Settings;
            var created = KokoroSharpOnnxEngine.ExportMixedVoice(
                s.KokoroVoiceMixA, s.KokoroVoiceMixB, s.KokoroVoiceMixRatioA, customName);
            return (true, $"Voz personalizada '{created}' salva na pasta voices/.", created);
        }
        catch (Exception ex)
        {
            return (false, $"Falha ao salvar mistura de voz: {ex.Message}", null);
        }
    }

    public bool ExportLastAudioToWav(string filePath) => _player.ExportToWav(filePath);

    public async Task<(bool Ok, string Message)> DownloadOfficialFp32ModelAsync(CancellationToken cancellationToken = default)
    {
        if (IsDownloadingModel)
        {
            return (false, "Download do Kokoro FP32 já está em andamento.");
        }

        IsDownloadingModel = true;
        DownloadProgress = 0f;
        LastError = null;
        NotifyStateChanged();

        try
        {
            var downloadedPath = await KokoroLoader.DownloadModelAsync(KModel.float32, progress =>
            {
                DownloadProgress = Math.Clamp(progress, 0f, 100f);
                NotifyStateChanged();
            });

            if (string.IsNullOrWhiteSpace(downloadedPath) || !File.Exists(downloadedPath))
            {
                return (false, "Download concluído mas o arquivo kokoro.onnx não foi localizado.");
            }

            Directory.CreateDirectory(_config.ModelsDirectory);
            var targetPath = Path.Combine(_config.ModelsDirectory, "kokoro.onnx");
            if (!string.Equals(Path.GetFullPath(downloadedPath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(downloadedPath, targetPath, overwrite: true);
            }

            _config.Settings.KokoroModelPath = _config.ToWorkspaceRelativeIfInside(targetPath);
            _config.Save();
            return (true, $"Modelo Kokoro FP32 salvo em {_config.Settings.KokoroModelPath}.");
        }
        catch (Exception ex)
        {
            LastError = $"Falha ao baixar Kokoro FP32: {ex.Message}";
            return (false, LastError);
        }
        finally
        {
            IsDownloadingModel = false;
            NotifyStateChanged();
        }
    }

    public async Task<(bool Ok, string? Error)> SpeakAsync(
        string text,
        string origin = "Chat",
        CancellationToken externalCancellation = default)
    {
        var cleaned = NormalizeTextForSpeech(text);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return (false, "Nenhum texto legível para sintetizar.");
        }

        CancelActiveSynthesis();
        _player.Stop(clearCache: true);

        LastSpokenText = text.Trim();
        LastSpokenOrigin = origin;
        LastError = null;

        var settings = _config.Settings;
        var voiceLabel = settings.ActiveKokoroVoiceLabel;
        var chunks = SplitIntoShortChunks(cleaned, settings.KokoroMaxSegmentChars);
        if (chunks.Count == 0)
        {
            return (false, "Texto vazio após limpeza.");
        }

        var speakCts = CancellationTokenSource.CreateLinkedTokenSource(externalCancellation);
        _activeSpeakCts = speakCts;
        var token = speakCts.Token;

        IsSynthesizing = true;
        ActiveProgressLabel = $"Sintetizando ({voiceLabel})...";
        _config.PublishOverlayStatus(new VoiceOverlayStatus(
            VoiceOverlayState.Synthesizing,
            $"Sintetizando ({voiceLabel})...",
            Snippet(LastSpokenText),
            CanStop: true,
            CanReplay: false));
        NotifyStateChanged();

        var fullSamples = new List<float>(chunks.Count * KokoroAudioPlayer.SampleRate * 2);
        var isContinuous = settings.KokoroPlaybackMode == KokoroPlaybackMode.ContinuousFullBuffer;
        var preBufferTarget = isContinuous
            ? chunks.Count
            : Math.Clamp(settings.KokoroPreBufferChunks, 1, chunks.Count);

        try
        {
            await _engineGate.WaitAsync(token);
            try
            {
                var (ok, msg) = await EnsureEngineLoadedLockedAsync(token);
                if (!ok || _engine is null)
                {
                    LastError = msg;
                    _config.PublishOverlayStatus(new VoiceOverlayStatus(
                        VoiceOverlayState.Error, "Kokoro indisponível", msg, false, false));
                    return (false, msg);
                }

                var (voiceObj, langCode) = KokoroSharpOnnxEngine.ResolveVoice(
                    settings.KokoroVoiceMixEnabled,
                    settings.KokoroVoiceName,
                    settings.KokoroVoiceMixA,
                    settings.KokoroVoiceMixB,
                    settings.KokoroVoiceMixRatioA);

                // Pré-tokeniza todos os blocos antes da inferência (elimina overhead do MisakiSharp entre trechos)
                var preTokenized = await Task.Run(() =>
                    chunks.Select(c => KokoroSharpOnnxEngine.PreTokenizeChunk(c, langCode)).ToList(),
                    token);

                if (!isContinuous)
                {
                    _player.PrepareStreamSession(settings.OutputDeviceNumber, settings.OutputVolume);
                }

                var pendingPreBuffer = new List<float[]>(preBufferTarget);
                var playbackFlushed = false;

                for (var i = 0; i < chunks.Count; i++)
                {
                    token.ThrowIfCancellationRequested();

                    var statusPrefix = isContinuous
                        ? $"Gerando fala contínua ({i + 1}/{chunks.Count})..."
                        : (!playbackFlushed
                            ? $"Pré-buffer ({i + 1}/{preBufferTarget})..."
                            : $"Lendo ({voiceLabel}) • sintetizando {i + 1}/{chunks.Count}");

                    ActiveProgressLabel = statusPrefix;
                    _config.PublishOverlayStatus(new VoiceOverlayStatus(
                        playbackFlushed ? VoiceOverlayState.Speaking : VoiceOverlayState.Synthesizing,
                        statusPrefix,
                        Snippet(chunks[i]),
                        CanStop: true,
                        CanReplay: false));
                    NotifyStateChanged();

                    var rawSamples = await Task.Run(
                        () => _engine.SynthesizeTokens(preTokenized[i], voiceObj, settings.KokoroSpeed),
                        token);

                    token.ThrowIfCancellationRequested();
                    var cleanChunk = KokoroAudioPlayer.CleanChunkSamples(rawSamples);
                    if (cleanChunk.Length == 0) continue;

                    fullSamples.AddRange(cleanChunk);

                    if (!isContinuous)
                    {
                        if (!playbackFlushed)
                        {
                            pendingPreBuffer.Add(cleanChunk);
                            if (pendingPreBuffer.Count >= preBufferTarget || i == chunks.Count - 1)
                            {
                                foreach (var bufferedChunk in pendingPreBuffer)
                                {
                                    _player.EnqueueStreamChunk(bufferedChunk);
                                }
                                pendingPreBuffer.Clear();
                                playbackFlushed = true;
                            }
                        }
                        else
                        {
                            _player.EnqueueStreamChunk(cleanChunk);
                        }
                    }
                }

                // Atualiza o cache completo no player uma única vez (sem cópia redundante a cada trecho)
                if (fullSamples.Count > 0)
                {
                    _player.SetCachedAudio([.. fullSamples]);
                }

                // Modo Efêmero libera o modelo ONNX da memória/VRAM assim que termina a síntese
                if (settings.KokoroMemoryMode == VoiceMemoryMode.Ephemeral)
                {
                    UnloadEngineLocked();
                    _vramGuard.ReadSnapshot();
                }

                // No modo Fala Contínua, inicia reprodução fluida 100% contínua somente após gerar tudo
                if (isContinuous && fullSamples.Count > 0)
                {
                    ActiveProgressLabel = $"Lendo ({voiceLabel}) • {FormatDuration(TotalDurationSeconds)}";
                    _config.PublishOverlayStatus(new VoiceOverlayStatus(
                        VoiceOverlayState.Speaking,
                        $"Lendo ({voiceLabel})",
                        Snippet(LastSpokenText),
                        CanStop: true,
                        CanReplay: false));
                    NotifyStateChanged();

                    _player.PlayCached(settings.OutputDeviceNumber, settings.OutputVolume, 0);
                }
            }
            finally
            {
                IsSynthesizing = false;
                _engineGate.Release();
                NotifyStateChanged();
            }

            if (settings.EnableKokoroHistoryLog)
            {
                await _historyLogger.AppendKokoroAsync(
                    settings.KokoroHistoryLogPath,
                    origin,
                    voiceLabel,
                    settings.KokoroSpeed,
                    LastSpokenText,
                    CancellationToken.None);
            }

            if (isContinuous)
            {
                // Aguarda a reprodução contínua encerrar naturalmente ou ser parada
                while (_player.IsPlaying && !token.IsCancellationRequested)
                {
                    await Task.Delay(100, token);
                }
            }
            else
            {
                await _player.WaitStreamDrainAsync(token);
            }

            if (!token.IsCancellationRequested)
            {
                ActiveProgressLabel = $"Pronto ({FormatDuration(TotalDurationSeconds)})";
                // Publica Idle para a pílula flutuante desaparecer automaticamente ao fim da leitura!
                _config.PublishOverlayStatus(new VoiceOverlayStatus(
                    VoiceOverlayState.Idle, string.Empty, string.Empty, false, false));
                NotifyStateChanged();
            }

            return (true, null);
        }
        catch (OperationCanceledException)
        {
            if (fullSamples.Count > 0)
            {
                _player.SetCachedAudio([.. fullSamples]);
            }

            if (settings.KokoroMemoryMode == VoiceMemoryMode.Ephemeral)
            {
                await UnloadModelAsync();
            }

            ActiveProgressLabel = "Fala parada — texto e áudio preservados";
            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Idle, string.Empty, string.Empty, false, false));
            NotifyStateChanged();
            return (true, null);
        }
        catch (Exception ex)
        {
            LastError = $"Erro na síntese Kokoro: {ex.Message}";
            if (settings.KokoroMemoryMode == VoiceMemoryMode.Ephemeral)
            {
                await UnloadModelAsync();
            }

            _config.PublishOverlayStatus(new VoiceOverlayStatus(
                VoiceOverlayState.Error, "Falha no Kokoro", ex.Message, false, false));
            NotifyStateChanged();
            return (false, LastError);
        }
    }

    public void PauseOrResume()
    {
        if (_player.IsPlaying)
        {
            if (_player.IsPaused) _player.Resume();
            else _player.Pause();
            return;
        }

        if (_player.HasAudio)
        {
            var s = _config.Settings;
            _player.PlayCached(s.OutputDeviceNumber, s.OutputVolume, _player.CurrentPositionSeconds);
        }
    }

    public void SeekTo(double seconds)
    {
        var s = _config.Settings;
        _player.Seek(seconds, s.OutputDeviceNumber, s.OutputVolume);
    }

    public void UpdateLiveVolume(float volume) => _player.SetVolume(volume);

    /// <summary>
    /// Interrompe apenas a reprodução mantendo LastSpokenText e o áudio pronto no player/mini-barra.
    /// </summary>
    public void StopSpeaking()
    {
        CancelActiveSynthesis();
        _player.Stop(clearCache: false);
        ActiveProgressLabel = HasReplayableAudio ? "Fala parada — áudio preservado" : string.Empty;

        // Oculta automaticamente a pílula flutuante ao parar
        _config.PublishOverlayStatus(new VoiceOverlayStatus(
            VoiceOverlayState.Idle, string.Empty, string.Empty, false, false));
        NotifyStateChanged();
    }

    public async Task ReplayLastAsync(CancellationToken cancellationToken = default)
    {
        if (_player.HasAudio)
        {
            var s = _config.Settings;
            ActiveProgressLabel = $"Reproduzindo ({s.ActiveKokoroVoiceLabel})";
            _player.PlayCached(s.OutputDeviceNumber, s.OutputVolume, startSeconds: 0);
            NotifyStateChanged();
            return;
        }

        if (!string.IsNullOrWhiteSpace(LastSpokenText))
        {
            await SpeakAsync(LastSpokenText, string.IsNullOrWhiteSpace(LastSpokenOrigin) ? "Replay" : LastSpokenOrigin, cancellationToken);
        }
    }

    public void DismissMiniPlayer()
    {
        CancelActiveSynthesis();
        _player.Stop(clearCache: true);
        LastSpokenText = string.Empty;
        ActiveProgressLabel = string.Empty;
        _config.PublishOverlayStatus(new VoiceOverlayStatus(
            VoiceOverlayState.Idle, string.Empty, string.Empty, false, false));
        NotifyStateChanged();
    }

    private async Task<(bool Ok, string Message)> EnsureEngineLoadedLockedAsync(CancellationToken cancellationToken)
    {
        var settings = _config.Settings;
        var fullPath = _config.ResolvePath(settings.KokoroModelPath);
        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
        {
            return (false, $"Modelo Kokoro FP32 (.onnx) não encontrado em '{settings.KokoroModelPath}'. Selecione o arquivo ou clique em Baixar Kokoro FP32.");
        }

        if (_engine is not null &&
            string.Equals(_engine.ModelPath, fullPath, StringComparison.OrdinalIgnoreCase) &&
            _loadedCpuThreads == settings.KokoroCpuThreads &&
            _loadedDisableMemPattern == settings.KokoroDisableMemoryPattern &&
            _loadedDisableCpuArena == settings.KokoroDisableCpuMemArena)
        {
            return (true, "Kokoro FP32 já ativo em Standby.");
        }

        UnloadEngineLocked();

        // Detecção automática de NVIDIA CUDA no backend (respeitando VramGuard; fallback limpo para CPU em Full AMD ou sem CUDA)
        var tryCuda = false;
        var snap = _vramGuard.ReadSnapshot(settings.KokoroGpuDevice);
        if (snap.Available && string.Equals(snap.TelemetrySource, "NVML", StringComparison.OrdinalIgnoreCase))
        {
            var (_, recommendCpu, _) = await _vramGuard.CheckHeadroomAsync(
                estimatedModelMb: 1100,
                settings,
                settings.KokoroGpuDevice,
                cancellationToken);
            tryCuda = !recommendCpu;
        }

        _engine = await Task.Run(() => new KokoroSharpOnnxEngine(
            fullPath,
            tryCuda,
            settings.KokoroGpuDevice,
            settings.KokoroCpuThreads,
            settings.KokoroDisableMemoryPattern,
            settings.KokoroDisableCpuMemArena), cancellationToken);

        _loadedCpuThreads = settings.KokoroCpuThreads;
        _loadedDisableMemPattern = settings.KokoroDisableMemoryPattern;
        _loadedDisableCpuArena = settings.KokoroDisableCpuMemArena;
        _vramGuard.ReadSnapshot(settings.KokoroGpuDevice);

        return (true, $"Kokoro carregado ({ActiveBackendLabel}).");
    }

    private void UnloadEngineLocked()
    {
        if (_engine is not null)
        {
            try { _engine.Dispose(); } catch { }
            _engine = null;
        }
    }

    private void CancelActiveSynthesis()
    {
        try
        {
            _activeSpeakCts?.Cancel();
            _activeSpeakCts?.Dispose();
        }
        catch
        {
        }
        _activeSpeakCts = null;
    }

    private static string NormalizeTextForSpeech(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var text = MarkdownNoiseRegex.Replace(raw, m =>
        {
            for (var i = 1; i < m.Groups.Count; i++)
            {
                if (m.Groups[i].Success) return m.Groups[i].Value;
            }
            return " ";
        });
        return Regex.Replace(text.Replace("\r\n", "\n").Trim(), @"[ \t]{2,}", " ");
    }

    private static List<string> SplitIntoShortChunks(string text, int maxChars)
    {
        var result = new List<string>();
        var sentences = Regex.Split(text, @"(?<=[\.\!\?\;\:\n])\s+");
        var current = string.Empty;

        foreach (var rawSentence in sentences)
        {
            var sentence = rawSentence.Trim();
            if (string.IsNullOrEmpty(sentence)) continue;

            if (sentence.Length > maxChars)
            {
                if (!string.IsNullOrEmpty(current)) { result.Add(current); current = string.Empty; }
                var acc = string.Empty;
                foreach (var w in sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (acc.Length + w.Length + 1 > maxChars && acc.Length > 0)
                    {
                        result.Add(acc);
                        acc = w;
                    }
                    else
                    {
                        acc = acc.Length == 0 ? w : $"{acc} {w}";
                    }
                }
                if (!string.IsNullOrEmpty(acc)) result.Add(acc);
                continue;
            }

            if (current.Length + sentence.Length + 1 <= maxChars)
                current = current.Length == 0 ? sentence : $"{current} {sentence}";
            else
            {
                if (!string.IsNullOrEmpty(current)) result.Add(current);
                current = sentence;
            }
        }

        if (!string.IsNullOrEmpty(current)) result.Add(current);
        return result;
    }

    public static string FormatDuration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}";
    }

    private static string Snippet(string text)
    {
        var oneLine = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return oneLine.Length > 68 ? oneLine[..68] + "…" : oneLine;
    }

    private void NotifyStateChanged() => OnStateChanged?.Invoke();

    public void Dispose()
    {
        _player.OnPlaybackStateChanged -= NotifyStateChanged;
        CancelActiveSynthesis();
        _player.Dispose();
        UnloadEngineLocked();
        _engineGate.Dispose();
    }
}
