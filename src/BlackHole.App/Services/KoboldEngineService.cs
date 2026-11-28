using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BlackHole.App.Models;

namespace BlackHole.App.Services;

public sealed class KoboldEngineService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly HttpClient _httpClient;
    private readonly Lock _logLock = new();
    private readonly List<string> _engineLogs = [];
    private Process? _process;
    private string _appliedCliSignature = string.Empty;

    public event Action? OnStateChanged;

    public string WorkspaceRoot { get; }
    public string EngineDirectory => Path.Combine(WorkspaceRoot, "Engine");
    public string ModelsDirectory => Path.Combine(WorkspaceRoot, "Models");
    public string SettingsFilePath => Path.Combine(WorkspaceRoot, "Config", "kobold-settings.json");

    public KoboldSettings Settings { get; private set; } = new();
    public EngineRunState RunState { get; private set; } = EngineRunState.Stopped;
    public string? LastError { get; private set; }
    public string? DetectedVersion { get; private set; }
    public string? LoadedModelRemote { get; private set; }
    public int? TrueMaxContextRemote { get; private set; }
    public double? LastTokensPerSec { get; private set; }
    public double? LastPromptEvalMs { get; private set; }
    public int SavedTurnsCount { get; set; }

    public int? ProcessId => _process is { HasExited: false } p ? p.Id : null;

    public bool NeedsRestart =>
        (RunState == EngineRunState.Running || RunState == EngineRunState.Starting) &&
        !string.Equals(_appliedCliSignature, BuildCliCommandPreview(), StringComparison.Ordinal);

    public KoboldEngineService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        WorkspaceRoot = ResolveWorkspaceRoot();
        LoadSettings();
        AutoFillWorkspaceDefaults();
        _appliedCliSignature = BuildCliCommandPreview();
    }

    public IReadOnlyList<string> GetLogsSnapshot()
    {
        lock (_logLock)
        {
            return [.. _engineLogs];
        }
    }

    public IReadOnlyList<string> ScanEngineExecutables()
    {
        var results = new List<string>();
        if (Directory.Exists(EngineDirectory))
        {
            foreach (var exe in Directory.EnumerateFiles(EngineDirectory, "*.exe", SearchOption.AllDirectories))
            {
                results.Add(ToWorkspaceRelativeIfInside(exe));
            }
        }

        if (results.Count == 0)
        {
            results.Add(@"Engine\koboldcpp.exe");
            results.Add(@"Engine\koboldcpp_oldpc.exe");
        }

        return results;
    }

    public IReadOnlyList<string> ScanAvailableModels()
    {
        var results = new List<string>();
        if (Directory.Exists(ModelsDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(ModelsDirectory, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file);
                if (ext.Equals(".gguf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".bin", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(ToWorkspaceRelativeIfInside(file));
                }
            }
        }

        return results;
    }

    public string ToWorkspaceRelativeIfInside(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return string.Empty;
        }

        try
        {
            var full = Path.GetFullPath(fullPath);
            var root = Path.GetFullPath(WorkspaceRoot);
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetRelativePath(root, full);
            }
        }
        catch
        {
            // Keep raw path if URL or invalid path syntax
        }

        return fullPath;
    }

    public string ResolvePath(string pathOrRelative)
    {
        if (string.IsNullOrWhiteSpace(pathOrRelative))
        {
            return string.Empty;
        }

        var trimmed = pathOrRelative.Trim().Trim('"');
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        return Path.IsPathRooted(trimmed)
            ? trimmed
            : Path.GetFullPath(Path.Combine(WorkspaceRoot, trimmed));
    }

    public void LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<KoboldSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Settings = loaded;
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[Config] Falha ao ler {SettingsFilePath}: {ex.Message}");
        }

        Settings.Cli.EnforceDependencies();
        Settings.Samplers.EnforceBounds();
    }

    public void SaveSettings()
    {
        Settings.Cli.EnforceDependencies();
        Settings.Samplers.EnforceBounds();

        var dir = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(Settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json, Encoding.UTF8);
        NotifyStateChanged();
    }

    public void ResetToDefaults()
    {
        Settings = new KoboldSettings();
        AutoFillWorkspaceDefaults();
        NotifyStateChanged();
    }

    private void AutoFillWorkspaceDefaults()
    {
        var executables = ScanEngineExecutables();
        if (string.IsNullOrWhiteSpace(Settings.Cli.ExecutablePath) ||
            (!File.Exists(ResolvePath(Settings.Cli.ExecutablePath)) && executables.Count > 0))
        {
            var existingExe = executables.FirstOrDefault(e => File.Exists(ResolvePath(e)));
            if (!string.IsNullOrEmpty(existingExe))
            {
                Settings.Cli.ExecutablePath = existingExe;
            }
        }

        if (string.IsNullOrWhiteSpace(Settings.Cli.ModelPath))
        {
            var models = ScanAvailableModels();
            if (models.Count > 0)
            {
                Settings.Cli.ModelPath = models[0];
            }
        }
    }

    public string GetBaseEndpointUrl()
    {
        var host = Settings.Cli.Host?.Trim();
        var connectHost = string.IsNullOrEmpty(host) || host == "0.0.0.0" ? "127.0.0.1" : host;
        return $"http://{connectHost}:{Settings.Cli.Port}";
    }

    /// <summary>
    /// Constrói a lista exata de argumentos CLI para o koboldcpp.exe seguindo a documentação oficial.
    /// </summary>
    public List<string> BuildCliArgumentsList(bool includeConfigPreset = true)
    {
        var cli = Settings.Cli;
        cli.EnforceDependencies();
        var args = new List<string>();

        // Trava de Config Preset (.kcpps / .kcppt): ignora os demais argumentos CLI exceto controle do launcher
        if (includeConfigPreset && cli.HasConfigPresetLock)
        {
            args.Add("--config");
            args.Add(ResolvePath(cli.ConfigPresetPath));

            if (cli.SkipLauncher)
            {
                args.Add("--skiplauncher");
            }
            else if (cli.ShowGui)
            {
                args.Add("--showgui");
            }

            AppendExtraRawFlags(args, cli.ExtraRawFlags);
            return args;
        }

        // 1. Modelo Principal e Launcher
        if (cli.NoModel)
        {
            args.Add("--nomodel");
        }
        else if (!string.IsNullOrWhiteSpace(cli.ModelPath))
        {
            args.Add("--model");
            foreach (var token in SplitModelTokens(cli.ModelPath))
            {
                args.Add(ResolvePath(token));
            }
        }

        if (cli.SkipLauncher)
        {
            args.Add("--skiplauncher");
        }
        else if (cli.ShowGui)
        {
            args.Add("--showgui");
        }

        if (cli.LaunchBrowser) args.Add("--launch");
        if (cli.SingleInstance) args.Add("--singleinstance");

        if (!string.IsNullOrWhiteSpace(cli.DownloadDir))
        {
            args.Add("--downloaddir");
            args.Add(ResolvePath(cli.DownloadDir));
        }

        if (cli.IgnoreMissing) args.Add("--ignoremissing");

        // 2. Rede Básica
        if (!string.IsNullOrWhiteSpace(cli.Host))
        {
            args.Add("--host");
            args.Add(cli.Host.Trim());
        }

        args.Add("--port");
        args.Add(cli.Port.ToString(CultureInfo.InvariantCulture));

        // 3. Hardware, Memória e GPU
        var backend = cli.Backend?.Trim() ?? "Auto";
        if (backend.Equals("Vulkan", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--usevulkan");
            if (cli.MainGpu >= 0)
            {
                args.Add(cli.MainGpu.ToString(CultureInfo.InvariantCulture));
            }
        }
        else if (backend.Equals("CUDA", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--usecuda");
            if (cli.MainGpu >= 0)
            {
                args.Add(cli.MainGpu.ToString(CultureInfo.InvariantCulture));
            }
            if (!string.IsNullOrWhiteSpace(cli.CudaMmqMode))
            {
                args.Add(cli.CudaMmqMode.Trim());
            }
            if (cli.CudaRowSplit)
            {
                args.Add("rowsplit");
            }
        }
        else if (backend.Equals("CPU", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--usecpu");
        }

        if (cli.Autofit)
        {
            args.Add("--autofit");
        }
        else if (!backend.Equals("CPU", StringComparison.OrdinalIgnoreCase) && !cli.Failsafe)
        {
            args.Add("--gpulayers");
            args.Add(cli.GpuLayers.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.AutofitPadding > 0)
        {
            args.Add("--autofitpadding");
            args.Add(cli.AutofitPadding.ToString(CultureInfo.InvariantCulture));
        }

        args.Add("--contextsize");
        args.Add(cli.ContextSize.ToString(CultureInfo.InvariantCulture));

        if (cli.Threads > 0)
        {
            args.Add("--threads");
            args.Add(cli.Threads.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.BlasThreads > 0)
        {
            args.Add("--blasthreads");
            args.Add(cli.BlasThreads.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.BatchSize != 512)
        {
            args.Add("--batchsize");
            args.Add(cli.BatchSize.ToString(CultureInfo.InvariantCulture));
        }

        if (!cli.FlashAttention)
        {
            args.Add("--noflashattention");
        }

        if (cli.QuantKv > 0)
        {
            args.Add("--quantkv");
            args.Add(cli.QuantKv.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.UseSwa) args.Add("--useswa");
        if (cli.LowVram) args.Add("--lowvram");
        if (cli.UseMmap) args.Add("--usemmap");
        if (cli.UseMlock) args.Add("--usemlock");

        if (cli.MainGpu >= 0 && !backend.Equals("CPU", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--maingpu");
            args.Add(cli.MainGpu.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(cli.DeviceOverride))
        {
            args.Add("--device");
            args.Add(cli.DeviceOverride.Trim());
        }

        if (!cli.Autofit && !string.IsNullOrWhiteSpace(cli.TensorSplit))
        {
            args.Add("--tensor_split");
            foreach (var part in cli.TensorSplit.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                args.Add(part);
            }
        }

        if (cli.NoPipelineParallel) args.Add("--nopipelineparallel");

        if (cli.MoeExperts > 0)
        {
            args.Add("--moeexperts");
            args.Add(cli.MoeExperts.ToString(CultureInfo.InvariantCulture));
        }

        if (!cli.Autofit && cli.MoeCpuLayers > 0)
        {
            args.Add("--moecpu");
            args.Add(cli.MoeCpuLayers.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.NoAvx2) args.Add("--noavx2");
        if (cli.Failsafe) args.Add("--failsafe");
        if (cli.HighPriority) args.Add("--highpriority");
        if (cli.Foreground) args.Add("--foreground");

        // 4. Contexto, Templates, RoPE e LoRA
        if (!cli.FastForwarding)
        {
            args.Add("--nofastforward");
        }
        else if (!cli.ContextShifting && !cli.UseSwa)
        {
            args.Add("--noshift");
        }

        if (cli.FastForwarding && cli.SmartCacheSlots > 0)
        {
            args.Add("--smartcache");
            args.Add(cli.SmartCacheSlots.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.UseJinja) args.Add("--jinja");
        if (cli.UseJinjaTools) args.Add("--jinjatools");

        if (!string.IsNullOrWhiteSpace(cli.JinjaKwargs) && cli.JinjaKwargs.Trim() != "{}")
        {
            args.Add("--jinja_kwargs");
            args.Add(cli.JinjaKwargs.Trim());
        }

        if (!string.IsNullOrWhiteSpace(cli.ChatCompletionsAdapter))
        {
            args.Add("--chatcompletionsadapter");
            args.Add(cli.ChatCompletionsAdapter.Equals("AutoGuess.json", StringComparison.OrdinalIgnoreCase)
                ? "AutoGuess.json"
                : ResolvePath(cli.ChatCompletionsAdapter));
        }

        if (cli.NoBosToken) args.Add("--nobostoken");

        if (cli.CustomRopeEnabled)
        {
            args.Add("--ropeconfig");
            args.Add(cli.RopeFreqScale.ToString("0.##", CultureInfo.InvariantCulture));
            args.Add(cli.RopeFreqBase.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.OverrideNativeContext > 0)
        {
            args.Add("--overridenativecontext");
            args.Add(cli.OverrideNativeContext.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(cli.LoraPath))
        {
            args.Add("--lora");
            args.Add(ResolvePath(cli.LoraPath));
            args.Add("--loramult");
            args.Add(cli.LoraMult.ToString("0.##", CultureInfo.InvariantCulture));
        }

        if (cli.DefaultGenAmount > 0)
        {
            args.Add("--defaultgenamt");
            args.Add(cli.DefaultGenAmount.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(cli.GenDefaultsJson) && cli.GenDefaultsJson.Trim() != "{}")
        {
            args.Add("--gendefaults");
            args.Add(cli.GenDefaultsJson.Trim());
            if (cli.GenDefaultsOverwrite)
            {
                args.Add("--gendefaultsoverwrite");
            }
        }

        if (cli.EnableGuidance) args.Add("--enableguidance");

        if (!string.IsNullOrWhiteSpace(cli.OverrideKv))
        {
            args.Add("--overridekv");
            args.Add(cli.OverrideKv.Trim());
        }

        if (!cli.Autofit && !string.IsNullOrWhiteSpace(cli.OverrideTensors))
        {
            args.Add("--overridetensors");
            args.Add(cli.OverrideTensors.Trim());
        }

        // 5. Multimodal, Áudio, Embeddings e Draft
        if (!string.IsNullOrWhiteSpace(cli.MmprojPath))
        {
            args.Add("--mmproj");
            args.Add(ResolvePath(cli.MmprojPath));
            if (cli.MmprojCpu) args.Add("--mmprojcpu");
            if (cli.VisionMaxRes != 1024)
            {
                args.Add("--visionmaxres");
                args.Add(cli.VisionMaxRes.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (!string.IsNullOrWhiteSpace(cli.WhisperModelPath))
        {
            args.Add("--whispermodel");
            args.Add(ResolvePath(cli.WhisperModelPath));
        }

        if (!string.IsNullOrWhiteSpace(cli.TtsModelPath))
        {
            args.Add("--ttsmodel");
            args.Add(ResolvePath(cli.TtsModelPath));

            if (!string.IsNullOrWhiteSpace(cli.TtsWavTokenizerPath))
            {
                args.Add("--ttswavtokenizer");
                args.Add(ResolvePath(cli.TtsWavTokenizerPath));
            }

            if (!string.IsNullOrWhiteSpace(cli.TtsVoicesDir))
            {
                args.Add("--ttsdir");
                args.Add(ResolvePath(cli.TtsVoicesDir));
            }

            if (cli.TtsGpu) args.Add("--ttsgpu");

            if (cli.TtsThreads > 0)
            {
                args.Add("--ttsthreads");
                args.Add(cli.TtsThreads.ToString(CultureInfo.InvariantCulture));
            }

            if (cli.TtsMaxLen != 4096)
            {
                args.Add("--ttsmaxlen");
                args.Add(cli.TtsMaxLen.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (!string.IsNullOrWhiteSpace(cli.EmbeddingsModelPath))
        {
            args.Add("--embeddingsmodel");
            args.Add(ResolvePath(cli.EmbeddingsModelPath));

            if (cli.EmbeddingsMaxCtx > 0)
            {
                args.Add("--embeddingsmaxctx");
                args.Add(cli.EmbeddingsMaxCtx.ToString(CultureInfo.InvariantCulture));
            }

            if (cli.EmbeddingsGpu) args.Add("--embeddingsgpu");
        }

        if (!string.IsNullOrWhiteSpace(cli.DraftModelPath))
        {
            args.Add("--draftmodel");
            args.Add(ResolvePath(cli.DraftModelPath));

            args.Add("--draftamount");
            args.Add(cli.DraftAmount.ToString(CultureInfo.InvariantCulture));

            if (cli.DraftGpuLayers >= 0)
            {
                args.Add("--draftgpulayers");
                args.Add(cli.DraftGpuLayers.ToString(CultureInfo.InvariantCulture));
            }

            if (!string.IsNullOrWhiteSpace(cli.DraftGpuSplit))
            {
                args.Add("--draftgpusplit");
                foreach (var split in cli.DraftGpuSplit.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    args.Add(split);
                }
            }
        }

        // 6 (Sub-aba 7). Rede, Segurança, MCP, Admin e Debug
        if (cli.RemoteTunnel) args.Add("--remotetunnel");
        if (cli.WebSearch) args.Add("--websearch");

        if (!string.IsNullOrWhiteSpace(cli.McpFilePath))
        {
            args.Add("--mcpfile");
            args.Add(ResolvePath(cli.McpFilePath));
        }

        if (!string.IsNullOrWhiteSpace(cli.Password))
        {
            args.Add("--password");
            args.Add(cli.Password);
        }

        if (!string.IsNullOrWhiteSpace(cli.SslCertPath) && !string.IsNullOrWhiteSpace(cli.SslKeyPath))
        {
            args.Add("--ssl");
            args.Add(ResolvePath(cli.SslCertPath));
            args.Add(ResolvePath(cli.SslKeyPath));
        }

        if (cli.NoCertify) args.Add("--nocertify");

        if (cli.RateLimitSeconds > 0)
        {
            args.Add("--ratelimit");
            args.Add(cli.RateLimitSeconds.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.MaxRequestSizeMb > 0)
        {
            args.Add("--maxrequestsize");
            args.Add(cli.MaxRequestSizeMb.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.GenLimitTokens > 0)
        {
            args.Add("--genlimit");
            args.Add(cli.GenLimitTokens.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.MultiuserLimit >= 0)
        {
            args.Add("--multiuser");
            args.Add(cli.MultiuserLimit.ToString(CultureInfo.InvariantCulture));
        }

        if (cli.Multiplayer) args.Add("--multiplayer");

        if (!string.IsNullOrWhiteSpace(cli.PreloadStoryPath))
        {
            args.Add("--preloadstory");
            args.Add(ResolvePath(cli.PreloadStoryPath));
        }

        if (!string.IsNullOrWhiteSpace(cli.SaveDataFilePath))
        {
            args.Add("--savedatafile");
            args.Add(ResolvePath(cli.SaveDataFilePath));
        }

        if (cli.AdminMode)
        {
            args.Add("--admin");

            if (!string.IsNullOrWhiteSpace(cli.AdminDir))
            {
                args.Add("--admindir");
                args.Add(ResolvePath(cli.AdminDir));
            }

            if (!string.IsNullOrWhiteSpace(cli.AdminPassword))
            {
                args.Add("--adminpassword");
                args.Add(cli.AdminPassword);
            }

            if (cli.AdminUnloadTimeout > 0)
            {
                args.Add("--adminunloadtimeout");
                args.Add(cli.AdminUnloadTimeout.ToString(CultureInfo.InvariantCulture));
            }

            if (cli.RouterMode)
            {
                args.Add("--routermode");
                if (cli.AutoswapMode)
                {
                    args.Add("--autoswapmode");
                }
            }
        }

        if (cli.QuietMode) args.Add("--quiet");

        if (cli.DebugMode > 0)
        {
            args.Add("--debugmode");
            args.Add(cli.DebugMode.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(cli.OnReadyCommand))
        {
            args.Add("--onready");
            args.Add(cli.OnReadyCommand.Trim());
        }

        if (!string.IsNullOrWhiteSpace(cli.HordeModelName) ||
            !string.IsNullOrWhiteSpace(cli.HordeWorkerName) ||
            !string.IsNullOrWhiteSpace(cli.HordeKey))
        {
            if (!string.IsNullOrWhiteSpace(cli.HordeModelName))
            {
                args.Add("--hordemodelname");
                args.Add(cli.HordeModelName.Trim());
            }

            if (!string.IsNullOrWhiteSpace(cli.HordeWorkerName))
            {
                args.Add("--hordeworkername");
                args.Add(cli.HordeWorkerName.Trim());
            }

            if (!string.IsNullOrWhiteSpace(cli.HordeKey))
            {
                args.Add("--hordekey");
                args.Add(cli.HordeKey.Trim());
            }

            if (cli.HordeMaxCtx > 0)
            {
                args.Add("--hordemaxctx");
                args.Add(cli.HordeMaxCtx.ToString(CultureInfo.InvariantCulture));
            }

            args.Add("--hordegenlen");
            args.Add(cli.HordeGenLen.ToString(CultureInfo.InvariantCulture));
        }

        AppendExtraRawFlags(args, cli.ExtraRawFlags);
        return args;
    }

    public string BuildCliCommandPreview()
    {
        var exeDisplay = string.IsNullOrWhiteSpace(Settings.Cli.ExecutablePath)
            ? "koboldcpp.exe"
            : Settings.Cli.ExecutablePath;
        var args = BuildCliArgumentsList();
        var maskedArgs = MaskSensitiveArgs(args);
        return FormatCommandLine(exeDisplay, maskedArgs);
    }

    public string SanitizePrompt(string prompt)
    {
        if (!Settings.Samplers.TrimWhitespace || string.IsNullOrEmpty(prompt))
        {
            return prompt;
        }

        var collapsed = Regex.Replace(prompt, @"(\r?\n){2,}", "\n");
        return collapsed.TrimEnd();
    }

    public Dictionary<string, object?> BuildChatCompletionsPayload(IEnumerable<(string Role, string Content)> messages, bool? overrideStream = null)
    {
        var s = Settings.Samplers;
        s.EnforceBounds();

        var msgList = messages
            .Select(m => new Dictionary<string, string>
            {
                ["role"] = m.Role,
                ["content"] = m.Role == "user" ? SanitizePrompt(m.Content) : m.Content
            })
            .ToList();

        var payload = new Dictionary<string, object?>
        {
            ["messages"] = msgList,
            ["temperature"] = s.Temperature,
            ["max_tokens"] = s.MaxTokens,
            ["rep_pen"] = s.RepPen,
            ["min_p"] = s.MinP,
            ["top_a"] = s.TopA,
            ["tfs"] = s.Tfs,
            ["typical"] = s.Typical,
            ["dynatemp_range"] = s.DynaTempRange,
            ["xtc_probability"] = s.XtcProbability,
            ["dry_multiplier"] = s.DryMultiplier,
            ["mirostat"] = s.Mirostat,
            ["stream"] = overrideStream ?? s.Stream,
            ["trim_sentences"] = s.TrimSentences,
            ["trim_stop"] = s.TrimSentences
        };

        if (s.Mirostat > 0)
        {
            payload["mirostat_tau"] = s.MirostatTau;
            payload["mirostat_eta"] = s.MirostatEta;
        }
        else
        {
            payload["top_p"] = s.TopP;
            payload["top_k"] = s.TopK;
        }

        if (s.XtcProbability > 0)
        {
            payload["xtc_threshold"] = s.XtcThreshold;
        }

        if (string.Equals(s.EosTokenBan, "Unban", StringComparison.OrdinalIgnoreCase))
        {
            payload["use_default_badwordsids"] = false;
            payload["ban_eos_token"] = false;
        }
        else if (string.Equals(s.EosTokenBan, "Ban", StringComparison.OrdinalIgnoreCase))
        {
            payload["use_default_badwordsids"] = true;
            payload["ban_eos_token"] = true;
        }

        var order = ParseSamplerOrder(s.SamplerOrder);
        if (order.Length > 0)
        {
            payload["sampler_order"] = order;
        }

        if (s.StopSequences.Count > 0)
        {
            payload["stop"] = s.StopSequences.Select(UnescapeControlSequences).ToArray();
        }

        if (s.BannedTokens.Count > 0)
        {
            payload["banned_tokens"] = s.BannedTokens.ToArray();
        }

        if (!string.IsNullOrWhiteSpace(s.Grammar))
        {
            payload["grammar"] = s.Grammar;
        }

        var logitBias = TryParseLogitBias(s.LogitBiasJson);
        if (logitBias is { Count: > 0 })
        {
            payload["logit_bias"] = logitBias;
        }

        return payload;
    }

    public string BuildApiPayloadPreviewJson()
    {
        var sample = BuildChatCompletionsPayload([("user", "Exemplo de instrução local")]);
        return JsonSerializer.Serialize(sample, JsonOptions);
    }

    public async Task<(bool Ok, string Message)> StartOrRestartEngineAsync(CancellationToken cancellationToken = default)
    {
        SaveSettings();

        var exeFullPath = ResolvePath(Settings.Cli.ExecutablePath);
        if (!File.Exists(exeFullPath))
        {
            RunState = EngineRunState.Error;
            LastError = $"Executável não encontrado em '{exeFullPath}'. Coloque o koboldcpp.exe na pasta Engine/ ou selecione o arquivo na Página 1.";
            AppendLog($"[Erro] {LastError}");
            NotifyStateChanged();
            return (false, LastError);
        }

        if (!Settings.Cli.NoModel && !Settings.Cli.HasConfigPresetLock && string.IsNullOrWhiteSpace(Settings.Cli.ModelPath))
        {
            RunState = EngineRunState.Error;
            LastError = "Selecione um modelo .gguf/.bin, um preset .kcpps ou ative 'Sem Modelo (UI Only)' antes de iniciar.";
            AppendLog($"[Erro] {LastError}");
            NotifyStateChanged();
            return (false, LastError);
        }

        await StopEngineAsync();

        var args = BuildCliArgumentsList();
        var psi = new ProcessStartInfo
        {
            FileName = exeFullPath,
            WorkingDirectory = Path.GetDirectoryName(exeFullPath) ?? WorkspaceRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        try
        {
            LastError = null;
            RunState = EngineRunState.Starting;
            _appliedCliSignature = BuildCliCommandPreview();
            AppendLog($"[Motor] Iniciando: {_appliedCliSignature}");
            NotifyStateChanged();

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) AppendLog(e.Data);
            };
            proc.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) AppendLog($"[stderr] {e.Data}");
            };
            proc.Exited += (_, _) =>
            {
                if (_process == proc)
                {
                    AppendLog($"[Motor] Processo encerrado (Código: {SafeExitCode(proc)}).");
                    if (RunState != EngineRunState.Stopped)
                    {
                        RunState = EngineRunState.Stopped;
                    }
                    NotifyStateChanged();
                }
            };

            if (!proc.Start())
            {
                RunState = EngineRunState.Error;
                LastError = "Não foi possível iniciar o processo do KoboldCpp.";
                NotifyStateChanged();
                return (false, LastError);
            }

            _process = proc;
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            // Aguarda readiness na API HTTP local (até 45s para modelos grandes)
            var deadline = DateTime.UtcNow.AddSeconds(45);
            while (DateTime.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
            {
                if (proc.HasExited)
                {
                    RunState = EngineRunState.Error;
                    LastError = $"O KoboldCpp encerrou prematuramente (código {SafeExitCode(proc)}). Verifique os logs do motor.";
                    NotifyStateChanged();
                    return (false, LastError);
                }

                if (await ProbeServerAsync(cancellationToken))
                {
                    RunState = EngineRunState.Running;
                    AppendLog($"[Motor] KoboldCpp pronto em {GetBaseEndpointUrl()} (PID {proc.Id}).");
                    NotifyStateChanged();
                    return (true, $"KoboldCpp ativo em {GetBaseEndpointUrl()} (PID {proc.Id})");
                }

                await Task.Delay(750, cancellationToken);
            }

            if (!proc.HasExited)
            {
                NotifyStateChanged();
                return (true, "Processo iniciado e carregando pesos em segundo plano. Acompanhe o console de logs.");
            }

            return (false, LastError ?? "Falha ao inicializar KoboldCpp.");
        }
        catch (Exception ex)
        {
            RunState = EngineRunState.Error;
            LastError = ex.Message;
            AppendLog($"[Exceção] {ex.Message}");
            NotifyStateChanged();
            return (false, ex.Message);
        }
    }

    public async Task StopEngineAsync()
    {
        var proc = _process;
        _process = null;

        if (proc is not null)
        {
            try
            {
                if (!proc.HasExited)
                {
                    AppendLog($"[Motor] Encerrando processo PID {proc.Id}...");
                    proc.Kill(entireProcessTree: true);
                    await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[Aviso] Erro ao finalizar processo: {ex.Message}");
            }
            finally
            {
                proc.Dispose();
            }
        }

        RunState = EngineRunState.Stopped;
        NotifyStateChanged();
    }

    public async Task<bool> ProbeServerAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = GetBaseEndpointUrl();
            using var req = CreateAuthorizedRequest(HttpMethod.Get, $"{baseUrl}/api/extra/version");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(2));

            using var resp = await _httpClient.SendAsync(req, cts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return false;
            }

            var json = await resp.Content.ReadAsStringAsync(cts.Token);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("result", out var resultProp))
            {
                DetectedVersion = resultProp.GetString();
            }

            await RefreshTelemetryMetricsAsync(cts.Token);

            if (_process is { HasExited: false })
            {
                RunState = EngineRunState.Running;
            }
            else if (RunState == EngineRunState.Stopped)
            {
                RunState = EngineRunState.ExternalServer;
            }

            NotifyStateChanged();
            return true;
        }
        catch
        {
            if (_process is null || _process.HasExited)
            {
                if (RunState == EngineRunState.ExternalServer)
                {
                    RunState = EngineRunState.Stopped;
                    NotifyStateChanged();
                }
            }
            return false;
        }
    }

    public async Task RefreshTelemetryMetricsAsync(CancellationToken cancellationToken = default)
    {
        var baseUrl = GetBaseEndpointUrl();
        try
        {
            using var modelReq = CreateAuthorizedRequest(HttpMethod.Get, $"{baseUrl}/api/v1/model");
            using var modelResp = await _httpClient.SendAsync(modelReq, cancellationToken);
            if (modelResp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await modelResp.Content.ReadAsStringAsync(cancellationToken));
                if (doc.RootElement.TryGetProperty("result", out var m))
                {
                    LoadedModelRemote = m.GetString();
                }
            }

            using var ctxReq = CreateAuthorizedRequest(HttpMethod.Get, $"{baseUrl}/api/extra/true_max_context_length");
            using var ctxResp = await _httpClient.SendAsync(ctxReq, cancellationToken);
            if (ctxResp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await ctxResp.Content.ReadAsStringAsync(cancellationToken));
                if (doc.RootElement.TryGetProperty("value", out var v) && v.TryGetInt32(out var ctxVal))
                {
                    TrueMaxContextRemote = ctxVal;
                }
            }

            using var perfReq = CreateAuthorizedRequest(HttpMethod.Get, $"{baseUrl}/api/extra/perf");
            using var perfResp = await _httpClient.SendAsync(perfReq, cancellationToken);
            if (perfResp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await perfResp.Content.ReadAsStringAsync(cancellationToken));
                var root = doc.RootElement;
                if (root.TryGetProperty("last_process", out var lp) && lp.TryGetDouble(out var procSec))
                {
                    LastPromptEvalMs = Math.Round(procSec * 1000.0, 0);
                }
                if (root.TryGetProperty("last_eval", out var le) &&
                    root.TryGetProperty("last_token_count", out var tc) &&
                    le.TryGetDouble(out var evalSec) &&
                    tc.TryGetInt32(out var tokens) &&
                    evalSec > 0.001 && tokens > 0)
                {
                    LastTokensPerSec = Math.Round(tokens / evalSec, 1);
                }
            }
        }
        catch
        {
            // Ignore transient telemetry read errors
        }
    }

    public async Task<(bool Ok, string ReplyText)> SendChatCompletionAsync(
        IEnumerable<(string Role, string Content)> messages,
        Action<string>? onStreamDelta = null,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = GetBaseEndpointUrl();
        var useStream = Settings.Samplers.Stream && onStreamDelta is not null;
        var payload = BuildChatCompletionsPayload(messages, overrideStream: useStream);
        var payloadJson = JsonSerializer.Serialize(payload);

        using var req = CreateAuthorizedRequest(HttpMethod.Post, $"{baseUrl}/v1/chat/completions");
        req.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");

        try
        {
            using var resp = await _httpClient.SendAsync(
                req,
                useStream ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead,
                cancellationToken);

            if (!resp.IsSuccessStatusCode)
            {
                var errBody = await resp.Content.ReadAsStringAsync(cancellationToken);
                return (false, $"HTTP {(int)resp.StatusCode}: {errBody}");
            }

            if (!useStream)
            {
                var body = await resp.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(body);
                var content = doc.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString() ?? string.Empty;

                SavedTurnsCount++;
                await RefreshTelemetryMetricsAsync(cancellationToken);
                NotifyStateChanged();
                return (true, content);
            }

            var sb = new StringBuilder();
            await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                {
                    continue;
                }

                var data = line["data:".Length..].Trim();
                if (data == "[DONE]")
                {
                    break;
                }

                try
                {
                    using var chunkDoc = JsonDocument.Parse(data);
                    var choices = chunkDoc.RootElement.GetProperty("choices");
                    if (choices.GetArrayLength() > 0 &&
                        choices[0].TryGetProperty("delta", out var delta) &&
                        delta.TryGetProperty("content", out var tokenProp))
                    {
                        var piece = tokenProp.GetString();
                        if (!string.IsNullOrEmpty(piece))
                        {
                            sb.Append(piece);
                            onStreamDelta?.Invoke(sb.ToString());
                        }
                    }
                }
                catch
                {
                    // Skip malformed SSE heartbeat chunks
                }
            }

            SavedTurnsCount++;
            await RefreshTelemetryMetricsAsync(cancellationToken);
            NotifyStateChanged();
            return (true, sb.ToString());
        }
        catch (Exception ex)
        {
            return (false, $"Não foi possível conectar ao KoboldCpp em {baseUrl} ({ex.Message}). Verifique se o motor foi inicializado na aba Konfig.");
        }
    }

    // =========================================================================
    // Seção 3 da Especificação: 4 Ações Utilitárias Pontuais
    // =========================================================================
    public Task<UtilityRunResult> RunAnalyzeGgufAsync(string ggufFilePath, CancellationToken ct = default)
    {
        var resolvedModel = ResolvePath(ggufFilePath);
        return ExecuteUtilityCommandAsync(
            "Análise de GGUF (--analyze)",
            ["--analyze", resolvedModel],
            ct);
    }

    public Task<UtilityRunResult> RunBenchmarkAsync(string csvOutputPath, CancellationToken ct = default)
    {
        var args = BuildCliArgumentsList(includeConfigPreset: false);
        args.Add("--benchmark");
        args.Add(ResolvePath(csvOutputPath));
        return ExecuteUtilityCommandAsync("Benchmark de Hardware (--benchmark)", args, ct);
    }

    public Task<UtilityRunResult> ExportConfigAsync(string kcppsOutputPath, CancellationToken ct = default)
    {
        var args = BuildCliArgumentsList(includeConfigPreset: false);
        args.Add("--exportconfig");
        args.Add(ResolvePath(kcppsOutputPath));
        return ExecuteUtilityCommandAsync("Exportar Perfil Nativo (.kcpps)", args, ct);
    }

    public Task<UtilityRunResult> ExportTemplateAsync(string kcpptOutputPath, CancellationToken ct = default)
    {
        var args = BuildCliArgumentsList(includeConfigPreset: false);
        args.Add("--exporttemplate");
        args.Add(ResolvePath(kcpptOutputPath));
        return ExecuteUtilityCommandAsync("Exportar Template Compartilhável (.kcppt)", args, ct);
    }

    private async Task<UtilityRunResult> ExecuteUtilityCommandAsync(string title, List<string> args, CancellationToken ct)
    {
        var exeFullPath = ResolvePath(Settings.Cli.ExecutablePath);
        var cmdPreview = FormatCommandLine(Settings.Cli.ExecutablePath, MaskSensitiveArgs(args));

        if (!File.Exists(exeFullPath))
        {
            return new UtilityRunResult(
                false,
                title,
                cmdPreview,
                $"Executável não encontrado em:\n{exeFullPath}\n\nAdicione o koboldcpp.exe na pasta Engine/ ou selecione o caminho correto na Página 1.");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exeFullPath,
                WorkingDirectory = Path.GetDirectoryName(exeFullPath) ?? WorkspaceRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                return new UtilityRunResult(false, title, cmdPreview, "Falha ao criar o subprocesso utilitário.");
            }

            var stdOutTask = proc.StandardOutput.ReadToEndAsync(ct);
            var stdErrTask = proc.StandardError.ReadToEndAsync(ct);

            await proc.WaitForExitAsync(ct);
            var stdout = await stdOutTask;
            var stderr = await stdErrTask;

            var combined = string.IsNullOrWhiteSpace(stderr)
                ? stdout
                : $"{stdout}\n{stderr}".Trim();

            if (string.IsNullOrWhiteSpace(combined))
            {
                combined = $"Comando concluído com código de saída {proc.ExitCode}.";
            }

            return new UtilityRunResult(proc.ExitCode == 0, title, cmdPreview, combined);
        }
        catch (Exception ex)
        {
            return new UtilityRunResult(false, title, cmdPreview, $"Erro na execução: {ex.Message}");
        }
    }

    private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url)
    {
        var req = new HttpRequestMessage(method, url);
        if (!string.IsNullOrWhiteSpace(Settings.Cli.Password))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.Cli.Password);
        }
        return req;
    }

    private void AppendLog(string line)
    {
        var stamped = $"[{DateTime.Now:HH:mm:ss}] {line}";
        lock (_logLock)
        {
            _engineLogs.Add(stamped);
            if (_engineLogs.Count > 250)
            {
                _engineLogs.RemoveAt(0);
            }
        }
    }

    public void NotifyStateChanged() => OnStateChanged?.Invoke();

    public static bool IsValidOptionalJsonObject(string? raw, out string? errorMessage)
    {
        errorMessage = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                errorMessage = "Deve ser um objeto JSON válido entre chaves { ... }.";
                return false;
            }
            return true;
        }
        catch (JsonException ex)
        {
            errorMessage = $"JSON inválido ({ex.Message})";
            return false;
        }
    }

    private static Dictionary<string, double>? TryParseLogitBias(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, double>();
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.TryGetDouble(out var weight))
                {
                    result[prop.Name] = weight;
                }
            }
            return result;
        }
        catch
        {
            return null;
        }
    }

    private static int[] ParseSamplerOrder(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [6, 0, 1, 3, 4, 2, 5];
        }

        var cleaned = text.Trim().Trim('[', ']');
        var list = new List<int>();
        foreach (var part in cleaned.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            {
                list.Add(n);
            }
        }

        return list.Count > 0 ? [.. list] : [6, 0, 1, 3, 4, 2, 5];
    }

    private static string UnescapeControlSequences(string value) =>
        value.Replace(@"\r\n", "\r\n", StringComparison.Ordinal)
             .Replace(@"\n", "\n", StringComparison.Ordinal)
             .Replace(@"\t", "\t", StringComparison.Ordinal);

    private static IEnumerable<string> SplitModelTokens(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Contains("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("https://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return [trimmed];
    }

    private static void AppendExtraRawFlags(List<string> args, string? rawFlags)
    {
        if (string.IsNullOrWhiteSpace(rawFlags))
        {
            return;
        }

        var matches = Regex.Matches(rawFlags, @"[\""].+?[\""]|[^ ]+");
        foreach (Match match in matches)
        {
            var val = match.Value.Trim('"');
            if (!string.IsNullOrEmpty(val))
            {
                args.Add(val);
            }
        }
    }

    private static List<string> MaskSensitiveArgs(IReadOnlyList<string> args)
    {
        var copy = new List<string>(args.Count);
        for (var i = 0; i < args.Count; i++)
        {
            copy.Add(args[i]);
            if ((args[i] == "--password" || args[i] == "--adminpassword" || args[i] == "--hordekey") &&
                i + 1 < args.Count)
            {
                copy.Add("••••••••");
                i++;
            }
        }
        return copy;
    }

    private static string FormatCommandLine(string executable, IEnumerable<string> args)
    {
        var sb = new StringBuilder();
        sb.Append(QuoteIfNeeded(executable));
        foreach (var arg in args)
        {
            sb.Append(' ').Append(QuoteIfNeeded(arg));
        }
        return sb.ToString();
    }

    private static string QuoteIfNeeded(string token) =>
        token.Any(char.IsWhiteSpace) || token.Contains('"')
            ? $"\"{token.Replace("\"", "\\\"")}\""
            : token;

    private static int SafeExitCode(Process proc)
    {
        try { return proc.ExitCode; }
        catch { return -1; }
    }

    private static string ResolveWorkspaceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BlackHole.sln")) ||
                (Directory.Exists(Path.Combine(dir.FullName, "Engine")) &&
                 Directory.Exists(Path.Combine(dir.FullName, "Models"))))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        return Directory.GetCurrentDirectory();
    }

    public void Dispose()
    {
        var proc = _process;
        _process = null;
        if (proc is not null)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore shutdown cleanup errors
            }
            finally
            {
                proc.Dispose();
            }
        }
    }
}
