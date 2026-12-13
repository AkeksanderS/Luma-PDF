using System.Linq;
using System.Threading;
using System.Windows;
using LumaPdf.Services;
using LumaPdf.Views;

namespace LumaPdf;

public partial class App : Application
{
    private static readonly string SingleInstanceMutexName = "LumaPdf.SingleInstance.v3."+AppFolders.Instance;
    private Mutex? _singleInstanceMutex;
    private CancellationTokenSource? _openRequestCancellation;
    private bool _isPrimaryInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var filePath = e.Args.FirstOrDefault(argument => !argument.StartsWith("-", StringComparison.Ordinal));
        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance);
        _isPrimaryInstance = isFirstInstance;
        if (!isFirstInstance)
        {
            var requestSent = await SingleInstanceService.SendOpenRequestAsync(filePath, CancellationToken.None);
            if (!requestSent)
            {
                MessageBox.Show(
                    "Luma PDF уже запускается. Повторите открытие файла через несколько секунд.",
                    "Luma PDF",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            Shutdown();
            return;
        }

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
        _openRequestCancellation = new CancellationTokenSource();
        _ = SingleInstanceService.ListenAsync(async requestedPath =>
        {
            mainWindow.Activate();
            if (!string.IsNullOrWhiteSpace(requestedPath))
                await mainWindow.OpenFileAsync(requestedPath);
        }, _openRequestCancellation.Token);

        if (!string.IsNullOrWhiteSpace(filePath))
            await mainWindow.OpenFileAsync(filePath);
        else await mainWindow.ResumeAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _openRequestCancellation?.Cancel();
        _openRequestCancellation?.Dispose();
        if (_isPrimaryInstance && _singleInstanceMutex is not null)
        {
            _singleInstanceMutex.ReleaseMutex();
        }
        _singleInstanceMutex?.Dispose();

        base.OnExit(e);
    }
}
