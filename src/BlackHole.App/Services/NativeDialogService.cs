using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace BlackHole.App.Services;

public sealed class NativeDialogService
{
    public Task<string?> PickOpenFileAsync(string title, string filter, string? initialDirectory = null)
    {
        return InvokeOnStaAsync(() =>
        {
            var dialog = new OpenFileDialog
            {
                Title = title,
                Filter = filter,
                CheckFileExists = true
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            {
                dialog.InitialDirectory = initialDirectory;
            }

            return dialog.ShowDialog(Application.Current?.MainWindow) == true
                ? dialog.FileName
                : null;
        });
    }

    public Task<string?> PickSaveFileAsync(string title, string filter, string defaultFileName, string? initialDirectory = null)
    {
        return InvokeOnStaAsync(() =>
        {
            var dialog = new SaveFileDialog
            {
                Title = title,
                Filter = filter,
                FileName = defaultFileName,
                OverwritePrompt = true
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            {
                dialog.InitialDirectory = initialDirectory;
            }

            return dialog.ShowDialog(Application.Current?.MainWindow) == true
                ? dialog.FileName
                : null;
        });
    }

    public Task<string?> PickFolderAsync(string title, string? initialDirectory = null)
    {
        return InvokeOnStaAsync(() =>
        {
            var dialog = new OpenFolderDialog
            {
                Title = title
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            {
                dialog.InitialDirectory = initialDirectory;
            }

            return dialog.ShowDialog(Application.Current?.MainWindow) == true
                ? dialog.FolderName
                : null;
        });
    }

    private static Task<string?> InvokeOnStaAsync(Func<string?> action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return Task.FromResult(action());
        }

        return dispatcher.InvokeAsync(action).Task;
    }
}
