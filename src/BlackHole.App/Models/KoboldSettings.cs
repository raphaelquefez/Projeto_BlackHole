using System.Text.Json.Serialization;

namespace BlackHole.App.Models;

public sealed class KoboldSettings
{
    public KoboldCliConfig Cli { get; set; } = new();
    public KoboldSamplerConfig Samplers { get; set; } = new();
}

/// <summary>
/// Argumentos de inicialização do processo koboldcpp.exe (Escopo CLI — exige reinicialização do motor).
/// </summary>
public sealed class KoboldCliConfig
{
    // =========================================================================
    // Página 1 (Sub-aba 2): Modelo Principal e Launcher
    // =========================================================================
    public string ExecutablePath { get; set; } = @"Engine\koboldcpp.exe";
    public string ModelPath { get; set; } = string.Empty;
    public string ConfigPresetPath { get; set; } = string.Empty;
    public bool NoModel { get; set; } = false;
    public bool SkipLauncher { get; set; } = true;
    public bool ShowGui { get; set; } = false;
    public bool LaunchBrowser { get; set; } = false;
    public bool SingleInstance { get; set; } = true;
    public string DownloadDir { get; set; } = string.Empty;
    public bool IgnoreMissing { get; set; } = false;

    // =========================================================================
    // Página 3 (Sub-aba 3): Hardware, Memória e GPU
    // =========================================================================
    public string Backend { get; set; } = "Auto"; // Auto, Vulkan, CUDA, CPU
    public int GpuLayers { get; set; } = -1;      // -1..128
    public bool Autofit { get; set; } = false;
    public int AutofitPadding { get; set; } = 0;  // 0..4096 MB
    public int ContextSize { get; set; } = 8192;  // 256..262144
    public int Threads { get; set; } = 0;         // 0..64 (0 = auto)
    public int BlasThreads { get; set; } = 0;     // 0..64 (0 = igual a --threads)
    public int BatchSize { get; set; } = 512;     // -1, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096
    public bool FlashAttention { get; set; } = true; // OFF envia --noflashattention
    public int QuantKv { get; set; } = 0;         // 0=F16, 1=Q8, 2=Q4, 3=BF16
    public bool UseSwa { get; set; } = false;     // Incompatível com ContextShifting
    public bool LowVram { get; set; } = false;
    public bool UseMmap { get; set; } = false;
    public bool UseMlock { get; set; } = false;
    public string CudaMmqMode { get; set; } = string.Empty; // "", "mmq", "nommq"
    public bool CudaRowSplit { get; set; } = false;
    public int MainGpu { get; set; } = -1;        // -1 = Auto / Todas, 0..7 = Índice explícito
    public string DeviceOverride { get; set; } = string.Empty;
    public string TensorSplit { get; set; } = string.Empty;
    public bool NoPipelineParallel { get; set; } = false;
    public int MoeExperts { get; set; } = 0;      // 0..64
    public int MoeCpuLayers { get; set; } = 0;    // 0..999
    public bool NoAvx2 { get; set; } = false;
    public bool Failsafe { get; set; } = false;
    public bool HighPriority { get; set; } = false;
    public bool Foreground { get; set; } = false;

    // =========================================================================
    // Página 4 (Sub-aba 4): Contexto, Templates, RoPE e LoRA
    // =========================================================================
    public bool ContextShifting { get; set; } = true; // OFF envia --noshift
    public bool FastForwarding { get; set; } = true;  // OFF envia --nofastforward e desativa ContextShifting
    public int SmartCacheSlots { get; set; } = 0;     // 0..16 (exige FastForwarding)
    public bool UseJinja { get; set; } = false;
    public bool UseJinjaTools { get; set; } = false;
    public string JinjaKwargs { get; set; } = string.Empty;
    public string ChatCompletionsAdapter { get; set; } = string.Empty;
    public bool NoBosToken { get; set; } = false;
    public bool CustomRopeEnabled { get; set; } = false;
    public double RopeFreqScale { get; set; } = 1.0;  // 0.1..2.0
    public int RopeFreqBase { get; set; } = 10000;    // 1000..1000000
    public int OverrideNativeContext { get; set; } = 0; // 0..262144
    public string LoraPath { get; set; } = string.Empty;
    public double LoraMult { get; set; } = 1.0;       // 0.0..2.0
    public int DefaultGenAmount { get; set; } = 0;    // 0..8192
    public string GenDefaultsJson { get; set; } = string.Empty;
    public bool GenDefaultsOverwrite { get; set; } = false;
    public bool EnableGuidance { get; set; } = false;
    public string OverrideKv { get; set; } = string.Empty;
    public string OverrideTensors { get; set; } = string.Empty;

    // =========================================================================
    // Página 5 (Sub-aba 5): Multimodal, Áudio, Embeddings e Draft
    // =========================================================================
    public string MmprojPath { get; set; } = string.Empty;
    public bool MmprojCpu { get; set; } = false;
    public int VisionMaxRes { get; set; } = 1024;     // 512..2048
    public string WhisperModelPath { get; set; } = string.Empty;
    public string TtsModelPath { get; set; } = string.Empty;
    public string TtsWavTokenizerPath { get; set; } = string.Empty;
    public string TtsVoicesDir { get; set; } = string.Empty;
    public bool TtsGpu { get; set; } = false;
    public int TtsThreads { get; set; } = 0;         // 0..32
    public int TtsMaxLen { get; set; } = 4096;        // 256..8192
    public string EmbeddingsModelPath { get; set; } = string.Empty;
    public int EmbeddingsMaxCtx { get; set; } = 0;    // 0..8192
    public bool EmbeddingsGpu { get; set; } = false;
    public string DraftModelPath { get; set; } = string.Empty;
    public int DraftAmount { get; set; } = 8;         // 1..32
    public int DraftGpuLayers { get; set; } = -1;     // -1..128 (-1 = full offload)
    public string DraftGpuSplit { get; set; } = string.Empty;

    // =========================================================================
    // Página 6 (Sub-aba 7): Rede, Segurança, MCP, Admin e Debug
    // =========================================================================
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5001;             // 1024..65535
    public bool RemoteTunnel { get; set; } = false;
    public bool WebSearch { get; set; } = false;
    public string McpFilePath { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string SslCertPath { get; set; } = string.Empty;
    public string SslKeyPath { get; set; } = string.Empty;
    public bool NoCertify { get; set; } = false;
    public int RateLimitSeconds { get; set; } = 0;    // 0..60
    public int MaxRequestSizeMb { get; set; } = 0;    // 0..512
    public int GenLimitTokens { get; set; } = 0;      // 0..16384
    public int MultiuserLimit { get; set; } = -1;     // -1 = Padrão KoboldCpp (ativo), 0 = Desativado (--multiuser 0), 1..64 = Limite
    public bool Multiplayer { get; set; } = false;
    public string PreloadStoryPath { get; set; } = string.Empty;
    public string SaveDataFilePath { get; set; } = string.Empty;
    public bool AdminMode { get; set; } = false;
    public string AdminDir { get; set; } = string.Empty;
    public string AdminPassword { get; set; } = string.Empty;
    public int AdminUnloadTimeout { get; set; } = 0;  // 0..3600
    public bool RouterMode { get; set; } = false;
    public bool AutoswapMode { get; set; } = false;
    public bool QuietMode { get; set; } = false;
    public int DebugMode { get; set; } = 0;           // 0..2
    public string OnReadyCommand { get; set; } = string.Empty;
    public string HordeModelName { get; set; } = string.Empty;
    public string HordeWorkerName { get; set; } = string.Empty;
    public string HordeKey { get; set; } = string.Empty;
    public int HordeMaxCtx { get; set; } = 0;         // 0..32768 (0 = acompanha ContextSize)
    public int HordeGenLen { get; set; } = 256;       // 64..2048
    public string ExtraRawFlags { get; set; } = string.Empty;

    [JsonIgnore]
    public bool HasConfigPresetLock => !string.IsNullOrWhiteSpace(ConfigPresetPath);

    public void EnforceDependencies()
    {
        ContextSize = Math.Clamp(ContextSize, 256, 262144);
        Port = Math.Clamp(Port, 1024, 65535);
        GpuLayers = Math.Clamp(GpuLayers, -1, 128);
        AutofitPadding = Math.Clamp(AutofitPadding, 0, 4096);
        Threads = Math.Clamp(Threads, 0, 64);
        BlasThreads = Math.Clamp(BlasThreads, 0, 64);
        QuantKv = Math.Clamp(QuantKv, 0, 3);
        MainGpu = Math.Clamp(MainGpu, -1, 7);
        MoeExperts = Math.Clamp(MoeExperts, 0, 64);
        MoeCpuLayers = Math.Clamp(MoeCpuLayers, 0, 999);
        SmartCacheSlots = Math.Clamp(SmartCacheSlots, 0, 16);
        RopeFreqScale = Math.Clamp(Math.Round(RopeFreqScale, 2), 0.1, 2.0);
        RopeFreqBase = Math.Clamp(RopeFreqBase, 1000, 1000000);
        OverrideNativeContext = Math.Clamp(OverrideNativeContext, 0, 262144);
        LoraMult = Math.Clamp(Math.Round(LoraMult, 2), 0.0, 2.0);
        DefaultGenAmount = Math.Clamp(DefaultGenAmount, 0, 8192);
        VisionMaxRes = Math.Clamp(VisionMaxRes, 512, 2048);
        TtsThreads = Math.Clamp(TtsThreads, 0, 32);
        TtsMaxLen = Math.Clamp(TtsMaxLen, 256, 8192);
        EmbeddingsMaxCtx = Math.Clamp(EmbeddingsMaxCtx, 0, 8192);
        DraftAmount = Math.Clamp(DraftAmount, 1, 32);
        DraftGpuLayers = Math.Clamp(DraftGpuLayers, -1, 128);
        RateLimitSeconds = Math.Clamp(RateLimitSeconds, 0, 60);
        MaxRequestSizeMb = Math.Clamp(MaxRequestSizeMb, 0, 512);
        GenLimitTokens = Math.Clamp(GenLimitTokens, 0, 16384);
        MultiuserLimit = Math.Clamp(MultiuserLimit, -1, 64);
        AdminUnloadTimeout = Math.Clamp(AdminUnloadTimeout, 0, 3600);
        DebugMode = Math.Clamp(DebugMode, 0, 2);
        HordeMaxCtx = Math.Clamp(HordeMaxCtx, 0, 32768);
        HordeGenLen = Math.Clamp(HordeGenLen, 64, 2048);

        if (SkipLauncher)
        {
            ShowGui = false;
        }

        if (string.Equals(Backend, "CPU", StringComparison.OrdinalIgnoreCase) || Failsafe || NoAvx2)
        {
            if (string.Equals(Backend, "CPU", StringComparison.OrdinalIgnoreCase) || Failsafe)
            {
                GpuLayers = 0;
                Autofit = false;
            }
        }

        if (!FastForwarding)
        {
            ContextShifting = false;
            SmartCacheSlots = 0;
        }

        if (UseSwa)
        {
            ContextShifting = false;
        }

        if (!AdminMode)
        {
            RouterMode = false;
            AutoswapMode = false;
        }
        else if (!RouterMode)
        {
            AutoswapMode = false;
        }
    }
}

/// <summary>
/// Parâmetros de amostragem e geração enviados por requisição JSON em tempo real (sem reiniciar o KoboldCpp).
/// </summary>
public sealed class KoboldSamplerConfig
{
    public double Temperature { get; set; } = 0.70;    // 0.0..2.0, step 0.05
    public int MaxTokens { get; set; } = 512;          // 16..8192, step 16
    public double TopP { get; set; } = 0.92;           // 0.0..1.0, step 0.01 (1.0 off, ignorado se mirostat > 0)
    public double RepPen { get; set; } = 1.10;         // 1.0..3.0, step 0.05 (1.0 off)
    public int TopK { get; set; } = 0;                 // 0..200, step 1 (0 off, ignorado se mirostat > 0)
    public double MinP { get; set; } = 0.00;           // 0.0..1.0, step 0.01 (0.0 off)
    public double TopA { get; set; } = 0.00;           // 0.0..1.0, step 0.01 (0.0 off)
    public double Tfs { get; set; } = 1.00;            // 0.0..1.0, step 0.01 (1.0 off)
    public double Typical { get; set; } = 1.00;        // 0.0..1.0, step 0.01 (1.0 off)
    public double DynaTempRange { get; set; } = 0.00;  // 0.0..1.0, step 0.05 (0.0 off)
    public double XtcThreshold { get; set; } = 0.15;   // 0.0..0.5, step 0.01 (ativo se xtc_probability > 0)
    public double XtcProbability { get; set; } = 0.00; // 0.0..1.0, step 0.05 (0.0 off)
    public double DryMultiplier { get; set; } = 0.0;   // 0.0..3.0, step 0.1 (0.0 off)
    public int Mirostat { get; set; } = 0;             // 0, 1, 2
    public double MirostatTau { get; set; } = 5.0;     // 0.0..10.0
    public double MirostatEta { get; set; } = 0.10;    // 0.01..1.0
    public bool Stream { get; set; } = true;
    public string EosTokenBan { get; set; } = "Auto";  // Auto, Unban, Ban
    public bool TrimSentences { get; set; } = false;
    public bool TrimWhitespace { get; set; } = true;
    public string SamplerOrder { get; set; } = "6, 0, 1, 3, 4, 2, 5";
    public List<string> StopSequences { get; set; } = [];
    public List<string> BannedTokens { get; set; } = [];
    public string Grammar { get; set; } = string.Empty;
    public string LogitBiasJson { get; set; } = string.Empty;

    public void EnforceBounds()
    {
        Temperature = Math.Clamp(Math.Round(Temperature, 2), 0.0, 2.0);
        MaxTokens = Math.Clamp(MaxTokens, 16, 8192);
        TopP = Math.Clamp(Math.Round(TopP, 2), 0.0, 1.0);
        RepPen = Math.Clamp(Math.Round(RepPen, 2), 1.0, 3.0);
        TopK = Math.Clamp(TopK, 0, 200);
        MinP = Math.Clamp(Math.Round(MinP, 2), 0.0, 1.0);
        TopA = Math.Clamp(Math.Round(TopA, 2), 0.0, 1.0);
        Tfs = Math.Clamp(Math.Round(Tfs, 2), 0.0, 1.0);
        Typical = Math.Clamp(Math.Round(Typical, 2), 0.0, 1.0);
        DynaTempRange = Math.Clamp(Math.Round(DynaTempRange, 2), 0.0, 1.0);
        XtcThreshold = Math.Clamp(Math.Round(XtcThreshold, 2), 0.0, 0.5);
        XtcProbability = Math.Clamp(Math.Round(XtcProbability, 2), 0.0, 1.0);
        DryMultiplier = Math.Clamp(Math.Round(DryMultiplier, 2), 0.0, 3.0);
        Mirostat = Math.Clamp(Mirostat, 0, 2);
        MirostatTau = Math.Clamp(Math.Round(MirostatTau, 2), 0.0, 10.0);
        MirostatEta = Math.Clamp(Math.Round(MirostatEta, 2), 0.01, 1.0);
    }
}

public enum EngineRunState
{
    Stopped,
    Starting,
    Running,
    ExternalServer,
    Error
}

public sealed record UtilityRunResult(bool Success, string Title, string CommandLine, string Output);
