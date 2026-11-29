using System.Text.Json.Serialization;

namespace BlackHole.App.Models;

public enum VoiceMemoryMode
{
    Standby = 0,
    Ephemeral = 1
}

public enum WhisperProfileKind
{
    SmallFast = 0,
    LargeV3Turbo = 1
}

public enum VoiceComputeDevice
{
    AutoGpu = 0,
    CpuOnly = 1
}

public enum KokoroPlaybackMode
{
    StreamingPreBuffer = 0,
    ContinuousFullBuffer = 1
}

public enum VoiceOverlayVisualMode
{
    MiniPill = 0,
    MascotSpriteSheet = 1 // Reservado para o Roadmap futuro de Mascotes
}

public enum VoiceOverlayState
{
    Idle = 0,
    Listening = 1,
    Transcribing = 2,
    Synthesizing = 3,
    Speaking = 4,
    StoppedWithAudio = 5,
    Error = 6
}

public sealed class HotkeyBindingConfig
{
    public bool Ctrl { get; set; } = true;
    public bool Alt { get; set; } = true;
    public bool Shift { get; set; }
    public bool Win { get; set; }
    public uint VirtualKey { get; set; } = 0x20; // VK_SPACE
    public string KeyLabel { get; set; } = "Space";

    [JsonIgnore]
    public uint Win32Modifiers
    {
        get
        {
            uint mod = 0x4000; // MOD_NOREPEAT
            if (Alt) mod |= 0x0001;
            if (Ctrl) mod |= 0x0002;
            if (Shift) mod |= 0x0004;
            if (Win) mod |= 0x0008;
            return mod;
        }
    }

    [JsonIgnore]
    public string DisplayText
    {
        get
        {
            var parts = new List<string>(5);
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");
            parts.Add(string.IsNullOrWhiteSpace(KeyLabel) ? $"0x{VirtualKey:X2}" : KeyLabel);
            return string.Join(" + ", parts);
        }
    }
}

public sealed class VoiceSettings
{
    // ---- Whisper (STT) ----
    public WhisperProfileKind ActiveWhisperProfile { get; set; } = WhisperProfileKind.SmallFast;
    public string WhisperSmallModelPath { get; set; } = @"Models\ggml-small.bin";
    public VoiceMemoryMode WhisperSmallMode { get; set; } = VoiceMemoryMode.Standby;
    public string WhisperLargeTurboModelPath { get; set; } = @"Models\ggml-large-v3-turbo-q5_0.bin";
    public VoiceMemoryMode WhisperLargeTurboMode { get; set; } = VoiceMemoryMode.Ephemeral;
    public VoiceComputeDevice WhisperComputeDevice { get; set; } = VoiceComputeDevice.AutoGpu;
    public int WhisperGpuDevice { get; set; }
    public int WhisperThreads { get; set; }
    public string WhisperLanguage { get; set; } = "pt";
    public bool WhisperFlashAttention { get; set; } = true;
    public int InputDeviceNumber { get; set; } = -1; // -1 = Microfone padrão do Windows
    public bool AutoSendChatOnDictation { get; set; }

    // ---- Kokoro (TTS FP32 ONNX CPU Universal: Intel + NVIDIA + Full AMD) ----
    public string KokoroModelPath { get; set; } = @"Models\kokoro.onnx";
    public VoiceMemoryMode KokoroMemoryMode { get; set; } = VoiceMemoryMode.Standby;
    public VoiceComputeDevice KokoroComputeDevice { get; set; } = VoiceComputeDevice.CpuOnly;
    public int KokoroGpuDevice { get; set; }
    public int KokoroCpuThreads { get; set; } // 0 = automático (núcleos físicos)
    public string KokoroVoiceName { get; set; } = "pf_dora";
    public bool KokoroVoiceMixEnabled { get; set; }
    public string KokoroVoiceMixA { get; set; } = "pm_alex";
    public string KokoroVoiceMixB { get; set; } = "pm_santa";
    public float KokoroVoiceMixRatioA { get; set; } = 0.55f; // 55% Voz A / 45% Voz B
    public float KokoroSpeed { get; set; } = 1.0f;
    public int KokoroMaxSegmentChars { get; set; } = 180;
    public KokoroPlaybackMode KokoroPlaybackMode { get; set; } = KokoroPlaybackMode.StreamingPreBuffer;
    public int KokoroPreBufferChunks { get; set; } = 2;
    public bool KokoroDisableMemoryPattern { get; set; } = true;
    public bool KokoroDisableCpuMemArena { get; set; } = true;
    public bool KokoroAutoReadChat { get; set; }
    public int OutputDeviceNumber { get; set; } = -1; // -1 = Saída padrão do Windows
    public float OutputVolume { get; set; } = 1.0f;

    // ---- Modo Global, Overlay & Bandeja ----
    public bool GlobalHotkeysEnabled { get; set; } = true;
    public HotkeyBindingConfig WhisperHotkey { get; set; } = new()
    {
        Ctrl = true,
        Alt = true,
        Shift = false,
        Win = false,
        VirtualKey = 0x20, // Space
        KeyLabel = "Space"
    };

    public HotkeyBindingConfig KokoroHotkey { get; set; } = new()
    {
        Ctrl = true,
        Alt = true,
        Shift = false,
        Win = false,
        VirtualKey = 0x53, // S
        KeyLabel = "S"
    };

    public bool ShowFloatingPill { get; set; } = true;
    public VoiceOverlayVisualMode OverlayVisualMode { get; set; } = VoiceOverlayVisualMode.MiniPill;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool PreserveClipboard { get; set; } = true;

    // ---- Gestão de VRAM / RAM DDR3 ----
    public bool VramGuardEnabled { get; set; } = true;
    public int VramSafetyMarginMb { get; set; } = 900;
    public bool AllowKoboldRouterSwapOnLowVram { get; set; }

    // ---- Arquivos Separados de Histórico (Append-Only) ----
    public bool EnableWhisperHistoryLog { get; set; } = true;
    public string WhisperHistoryLogPath { get; set; } = @"Logs\whisper_history.log";
    public bool EnableKokoroHistoryLog { get; set; } = true;
    public string KokoroHistoryLogPath { get; set; } = @"Logs\kokoro_history.log";

    [JsonIgnore]
    public string ActiveWhisperModelPath =>
        ActiveWhisperProfile == WhisperProfileKind.SmallFast
            ? WhisperSmallModelPath
            : WhisperLargeTurboModelPath;

    [JsonIgnore]
    public VoiceMemoryMode ActiveWhisperMemoryMode =>
        ActiveWhisperProfile == WhisperProfileKind.SmallFast
            ? WhisperSmallMode
            : WhisperLargeTurboMode;

    [JsonIgnore]
    public string ActiveKokoroVoiceLabel => KokoroVoiceMixEnabled
        ? $"Mix ({KokoroVoiceMixA} {(int)Math.Round(KokoroVoiceMixRatioA * 100)}% + {KokoroVoiceMixB} {(int)Math.Round((1f - KokoroVoiceMixRatioA) * 100)}%)"
        : KokoroVoiceName;

    public void EnforceBounds()
    {
        WhisperGpuDevice = Math.Clamp(WhisperGpuDevice, 0, 7);
        WhisperThreads = Math.Clamp(WhisperThreads, 0, 64);
        KokoroGpuDevice = Math.Clamp(KokoroGpuDevice, 0, 7);
        KokoroCpuThreads = Math.Clamp(KokoroCpuThreads, 0, 64);
        KokoroVoiceMixRatioA = Math.Clamp(KokoroVoiceMixRatioA, 0.05f, 0.95f);
        KokoroSpeed = Math.Clamp(KokoroSpeed, 0.5f, 2.0f);
        KokoroMaxSegmentChars = Math.Clamp(KokoroMaxSegmentChars, 60, 400);
        KokoroPreBufferChunks = Math.Clamp(KokoroPreBufferChunks, 1, 4);
        OutputVolume = Math.Clamp(OutputVolume, 0.05f, 1.0f);
        VramSafetyMarginMb = Math.Clamp(VramSafetyMarginMb, 256, 4096);

        if (string.IsNullOrWhiteSpace(WhisperLanguage)) WhisperLanguage = "pt";
        if (string.IsNullOrWhiteSpace(KokoroVoiceName)) KokoroVoiceName = "pf_dora";
        if (string.IsNullOrWhiteSpace(KokoroVoiceMixA)) KokoroVoiceMixA = "pm_alex";
        if (string.IsNullOrWhiteSpace(KokoroVoiceMixB)) KokoroVoiceMixB = "pm_santa";
        if (string.IsNullOrWhiteSpace(WhisperHistoryLogPath)) WhisperHistoryLogPath = @"Logs\whisper_history.log";
        if (string.IsNullOrWhiteSpace(KokoroHistoryLogPath)) KokoroHistoryLogPath = @"Logs\kokoro_history.log";
    }
}

public sealed record AudioDeviceOption(int DeviceNumber, string Name);

public sealed record GpuVramSnapshot(
    bool Available,
    string AdapterName,
    double DedicatedTotalMb,
    double BudgetMb,
    double CurrentUsageMb,
    double AvailableMb,
    double SystemRamTotalMb,
    double SystemRamUsedMb,
    double SystemRamAvailableMb,
    string TelemetrySource,
    DateTime CapturedAt,
    string? Note = null);

public sealed record VoiceOverlayStatus(
    VoiceOverlayState State,
    string Title,
    string Detail,
    bool CanStop,
    bool CanReplay,
    float AudioLevel = 0f);
