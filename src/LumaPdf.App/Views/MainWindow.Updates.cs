using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using LumaPdf.Services;

namespace LumaPdf.Views;
public partial class MainWindow
{
    private async void CheckUpdates(object sender, RoutedEventArgs e)
    {
        const string title = "Обновления Luma PDF";
        var menu = (MenuItem)sender;
        if (!menu.IsEnabled) return;
        var header = menu.Header;
        menu.IsEnabled = false;
        menu.Header = "Проверка…";
        try
        {
            var installed = typeof(MainWindow).Assembly.GetName().Version!;
            var current = new Version(installed.Major, installed.Minor, installed.Build);
            var latest = await ReleaseCheck.LatestAsync();
            if (!IsVisible) return;
            if (latest is null || latest <= current)
            {
                MessageBox.Show(this, latest is null ? "Нет доступного стабильного выпуска формата vX.Y.Z."
                    : $"Установлена версия {current}. Более новой стабильной версии нет.", title);
                return;
            }
            if (MessageBox.Show(this, $"Установлена {current}. Доступна {latest}.\nОткрыть выпуск на GitHub в браузере?",
                title, MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(ReleaseCheck.Releases + "/tag/v" + latest) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException
            or System.Text.Json.JsonException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (IsVisible) MessageBox.Show(this, "Не удалось проверить выпуск или открыть браузер. Повторите позже.\n" + ReleaseCheck.Releases, title);
        }
        finally { menu.Header = header; menu.IsEnabled = true; }
    }
}
