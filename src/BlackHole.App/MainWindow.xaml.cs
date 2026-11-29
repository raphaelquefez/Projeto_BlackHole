using System.ComponentModel;
using System.Net.Http;
using System.Windows;
using BlackHole.App.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BlackHole.App;

public partial class MainWindow : Window
{
    private readonly ServiceProvider _serviceProvider;
    private FloatingVoicePillWindow? _floatingPill;
    private bool _isExplicitExit;

    public MainWindow()
    {
        InitializeComponent();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddWpfBlazorWebView();
        serviceCollection.AddSingleton<HttpClient>();
        serviceCollection.AddSingleton<NativeDialogService>();
        serviceCollection.AddSingleton<KoboldEngineService>();

        // Fase de Voz Desacoplada (4+ serviços independentes do KoboldCpp)
        serviceCollection.AddSingleton<VoiceHistoryLogger>();
        serviceCollection.AddSingleton<VramGuardService>();
        serviceCollection.AddSingleton<VoiceConfigService>();
        serviceCollection.AddSingleton<WhisperService>();
        serviceCollection.AddSingleton<KokoroService>();
        serviceCollection.AddSingleton<GlobalHotkeyService>();
        serviceCollection.AddSingleton<SystemTrayService>();

#if DEBUG
        serviceCollection.AddBlazorWebViewDeveloperTools();
#endif
        _serviceProvider = serviceCollection.BuildServiceProvider();
        Resources.Add("services", _serviceProvider);

        SourceInitialized += OnMainWindowSourceInitialized;
        Closing += OnMainWindowClosing;
        Closed += OnMainWindowClosed;
    }

    private void OnMainWindowSourceInitialized(object? sender, EventArgs e)
    {
        var voiceConfig = _serviceProvider.GetRequiredService<VoiceConfigService>();
        var whisper = _serviceProvider.GetRequiredService<WhisperService>();
        var kokoro = _serviceProvider.GetRequiredService<KokoroService>();
        var hotkeys = _serviceProvider.GetRequiredService<GlobalHotkeyService>();
        var tray = _serviceProvider.GetRequiredService<SystemTrayService>();

        hotkeys.AttachToWindow(this);
        tray.AttachToWindow(this);

        tray.OnRestoreRequested += RestoreFromTray;
        tray.OnToggleWhisperRequested += () => _ = hotkeys.HandleWhisperHotkeyAsync();
        tray.OnStopKokoroRequested += kokoro.StopSpeaking;
        tray.OnExitRequested += ExitApplication;

        _floatingPill = new FloatingVoicePillWindow(voiceConfig, whisper, kokoro, hotkeys);
    }

    private void RestoreFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
            Activate();
        });
    }

    private void ExitApplication()
    {
        Dispatcher.Invoke(() =>
        {
            _isExplicitExit = true;
            Close();
        });
    }

    private void OnMainWindowClosing(object? sender, CancelEventArgs e)
    {
        var voiceConfig = _serviceProvider.GetRequiredService<VoiceConfigService>();
        if (!_isExplicitExit && voiceConfig.Settings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        _floatingPill?.CleanupAndClose();
        _floatingPill = null;
        _serviceProvider.Dispose();
    }
}
