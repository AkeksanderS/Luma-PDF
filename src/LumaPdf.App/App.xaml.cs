using System.Windows;
using LumaPdf.Views;

namespace LumaPdf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();

        var filePath = e.Args.FirstOrDefault(argument => !argument.StartsWith("-", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(filePath))
            await mainWindow.OpenFileAsync(filePath);
    }
}
