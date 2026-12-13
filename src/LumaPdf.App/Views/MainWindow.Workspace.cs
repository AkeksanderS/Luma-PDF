using System.IO;
using System.Windows;
using System.Windows.Controls;
using LumaPdf.Services;
namespace LumaPdf.Views;
public partial class MainWindow
{
    private double _panelWidth=240;
    private void PanelToggle(object sender,RoutedEventArgs e)
    {
        if(_full)return;
        if(Sidebar.ActualWidth>0){_panelWidth=Sidebar.ActualWidth;Sidebar.Width=new GridLength(0);}
        else Sidebar.Width=new GridLength(_panelWidth);
    }
    private void About(object sender,RoutedEventArgs e)=>MessageBox.Show(this,
        $"Luma PDF 1.4.1 · {AppFolders.Mode}\nWindows x64 · .NET 10\n\nНастройки: {AppFolders.Root}\n\nCtrl+P — печать\nF4 — боковая панель\nCtrl+Shift+T — вернуть вкладку\nF11 — чтение во весь экран", "О программе");
    private void FileInfoAction(object sender,RoutedEventArgs e)
    {
        if(_viewModel.SelectedTab is not {} t)return;
        var path=t.Document.FilePath;
        try
        {
            if(sender is MenuItem { Tag:"copy" }){Clipboard.SetText(path);return;}
            if(sender is MenuItem { Tag:"folder" })
            {
                if(!ReaderState.LocalPdf(path)) {MessageBox.Show(this,"Доступно для локального пути.");return;}
                var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
                start.ArgumentList.Add(Path.GetDirectoryName(path)!);System.Diagnostics.Process.Start(start);return;
            }
            MessageBox.Show(this,$"{path}\n\nСтраниц: {t.Pages.Count}\nРазмер: {new FileInfo(path).Length/1048576d:N2} МиБ\nТекущая страница: {t.CurrentPage}","Свойства PDF");
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Luma PDF");}
    }
    private async void Reopen(object sender,RoutedEventArgs e)
    {
        if(_viewModel.RecentlyClosed.TryPop(out var path))await OpenDocumentAsync(path);
    }
}
