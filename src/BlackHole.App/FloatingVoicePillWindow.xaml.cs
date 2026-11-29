using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BlackHole.App.Models;
using BlackHole.App.Services;

namespace BlackHole.App;

/// <summary>
/// Mini-pílula flutuante (Topmost sem roubar foco via WS_EX_NOACTIVATE) para exibir estados
/// de Whisper/Kokoro fora do app e fornecer a mini-barra de Parar/Ouvir.
/// Preparada para evoluir futuramente para o modo MascotSpriteSheet.
/// </summary>
public partial class FloatingVoicePillWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private readonly VoiceConfigService _config;
    private readonly WhisperService _whisper;
    private readonly KokoroService _kokoro;
    private readonly GlobalHotkeyService _hotkeys;
    private readonly DispatcherTimer _autoHideTimer;
    private bool _hasCustomPosition;

    public FloatingVoicePillWindow(
        VoiceConfigService config,
        WhisperService whisper,
        KokoroService kokoro,
        GlobalHotkeyService hotkeys)
    {
        InitializeComponent();

        _config = config;
        _whisper = whisper;
        _kokoro = kokoro;
        _hotkeys = hotkeys;

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            if (_config.OverlayStatus.State is VoiceOverlayState.Idle or VoiceOverlayState.Error)
            {
                Hide();
            }
        };

        SourceInitialized += OnSourceInitialized;
        _config.OnOverlayStatusChanged += HandleOverlayStatusChanged;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate);
        PositionBottomCenter();
    }

    private void HandleOverlayStatusChanged(VoiceOverlayStatus status)
    {
        Dispatcher.InvokeAsync(() => ApplyStatus(status));
    }

    private void ApplyStatus(VoiceOverlayStatus status)
    {
        _autoHideTimer.Stop();

        if (!_config.Settings.ShowFloatingPill ||
            status.State is VoiceOverlayState.Idle or VoiceOverlayState.StoppedWithAudio)
        {
            Hide();
            return;
        }

        TitleText.Text = status.Title;
        DetailText.Text = status.Detail;
        DetailText.Visibility = string.IsNullOrWhiteSpace(status.Detail) ? Visibility.Collapsed : Visibility.Visible;

        StopButton.Visibility = status.CanStop ? Visibility.Visible : Visibility.Collapsed;
        ReplayButton.Visibility = status.CanReplay ? Visibility.Visible : Visibility.Collapsed;

        StatusDot.Fill = status.State switch
        {
            VoiceOverlayState.Listening => new SolidColorBrush(Color.FromRgb(244, 63, 94)),
            VoiceOverlayState.Transcribing => new SolidColorBrush(Color.FromRgb(139, 92, 246)),
            VoiceOverlayState.Synthesizing => new SolidColorBrush(Color.FromRgb(56, 189, 248)),
            VoiceOverlayState.Speaking => new SolidColorBrush(Color.FromRgb(16, 185, 129)),
            VoiceOverlayState.Error => new SolidColorBrush(Color.FromRgb(239, 68, 68)),
            _ => new SolidColorBrush(Color.FromRgb(167, 139, 250))
        };

        if (!IsVisible)
        {
            Show();
            if (!_hasCustomPosition)
            {
                UpdateLayout();
                PositionBottomCenter();
            }
        }
        else if (!_hasCustomPosition)
        {
            UpdateLayout();
            PositionBottomCenter();
        }

        if (status.State == VoiceOverlayState.Error)
        {
            _autoHideTimer.Start();
        }
    }

    private void PositionBottomCenter()
    {
        var workArea = SystemParameters.WorkArea;
        var w = ActualWidth > 0 ? ActualWidth : 300;
        var h = ActualHeight > 0 ? ActualHeight : 64;
        Left = workArea.Left + (workArea.Width - w) / 2.0;
        Top = workArea.Bottom - h - 22;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            _hasCustomPosition = true;
            try
            {
                DragMove();
            }
            catch
            {
            }
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        if (_whisper.IsRecording)
        {
            // Para a gravação entregando o ditado (sem cancelar!) para a janela em foco
            _ = _hotkeys.HandleWhisperHotkeyAsync();
        }
        else if (_kokoro.IsSpeaking || _kokoro.IsSynthesizing)
        {
            // Para apenas a voz preservando texto/áudio na mini-barra
            _kokoro.StopSpeaking();
        }
    }

    private void ReplayButton_Click(object sender, RoutedEventArgs e)
    {
        _ = _kokoro.ReplayLastAsync();
    }

    private void DismissButton_Click(object sender, RoutedEventArgs e)
    {
        _autoHideTimer.Stop();
        Hide();
    }

    public void CleanupAndClose()
    {
        _autoHideTimer.Stop();
        _config.OnOverlayStatusChanged -= HandleOverlayStatusChanged;
        Close();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
