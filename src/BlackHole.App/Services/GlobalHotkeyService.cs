using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using BlackHole.App.Models;

namespace BlackHole.App.Services;

/// <summary>
/// Registra atalhos globais do Windows (Win32 RegisterHotKey) e executa colagem/captura de texto
/// em qualquer janela externa preservando integralmente o conteúdo prévio do Clipboard do usuário.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotKey = 0x0312;
    private const int HotkeyIdWhisper = 0x4248; // "BH"
    private const int HotkeyIdKokoro = 0x4249;

    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12;     // Alt
    private const ushort VkShift = 0x10;
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const ushort VkC = 0x43;
    private const ushort VkV = 0x56;

    private const uint InputKeyboard = 1;
    private const uint KeyEventFKeyUp = 0x0002;

    private readonly VoiceConfigService _config;
    private readonly WhisperService _whisper;
    private readonly KokoroService _kokoro;

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _whisperRegistered;
    private bool _kokoroRegistered;
    private int _processingKokoro;
    private int _processingWhisper;

    public bool IsWhisperHotkeyActive => _whisperRegistered;
    public bool IsKokoroHotkeyActive => _kokoroRegistered;
    public string? LastHotkeyError { get; private set; }

    public event Action? OnStatusChanged;
    public event Action<string>? OnChatDictationReceived;

    public GlobalHotkeyService(
        VoiceConfigService config,
        WhisperService whisper,
        KokoroService kokoro)
    {
        _config = config;
        _whisper = whisper;
        _kokoro = kokoro;
        _config.OnSettingsChanged += RefreshRegistrations;
    }

    public void AttachToWindow(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
        RefreshRegistrations();
    }

    public void RefreshRegistrations()
    {
        if (_hwnd == IntPtr.Zero) return;

        Application.Current?.Dispatcher.Invoke(() =>
        {
            UnregisterAllLocked();
            LastHotkeyError = null;

            var s = _config.Settings;
            if (!s.GlobalHotkeysEnabled)
            {
                OnStatusChanged?.Invoke();
                return;
            }

            if (s.WhisperHotkey.VirtualKey != 0)
            {
                _whisperRegistered = RegisterHotKey(_hwnd, HotkeyIdWhisper, s.WhisperHotkey.Win32Modifiers, s.WhisperHotkey.VirtualKey);
                if (!_whisperRegistered)
                {
                    LastHotkeyError = $"Não foi possível registrar atalho do Whisper ({s.WhisperHotkey.DisplayText}) — pode estar em uso por outro app.";
                }
            }

            if (s.KokoroHotkey.VirtualKey != 0)
            {
                _kokoroRegistered = RegisterHotKey(_hwnd, HotkeyIdKokoro, s.KokoroHotkey.Win32Modifiers, s.KokoroHotkey.VirtualKey);
                if (!_kokoroRegistered)
                {
                    var err = $"Não foi possível registrar atalho do Kokoro ({s.KokoroHotkey.DisplayText}) — pode estar em uso por outro app.";
                    LastHotkeyError = string.IsNullOrEmpty(LastHotkeyError) ? err : $"{LastHotkeyError} | {err}";
                }
            }

            OnStatusChanged?.Invoke();
        });
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotKey)
        {
            var id = wParam.ToInt32();
            if (id == HotkeyIdWhisper)
            {
                handled = true;
                _ = HandleWhisperHotkeyAsync();
            }
            else if (id == HotkeyIdKokoro)
            {
                handled = true;
                _ = HandleKokoroHotkeyAsync();
            }
        }

        return IntPtr.Zero;
    }

    public async Task HandleWhisperHotkeyAsync()
    {
        if (Interlocked.Exchange(ref _processingWhisper, 1) == 1)
        {
            return;
        }

        try
        {
            var isBlackHoleFocused = GetForegroundWindow() == _hwnd;

            if (!_whisper.IsRecording)
            {
                _whisper.StartRecording(isBlackHoleFocused ? "Chat" : "Global");
                return;
            }

            var (ok, text, _) = await _whisper.StopRecordingAndTranscribeAsync();
            if (!ok || string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            // Verifica novamente quem está em foco no momento da entrega
            var focusedNow = GetForegroundWindow();
            if (focusedNow == _hwnd && OnChatDictationReceived is not null)
            {
                OnChatDictationReceived.Invoke(text);
            }
            else
            {
                await PasteIntoForegroundWindowSafelyAsync(text);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _processingWhisper, 0);
        }
    }

    public async Task HandleKokoroHotkeyAsync()
    {
        if (_kokoro.IsSpeaking || _kokoro.IsSynthesizing)
        {
            // Regra: Parar apenas interrompe a locução preservando o texto na mini-barra
            _kokoro.StopSpeaking();
            return;
        }

        if (Interlocked.Exchange(ref _processingKokoro, 1) == 1)
        {
            return;
        }

        try
        {
            var selectedText = await CaptureSelectedTextSafelyAsync();
            if (string.IsNullOrWhiteSpace(selectedText))
            {
                _config.PublishOverlayStatus(new VoiceOverlayStatus(
                    VoiceOverlayState.Error,
                    "Nenhum texto selecionado",
                    "Selecione um trecho em qualquer janela antes de acionar o Kokoro.",
                    CanStop: false,
                    CanReplay: _kokoro.HasReplayableAudio));
                return;
            }

            var isBlackHoleFocused = GetForegroundWindow() == _hwnd;
            await _kokoro.SpeakAsync(selectedText, isBlackHoleFocused ? "App" : "Global");
        }
        finally
        {
            Interlocked.Exchange(ref _processingKokoro, 0);
        }
    }

    private async Task PasteIntoForegroundWindowSafelyAsync(string text)
    {
        var preserve = _config.Settings.PreserveClipboard;
        string? previousText = null;
        var hadPreviousText = false;

        if (preserve)
        {
            await RunOnStaAsync(() =>
            {
                if (Clipboard.ContainsText())
                {
                    previousText = Clipboard.GetText();
                    hadPreviousText = true;
                }
            });
        }

        await RunOnStaAsync(() => Clipboard.SetText(text));

        // Libera modificadores possivelmente ainda pressionados pelo atalho antes de enviar Ctrl+V
        ReleaseModifiers();
        await Task.Delay(60);
        SendKeyCombo(VkControl, VkV);
        await Task.Delay(180);

        if (preserve && hadPreviousText && previousText is not null)
        {
            await RunOnStaAsync(() => Clipboard.SetText(previousText));
        }
    }

    private async Task<string> CaptureSelectedTextSafelyAsync()
    {
        var preserve = _config.Settings.PreserveClipboard;
        string? previousText = null;
        var hadPreviousText = false;
        var sentinel = $"__BH_SENTINEL_{Guid.NewGuid():N}__";

        await RunOnStaAsync(() =>
        {
            if (preserve && Clipboard.ContainsText())
            {
                previousText = Clipboard.GetText();
                hadPreviousText = true;
            }
            Clipboard.SetText(sentinel);
        });

        // Aguarda um instante e libera Alt/Shift/Win do atalho antes de disparar Ctrl+C silencioso
        ReleaseModifiers();
        await Task.Delay(75);
        SendKeyCombo(VkControl, VkC);
        await Task.Delay(200);

        var captured = string.Empty;
        await RunOnStaAsync(() =>
        {
            if (Clipboard.ContainsText())
            {
                var current = Clipboard.GetText();
                if (!string.Equals(current, sentinel, StringComparison.Ordinal))
                {
                    captured = current;
                }
            }

            // Restaura imediatamente o conteúdo anterior do Ctrl+C do usuário
            if (preserve && hadPreviousText && previousText is not null)
            {
                Clipboard.SetText(previousText);
            }
            else if (Clipboard.ContainsText() && Clipboard.GetText() == sentinel)
            {
                Clipboard.Clear();
            }
        });

        return captured.Trim();
    }

    private static Task RunOnStaAsync(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return Task.CompletedTask;

        return dispatcher.InvokeAsync(() =>
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (COMException)
                {
                    Thread.Sleep(25);
                }
            }
        }).Task;
    }

    private static void ReleaseModifiers()
    {
        var inputs = new[]
        {
            CreateKeyInput(VkMenu, keyUp: true),
            CreateKeyInput(VkShift, keyUp: true),
            CreateKeyInput(VkControl, keyUp: true),
            CreateKeyInput(VkLWin, keyUp: true),
            CreateKeyInput(VkRWin, keyUp: true)
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void SendKeyCombo(ushort modifierVk, ushort keyVk)
    {
        var inputs = new[]
        {
            CreateKeyInput(modifierVk, keyUp: false),
            CreateKeyInput(keyVk, keyUp: false),
            CreateKeyInput(keyVk, keyUp: true),
            CreateKeyInput(modifierVk, keyUp: true)
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static INPUT CreateKeyInput(ushort vk, bool keyUp) => new()
    {
        type = InputKeyboard,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = keyUp ? KeyEventFKeyUp : 0u,
                time = 0,
                dwExtraInfo = IntPtr.Zero
            }
        }
    };

    private void UnregisterAllLocked()
    {
        if (_hwnd == IntPtr.Zero) return;
        if (_whisperRegistered)
        {
            UnregisterHotKey(_hwnd, HotkeyIdWhisper);
            _whisperRegistered = false;
        }
        if (_kokoroRegistered)
        {
            UnregisterHotKey(_hwnd, HotkeyIdKokoro);
            _kokoroRegistered = false;
        }
    }

    public void Dispose()
    {
        _config.OnSettingsChanged -= RefreshRegistrations;
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }
        UnregisterAllLocked();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, [In] INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
