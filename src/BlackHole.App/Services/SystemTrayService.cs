using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace BlackHole.App.Services;

/// <summary>
/// Ícone leve na Bandeja do Sistema (System Tray) via Win32 Shell_NotifyIcon,
/// evitando conflitos de namespace com Windows Forms e mantendo atalhos globais ativos com o app oculto.
/// </summary>
public sealed class SystemTrayService : IDisposable
{
    private const uint WmTrayCallback = 0x8001;
    private const uint NimAdd = 0x00000000;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int IdiApplication = 32512;

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _iconAdded;
    private ContextMenu? _contextMenu;

    public event Action? OnRestoreRequested;
    public event Action? OnToggleWhisperRequested;
    public event Action? OnStopKokoroRequested;
    public event Action? OnExitRequested;

    public void AttachToWindow(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        BuildContextMenu();
        AddTrayIcon();
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenu();

        var openItem = new MenuItem { Header = "Abrir BlackHole Studio" };
        openItem.Click += (_, _) => OnRestoreRequested?.Invoke();

        var whisperItem = new MenuItem { Header = "Ditar / Parar Whisper" };
        whisperItem.Click += (_, _) => OnToggleWhisperRequested?.Invoke();

        var stopKokoroItem = new MenuItem { Header = "Parar Voz (Kokoro)" };
        stopKokoroItem.Click += (_, _) => OnStopKokoroRequested?.Invoke();

        var exitItem = new MenuItem { Header = "Sair completamente" };
        exitItem.Click += (_, _) => OnExitRequested?.Invoke();

        menu.Items.Add(openItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(whisperItem);
        menu.Items.Add(stopKokoroItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        _contextMenu = menu;
    }

    private void AddTrayIcon()
    {
        if (_hwnd == IntPtr.Zero || _iconAdded) return;

        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmTrayCallback,
            hIcon = LoadIcon(IntPtr.Zero, (IntPtr)IdiApplication),
            szTip = "BlackHole — IA Local & Voz (Whisper + Kokoro)"
        };

        _iconAdded = Shell_NotifyIcon(NimAdd, ref data);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmTrayCallback)
        {
            var mouseMsg = lParam.ToInt32();
            if (mouseMsg == WmLButtonDblClk)
            {
                handled = true;
                OnRestoreRequested?.Invoke();
            }
            else if (mouseMsg == WmRButtonUp && _contextMenu is not null)
            {
                handled = true;
                SetForegroundWindow(_hwnd);
                _contextMenu.IsOpen = true;
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        if (_iconAdded && _hwnd != IntPtr.Zero)
        {
            var data = new NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwnd,
                uID = 1
            };
            Shell_NotifyIcon(NimDelete, ref data);
            _iconAdded = false;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }
}
