using System.IO;
using NAudio.Wave;

namespace BlackHole.App.Services;

/// <summary>
/// Player dedicado de áudio PCM 24 kHz Float32 (NAudio) para o Kokoro:
/// - Remove DC offset e aplica fade-in/fade-out suave (10 ms) para eliminar estalos/batidas ("tum tum") em vozes graves como pm_santa.
/// - Só aciona WaveOut.Play() após o 1º trecho estar pronto na RAM (evita buffer underrun).
/// - Suporta Play, Pause, Resume, Stop (preservando o áudio), Seek na barra de tempo e Exportação .wav 16-bit.
/// </summary>
public sealed class KokoroAudioPlayer : IDisposable
{
    public const int SampleRate = 24000;
    private const int FadeSamples = 240; // 10 ms @ 24 kHz

    private readonly Lock _lock = new();
    private WaveOutEvent? _waveOut;
    private BufferedWaveProvider? _streamBuffer;
    private FloatArrayWaveProvider? _seekableProvider;
    private CancellationTokenSource? _progressCts;

    private float[] _cachedSamples = [];
    private int _outputDevice = -1;
    private float _volume = 1.0f;
    private bool _streamStarted;
    private long _streamPlayedSamplesBase;
    private bool _isStreamingMode;

    public bool HasAudio => _cachedSamples.Length > 0;
    public bool IsPlaying { get; private set; }
    public bool IsPaused { get; private set; }
    public double TotalDurationSeconds => _cachedSamples.Length / (double)SampleRate;
    public double CurrentPositionSeconds { get; private set; }

    public event Action? OnPlaybackStateChanged;

    /// <summary>
    /// Remove DC offset, reduz cliques nas bordas e aplica micro fade-in/fade-out de 10 ms.
    /// </summary>
    public static float[] CleanChunkSamples(float[] raw)
    {
        if (raw.Length == 0) return [];

        // 1. Calcula e remove DC offset (principal causa de "tum" grave entre chunks no ISTFTNet)
        double sum = 0;
        for (var i = 0; i < raw.Length; i++) sum += raw[i];
        var dc = (float)(sum / raw.Length);

        var cleaned = new float[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            cleaned[i] = Math.Clamp(raw[i] - dc, -0.99f, 0.99f);
        }

        // 2. Micro fade-in e fade-out em curva cosseno suave (10 ms)
        var fadeLen = Math.Min(FadeSamples, cleaned.Length / 4);
        for (var i = 0; i < fadeLen; i++)
        {
            var gain = 0.5f * (1f - MathF.Cos(MathF.PI * i / fadeLen));
            cleaned[i] *= gain;
            cleaned[cleaned.Length - 1 - i] *= gain;
        }

        return cleaned;
    }

    public void PrepareStreamSession(int outputDeviceNumber, float volume)
    {
        StopInternal(clearCache: true);
        lock (_lock)
        {
            _outputDevice = outputDeviceNumber;
            _volume = Math.Clamp(volume, 0.05f, 1.0f);
            _isStreamingMode = true;
            _streamStarted = false;
            _streamPlayedSamplesBase = 0;
            CurrentPositionSeconds = 0;

            var format = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 1);
            _streamBuffer = new BufferedWaveProvider(format)
            {
                BufferDuration = TimeSpan.FromMinutes(8),
                DiscardOnBufferOverflow = false,
                ReadFully = true
            };
        }
    }

    public void EnqueueStreamChunk(float[] cleanedSamples)
    {
        if (cleanedSamples.Length == 0) return;

        lock (_lock)
        {
            if (_streamBuffer is null) return;

            var bytes = new byte[cleanedSamples.Length * sizeof(float)];
            Buffer.BlockCopy(cleanedSamples, 0, bytes, 0, bytes.Length);
            _streamBuffer.AddSamples(bytes, 0, bytes.Length);

            // Só liga a saída de áudio quando o 1º bloco completo já está na RAM (zero underrun inicial!)
            if (!_streamStarted)
            {
                StartWaveOutLocked(_streamBuffer);
                _streamStarted = true;
                IsPlaying = true;
                IsPaused = false;
                StartProgressLoopLocked();
            }
        }

        OnPlaybackStateChanged?.Invoke();
    }

    public void SetCachedAudio(float[] fullSamples)
    {
        lock (_lock)
        {
            _cachedSamples = fullSamples;
        }
        OnPlaybackStateChanged?.Invoke();
    }

    public async Task WaitStreamDrainAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            int buffered;
            bool paused;
            lock (_lock)
            {
                buffered = _streamBuffer?.BufferedBytes ?? 0;
                paused = IsPaused;
            }

            if (!paused && buffered <= 0)
            {
                await Task.Delay(160, token);
                break;
            }

            await Task.Delay(80, token);
        }

        if (!token.IsCancellationRequested)
        {
            StopInternal(clearCache: false);
            CurrentPositionSeconds = 0;
            OnPlaybackStateChanged?.Invoke();
        }
    }

    public void PlayCached(int outputDeviceNumber, float volume, double startSeconds = 0)
    {
        lock (_lock)
        {
            if (_cachedSamples.Length == 0) return;

            DisposeOutputLocked();
            _outputDevice = outputDeviceNumber;
            _volume = Math.Clamp(volume, 0.05f, 1.0f);
            _isStreamingMode = false;

            var startIndex = Math.Clamp((int)(startSeconds * SampleRate), 0, Math.Max(0, _cachedSamples.Length - 1));
            _seekableProvider = new FloatArrayWaveProvider(_cachedSamples, SampleRate, startIndex);
            CurrentPositionSeconds = startIndex / (double)SampleRate;

            var wo = StartWaveOutLocked(_seekableProvider);
            wo.PlaybackStopped += HandleCachedPlaybackStopped;

            IsPlaying = true;
            IsPaused = false;
            StartProgressLoopLocked();
        }

        OnPlaybackStateChanged?.Invoke();
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (!IsPlaying || IsPaused || _waveOut is null) return;
            _waveOut.Pause();
            IsPaused = true;
        }
        OnPlaybackStateChanged?.Invoke();
    }

    public void Resume()
    {
        lock (_lock)
        {
            if (!IsPlaying || !IsPaused || _waveOut is null) return;
            _waveOut.Play();
            IsPaused = false;
        }
        OnPlaybackStateChanged?.Invoke();
    }

    public void Seek(double targetSeconds, int outputDeviceNumber, float volume)
    {
        bool shouldPlay;
        lock (_lock)
        {
            if (_cachedSamples.Length == 0) return;
            shouldPlay = IsPlaying && !IsPaused;
            CurrentPositionSeconds = Math.Clamp(targetSeconds, 0, TotalDurationSeconds);
        }

        if (shouldPlay)
        {
            PlayCached(outputDeviceNumber, volume, CurrentPositionSeconds);
        }
        else
        {
            OnPlaybackStateChanged?.Invoke();
        }
    }

    public void SetVolume(float volume)
    {
        lock (_lock)
        {
            _volume = Math.Clamp(volume, 0.05f, 1.0f);
            if (_waveOut is not null)
            {
                _waveOut.Volume = _volume;
            }
        }
    }

    public void Stop(bool clearCache = false)
    {
        StopInternal(clearCache);
        OnPlaybackStateChanged?.Invoke();
    }

    public bool ExportToWav(string filePath)
    {
        float[] snapshot;
        lock (_lock)
        {
            if (_cachedSamples.Length == 0) return false;
            snapshot = _cachedSamples;
        }

        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Exporta PCM 16-bit 24 kHz Mono (compatibilidade universal em Windows, navegadores e editores)
        var wavFormat = new WaveFormat(SampleRate, 16, 1);
        using var writer = new WaveFileWriter(filePath, wavFormat);
        writer.WriteSamples(snapshot, 0, snapshot.Length);
        return true;
    }

    private WaveOutEvent StartWaveOutLocked(IWaveProvider provider)
    {
        DisposeWaveOutOnlyLocked();

        var wo = new WaveOutEvent
        {
            DesiredLatency = 180,
            NumberOfBuffers = 3,
            Volume = _volume
        };

        if (_outputDevice >= 0 && _outputDevice < WaveOut.DeviceCount)
        {
            wo.DeviceNumber = _outputDevice;
        }

        wo.Init(provider);
        wo.Play();
        _waveOut = wo;
        return wo;
    }

    private void StartProgressLoopLocked()
    {
        StopProgressLoopLocked();
        _progressCts = new CancellationTokenSource();
        var token = _progressCts.Token;

        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(220));
            try
            {
                while (await timer.WaitForNextTickAsync(token))
                {
                    bool changed = false;
                    lock (_lock)
                    {
                        if (!IsPlaying || IsPaused) continue;

                        if (!_isStreamingMode && _seekableProvider is not null)
                        {
                            CurrentPositionSeconds = _seekableProvider.PositionSamples / (double)SampleRate;
                            changed = true;
                        }
                        else if (_isStreamingMode && _waveOut is not null)
                        {
                            var bytesPlayed = _waveOut.GetPosition();
                            CurrentPositionSeconds = (_streamPlayedSamplesBase + (bytesPlayed / sizeof(float))) / (double)SampleRate;
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        OnPlaybackStateChanged?.Invoke();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, token);
    }

    private void HandleCachedPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        bool naturalEnd = false;
        lock (_lock)
        {
            if (_seekableProvider is not null && _seekableProvider.IsCompleted)
            {
                naturalEnd = true;
                IsPlaying = false;
                IsPaused = false;
                CurrentPositionSeconds = 0;
                StopProgressLoopLocked();
            }
        }

        if (naturalEnd)
        {
            OnPlaybackStateChanged?.Invoke();
        }
    }

    private void StopInternal(bool clearCache)
    {
        lock (_lock)
        {
            StopProgressLoopLocked();
            DisposeOutputLocked();
            IsPlaying = false;
            IsPaused = false;
            _streamStarted = false;
            _isStreamingMode = false;
            CurrentPositionSeconds = 0;

            if (clearCache)
            {
                _cachedSamples = [];
            }
        }
    }

    private void StopProgressLoopLocked()
    {
        try
        {
            _progressCts?.Cancel();
            _progressCts?.Dispose();
        }
        catch
        {
        }
        _progressCts = null;
    }

    private void DisposeWaveOutOnlyLocked()
    {
        if (_waveOut is not null)
        {
            _waveOut.PlaybackStopped -= HandleCachedPlaybackStopped;
            try
            {
                _waveOut.Stop();
                _waveOut.Dispose();
            }
            catch
            {
            }
            _waveOut = null;
        }
    }

    private void DisposeOutputLocked()
    {
        DisposeWaveOutOnlyLocked();
        _streamBuffer?.ClearBuffer();
        _streamBuffer = null;
        _seekableProvider = null;
    }

    public void Dispose() => StopInternal(clearCache: true);

    private sealed class FloatArrayWaveProvider(float[] samples, int sampleRate, int startSample) : IWaveProvider
    {
        private int _index = startSample;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
        public int PositionSamples => _index;
        public bool IsCompleted => _index >= samples.Length;

        public int Read(byte[] buffer, int offset, int count)
        {
            var samplesRequested = count / sizeof(float);
            var available = samples.Length - _index;
            if (available <= 0) return 0;

            var toCopy = Math.Min(samplesRequested, available);
            Buffer.BlockCopy(samples, _index * sizeof(float), buffer, offset, toCopy * sizeof(float));
            _index += toCopy;
            return toCopy * sizeof(float);
        }
    }
}
