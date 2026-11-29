using System.IO;
using System.Text;
using System.Text.Json;
using BlackHole.App.Models;

namespace BlackHole.App.Services;

/// <summary>
/// Persiste Config/voice-settings.json, descobre modelos .bin/.onnx na pasta Models/
/// e centraliza o estado visual unificado para a mini-pílula flutuante (e futuros mascotes).
/// </summary>
public sealed class VoiceConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly KoboldEngineService _engine;

    public string SettingsFilePath => Path.Combine(_engine.WorkspaceRoot, "Config", "voice-settings.json");
    public VoiceSettings Settings { get; private set; } = new();
    public VoiceOverlayStatus OverlayStatus { get; private set; } = new(VoiceOverlayState.Idle, "Voz em Standby", string.Empty, false, false);

    public event Action? OnSettingsChanged;
    public event Action<VoiceOverlayStatus>? OnOverlayStatusChanged;

    public VoiceConfigService(KoboldEngineService engine)
    {
        _engine = engine;
        Load();
        AutoDetectWorkspaceModels();
    }

    public string ResolvePath(string pathOrRelative) => _engine.ResolvePath(pathOrRelative);
    public string ToWorkspaceRelativeIfInside(string fullPath) => _engine.ToWorkspaceRelativeIfInside(fullPath);
    public string ModelsDirectory => _engine.ModelsDirectory;
    public string LogsDirectory => Path.Combine(_engine.WorkspaceRoot, "Logs");

    public IReadOnlyList<string> ScanWhisperModels()
    {
        var results = new List<string>();
        if (Directory.Exists(_engine.ModelsDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(_engine.ModelsDirectory, "*.bin", SearchOption.AllDirectories))
            {
                results.Add(_engine.ToWorkspaceRelativeIfInside(file));
            }
        }
        return results;
    }

    public IReadOnlyList<string> ScanKokoroModels()
    {
        var results = new List<string>();
        if (Directory.Exists(_engine.ModelsDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(_engine.ModelsDirectory, "*.onnx", SearchOption.AllDirectories))
            {
                results.Add(_engine.ToWorkspaceRelativeIfInside(file));
            }
        }

        // Também verifica se o modelo padrão do KokoroSharp existe no diretório executável
        var appDirOnnx = Path.Combine(AppContext.BaseDirectory, "kokoro.onnx");
        if (File.Exists(appDirOnnx))
        {
            results.Add(appDirOnnx);
        }

        return results;
    }

    public void Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<VoiceSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Settings = loaded;
                }
            }
        }
        catch
        {
            // Mantém defaults seguros se o JSON estiver corrompido
        }

        Settings.EnforceBounds();
    }

    public void Save()
    {
        Settings.EnforceBounds();
        var dir = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(Settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json, Encoding.UTF8);
        OnSettingsChanged?.Invoke();
    }

    public void NotifySettingsChanged() => OnSettingsChanged?.Invoke();

    public void PublishOverlayStatus(VoiceOverlayStatus status)
    {
        OverlayStatus = status;
        OnOverlayStatusChanged?.Invoke(status);
    }

    private void AutoDetectWorkspaceModels()
    {
        var binModels = ScanWhisperModels();
        if (binModels.Count > 0)
        {
            if (!File.Exists(ResolvePath(Settings.WhisperSmallModelPath)))
            {
                var small = binModels.FirstOrDefault(f => f.Contains("small", StringComparison.OrdinalIgnoreCase)) ?? binModels[0];
                Settings.WhisperSmallModelPath = small;
            }

            if (!File.Exists(ResolvePath(Settings.WhisperLargeTurboModelPath)))
            {
                var turbo = binModels.FirstOrDefault(f =>
                    f.Contains("turbo", StringComparison.OrdinalIgnoreCase) ||
                    f.Contains("large", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(turbo))
                {
                    Settings.WhisperLargeTurboModelPath = turbo;
                }
            }
        }

        var onnxModels = ScanKokoroModels();
        if (onnxModels.Count > 0 && !File.Exists(ResolvePath(Settings.KokoroModelPath)))
        {
            var kokoro = onnxModels.FirstOrDefault(f => f.Contains("kokoro", StringComparison.OrdinalIgnoreCase)) ?? onnxModels[0];
            Settings.KokoroModelPath = kokoro;
        }
    }
}
