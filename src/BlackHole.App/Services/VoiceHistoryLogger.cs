using System.IO;
using System.Text;

namespace BlackHole.App.Services;

/// <summary>
/// Gerencia os 2 arquivos separados de registro (Append-Only) para Whisper e Kokoro,
/// destinados exclusivamente à consulta humana posterior sem interferir no contexto da LLM.
/// </summary>
public sealed class VoiceHistoryLogger : IDisposable
{
    private readonly KoboldEngineService _engine;
    private readonly SemaphoreSlim _whisperLock = new(1, 1);
    private readonly SemaphoreSlim _kokoroLock = new(1, 1);

    public event Action? OnHistoryUpdated;

    public VoiceHistoryLogger(KoboldEngineService engine)
    {
        _engine = engine;
    }

    public string ResolveLogPath(string configuredPath) => _engine.ResolvePath(configuredPath);

    public async Task AppendWhisperAsync(
        string configuredPath,
        string origin,
        string profileName,
        string modelLabel,
        TimeSpan audioDuration,
        string text,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var fullPath = ResolveLogPath(configuredPath);
        EnsureParentDirectory(fullPath);

        var cleanText = text.Replace("\r\n", " ").Replace('\n', ' ').Trim();
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{origin}] [{profileName} | {modelLabel} | {audioDuration.TotalSeconds:0.0}s] {cleanText}{Environment.NewLine}";

        await _whisperLock.WaitAsync(cancellationToken);
        try
        {
            await File.AppendAllTextAsync(fullPath, line, Encoding.UTF8, cancellationToken);
        }
        finally
        {
            _whisperLock.Release();
        }

        OnHistoryUpdated?.Invoke();
    }

    public async Task AppendKokoroAsync(
        string configuredPath,
        string origin,
        string voiceName,
        float speed,
        string text,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var fullPath = ResolveLogPath(configuredPath);
        EnsureParentDirectory(fullPath);

        var cleanText = text.Replace("\r\n", " ").Replace('\n', ' ').Trim();
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{origin}] [{voiceName} | {speed:0.00}x] {cleanText}{Environment.NewLine}";

        await _kokoroLock.WaitAsync(cancellationToken);
        try
        {
            await File.AppendAllTextAsync(fullPath, line, Encoding.UTF8, cancellationToken);
        }
        finally
        {
            _kokoroLock.Release();
        }

        OnHistoryUpdated?.Invoke();
    }

    public IReadOnlyList<string> ReadRecentLines(string configuredPath, int maxLines = 25)
    {
        try
        {
            var fullPath = ResolveLogPath(configuredPath);
            if (!File.Exists(fullPath))
            {
                return [];
            }

            var lines = File.ReadAllLines(fullPath, Encoding.UTF8)
                .Where(static l => !string.IsNullOrWhiteSpace(l))
                .ToList();

            if (lines.Count <= maxLines)
            {
                lines.Reverse();
                return lines;
            }

            var recent = lines.GetRange(lines.Count - maxLines, maxLines);
            recent.Reverse();
            return recent;
        }
        catch
        {
            return [];
        }
    }

    private static void EnsureParentDirectory(string fullPath)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    public void Dispose()
    {
        _whisperLock.Dispose();
        _kokoroLock.Dispose();
    }
}
