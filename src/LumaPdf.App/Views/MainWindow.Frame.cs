using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Shell;
using System.IO;
namespace LumaPdf.Views;
public partial class MainWindow
{
    private void Frame()
    {
        WindowChrome.SetWindowChrome(this,_full?null:new WindowChrome{CaptionHeight=40,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
        FrameInsets();
    }
    private void FrameInsets()
    {
        bool max=WindowState==WindowState.Maximized;
        Shell.Margin=max&&!_full?new Thickness(SystemParameters.WindowResizeBorderThickness.Left+4):new Thickness(0);
        MaximizeButton.Content=max?"\uE923":"\uE922";
        MaximizeButton.ToolTip=max?"Восстановить":"Развернуть";
    }
    private void MinimizeApp(object sender,RoutedEventArgs e)=>SystemCommands.MinimizeWindow(this);
    private void MaximizeApp(object sender,RoutedEventArgs e)
    {
        if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);
    }
    private void ResizeSide(object sender,DragDeltaEventArgs e)
    {
        if(sender==LeftGrip)Sidebar.Width=new GridLength(Math.Clamp(Sidebar.ActualWidth+e.HorizontalChange,196,Math.Clamp(ActualWidth-ToolsPanel.ActualWidth-300,196,420)));
        else ToolsPanel.Width=Math.Clamp(ToolsPanel.ActualWidth-e.HorizontalChange,205,Math.Clamp(ActualWidth-Sidebar.ActualWidth-300,205,360));
    }
    private void FileSizeInfo()
    {
        FileSizeLabel.Text="";
        if(_readingTab is not {} t)return;
        try{var n=new FileInfo(t.Document.FilePath).Length;FileSizeLabel.Text=n<1048576?$"{n/1024d:N1} КиБ":$"{n/1048576d:N2} МиБ";}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void OrganizeHome(object sender,RoutedEventArgs e)
    {
        BackToPdf(sender,e); ShowTask(sender,e);
    }
}
