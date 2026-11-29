using System.Net.Http;
using System.Windows;
using BlackHole.App.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BlackHole.App;

public partial class MainWindow : Window
{
    private readonly ServiceProvider _serviceProvider;

    public MainWindow()
    {
        InitializeComponent();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddWpfBlazorWebView();
        serviceCollection.AddSingleton<HttpClient>();
        serviceCollection.AddSingleton<NativeDialogService>();
        serviceCollection.AddSingleton<KoboldEngineService>();
        serviceCollection.AddSingleton<SqliteMemoryService>();
#if DEBUG
        serviceCollection.AddBlazorWebViewDeveloperTools();
#endif
        _serviceProvider = serviceCollection.BuildServiceProvider();
        Resources.Add("services", _serviceProvider);

        Closed += (_, _) => _serviceProvider.Dispose();
    }
}
