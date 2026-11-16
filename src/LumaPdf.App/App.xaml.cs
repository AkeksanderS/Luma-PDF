using System.Linq;
using System.Windows;
using LumaPdf.Views;

namespace LumaPdf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var filePath = e.Args.FirstOrDefault(argument => !argument.StartsWith("-", StringComparison.Ordinal));

        // Если уже есть открытое окно, открываем файл в нём
        var existingWindow = Windows.OfType<MainWindow>().FirstOrDefault();
        if (existingWindow is not null)
        {
            existingWindow.Activate();
            if (!string.IsNullOrWhiteSpace(filePath))
                await existingWindow.OpenFileAsync(filePath);
            return;
        }

        // Создаём первое окно
        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();

        if (!string.IsNullOrWhiteSpace(filePath))
            await mainWindow.OpenFileAsync(filePath);
    }
}
