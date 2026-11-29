using System.IO;
using KokoroSharp;
using KokoroSharp.Core;
using KokoroSharp.Processing;
using Microsoft.ML.OnnxRuntime;

namespace BlackHole.App.Services;

/// <summary>
/// Abstração desacoplada do motor Kokoro FP32 (Ponto 1):
/// detecta automaticamente NVIDIA CUDA 12 + cuDNN 9 no backend (quando há VRAM livre)
/// e faz fallback transparente para ONNX CPU FP32 multi-thread em PCs Full AMD ou sem CUDA.
/// </summary>
public interface IKokoroEngine : IDisposable
{
    string ModelPath { get; }
    bool UsingCuda { get; }
    int ThreadsUsed { get; }
    float[] SynthesizeTokens(List<int[]> tokenSegments, KokoroVoice voice, float speed);
}

internal sealed class KokoroSharpOnnxEngine : IKokoroEngine
{
    private static bool _voicesInitialized;
    private static readonly Lock VoicesLock = new();

    private readonly KokoroModel _model;
    private readonly SessionOptions _sessionOptions;

    public string ModelPath { get; }
    public bool UsingCuda { get; }
    public int ThreadsUsed { get; }

    public KokoroSharpOnnxEngine(
        string modelPath,
        bool tryCuda,
        int gpuDeviceId,
        int cpuThreads,
        bool disableMemoryPattern,
        bool disableCpuMemArena)
    {
        EnsureVoicesLoaded();
        ModelPath = modelPath;

        // Deixa 1 núcleo livre no modo automático para o Windows/NAudio não engasgar durante streaming
        ThreadsUsed = cpuThreads > 0
            ? cpuThreads
            : Math.Clamp(Environment.ProcessorCount - 1, 2, 8);

        var opts = new SessionOptions
        {
            EnableMemoryPattern = !disableMemoryPattern,
            EnableCpuMemArena = !disableCpuMemArena,
            IntraOpNumThreads = ThreadsUsed,
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
        };

        var cudaActivated = false;
        if (tryCuda)
        {
            try
            {
                using var cudaOptions = new OrtCUDAProviderOptions();
                cudaOptions.UpdateOptions(new Dictionary<string, string>
                {
                    ["device_id"] = gpuDeviceId.ToString(),
                    ["arena_extend_strategy"] = "kSameAsRequested",
                    ["cudnn_conv_algo_search"] = "HEURISTIC",
                    ["do_copy_in_default_stream"] = "1"
                });
                opts.AppendExecutionProvider_CUDA(cudaOptions);
                cudaActivated = true;
            }
            catch
            {
                // Sem CUDA 12 / cuDNN 9 ou GPU AMD/Intel: fallback silencioso para ONNX CPU FP32
                cudaActivated = false;
            }
        }

        _sessionOptions = opts;
        UsingCuda = cudaActivated;

        try
        {
            _model = new KokoroModel(modelPath, _sessionOptions);
        }
        catch when (cudaActivated)
        {
            // Se falhar ao criar a sessão CUDA em tempo de carga, recria limpa em CPU
            _sessionOptions.Dispose();
            var cpuOpts = new SessionOptions
            {
                EnableMemoryPattern = !disableMemoryPattern,
                EnableCpuMemArena = !disableCpuMemArena,
                IntraOpNumThreads = ThreadsUsed,
                InterOpNumThreads = 1,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            };
            _sessionOptions = cpuOpts;
            UsingCuda = false;
            _model = new KokoroModel(modelPath, _sessionOptions);
        }
    }

    public static void EnsureVoicesLoaded(bool forceReload = false)
    {
        if (_voicesInitialized && !forceReload) return;

        lock (VoicesLock)
        {
            if (_voicesInitialized && !forceReload) return;
            try
            {
                var bundledVoices = Path.Combine(AppContext.BaseDirectory, "voices");
                if (Directory.Exists(bundledVoices) && (forceReload || KokoroVoiceManager.Voices.Count == 0))
                {
                    KokoroVoiceManager.LoadVoicesFromPath(bundledVoices);
                }
            }
            catch
            {
            }
            _voicesInitialized = true;
        }
    }

    public static IReadOnlyList<string> GetAvailableVoiceNames()
    {
        EnsureVoicesLoaded();
        var priority = new[] { "pf_dora", "pm_alex", "pm_santa" };
        var all = KokoroVoiceManager.Voices
            .Select(v => v.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => Array.IndexOf(priority, n) >= 0 ? Array.IndexOf(priority, n) : 999)
            .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return all.Count == 0 ? priority : all;
    }

    public static (KokoroVoice Voice, string LangCode) ResolveVoice(
        bool mixEnabled,
        string primaryVoiceName,
        string mixVoiceA,
        string mixVoiceB,
        float mixRatioA)
    {
        EnsureVoicesLoaded();

        if (mixEnabled)
        {
            var vA = KokoroVoiceManager.GetVoice(mixVoiceA) ?? KokoroVoiceManager.GetVoice("pm_alex");
            var vB = KokoroVoiceManager.GetVoice(mixVoiceB) ?? KokoroVoiceManager.GetVoice("pm_santa");
            if (vA is not null && vB is not null)
            {
                var wA = Math.Clamp(mixRatioA, 0.05f, 0.95f);
                var mixed = KokoroVoiceManager.MixWith(vA, vB, wA, 1f - wA);
                return (mixed, KokoroLangCodeHelper.GetLangCode(vA));
            }
        }

        var single = KokoroVoiceManager.GetVoice(primaryVoiceName)
            ?? KokoroVoiceManager.GetVoice("pf_dora")
            ?? KokoroVoiceManager.Voices.FirstOrDefault()
            ?? throw new InvalidOperationException($"Voz '{primaryVoiceName}' não encontrada na pasta voices/.");

        return (single, KokoroLangCodeHelper.GetLangCode(single));
    }

    public static List<int[]> PreTokenizeChunk(string text, string langCode)
    {
        var tokens = Tokenizer.Tokenize(text, langCode, preprocess: true);
        if (tokens is null || tokens.Length == 0)
        {
            return [];
        }

        return SegmentationSystem.SplitToSegments(tokens, new DefaultSegmentationConfig
        {
            MaxFirstSegmentLength = 120
        });
    }

    public static string ExportMixedVoice(string voiceA, string voiceB, float ratioA, string customName)
    {
        EnsureVoicesLoaded();
        var vA = KokoroVoiceManager.GetVoice(voiceA) ?? throw new InvalidOperationException($"Voz '{voiceA}' não encontrada.");
        var vB = KokoroVoiceManager.GetVoice(voiceB) ?? throw new InvalidOperationException($"Voz '{voiceB}' não encontrada.");

        var wA = Math.Clamp(ratioA, 0.05f, 0.95f);
        var mixed = KokoroVoiceManager.MixWith(vA, vB, wA, 1f - wA);

        var safeName = string.Concat(customName.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_'));
        if (string.IsNullOrWhiteSpace(safeName)) safeName = $"pm_mix_{DateTime.Now:HHmmss}";
        if (!safeName.StartsWith("pf_", StringComparison.OrdinalIgnoreCase) &&
            !safeName.StartsWith("pm_", StringComparison.OrdinalIgnoreCase))
        {
            safeName = "pm_" + safeName;
        }

        mixed.Rename(safeName, vA.Language, vA.Gender);

        var voicesDir = Path.Combine(AppContext.BaseDirectory, "voices");
        Directory.CreateDirectory(voicesDir);
        var outPath = Path.Combine(voicesDir, safeName + ".npy");
        mixed.Export(outPath);

        EnsureVoicesLoaded(forceReload: true);
        return safeName;
    }

    public float[] SynthesizeTokens(List<int[]> tokenSegments, KokoroVoice voice, float speed)
    {
        if (tokenSegments.Count == 0) return [];
        if (tokenSegments.Count == 1)
        {
            return _model.Infer(tokenSegments[0], voice.Features, speed);
        }

        var combined = new List<float>(tokenSegments.Count * KokoroAudioPlayer.SampleRate);
        foreach (var seg in tokenSegments)
        {
            if (seg.Length == 0) continue;
            var chunkAudio = _model.Infer(seg, voice.Features, speed);
            if (chunkAudio.Length > 0)
            {
                combined.AddRange(chunkAudio);
            }
        }

        return [.. combined];
    }

    public void Dispose()
    {
        try { _model.Dispose(); } catch { }
        try { _sessionOptions.Dispose(); } catch { }
    }
}
