using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LumaPdf.ViewModels;
namespace LumaPdf.Views;
public partial class MainWindow
{
    private int _pairStart, _zoomId;
    private void ShowPair()
    {
        bool active=Pair.IsChecked && _viewModel.SelectedTab!=null;
        Spread.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        DocumentPagesList.SetCurrentValue(VisibilityProperty,active || _viewModel.SelectedTab==null?Visibility.Collapsed:Visibility.Visible);
        First.DataContext=Second.DataContext=null;
        if(!active || _viewModel.SelectedTab is not {} t)return;
        _pairStart=(t.CurrentPage-1)/2*2;
        First.DataContext=t.Pages[_pairStart]; Second.DataContext=t.Pages.ElementAtOrDefault(_pairStart+1);
        foreach(var image in new[]{First,Second}) if(image.DataContext is PdfPageViewModel p) _=p.EnsureLoadedAsync(t.Zoom);
        Trim(t);
    }
    private void TogglePair(object sender,RoutedEventArgs e)
    {
        StopMotion();ShowPair();
        if(!Pair.IsChecked && _viewModel.SelectedTab is {} t) RestorePosition(t);
    }
    private void PairWheel(object sender,MouseWheelEventArgs e)
    {
        e.Handled=true;
        if(_viewModel.SelectedTab is not {} t)return;
        int i=_pairStart+(e.Delta<0?2:-2);
        if(i<0 || i>=t.Pages.Count)return;
        t.CurrentPage=i+1;ShowPair();
    }
    private async void ZoomAt(MouseWheelEventArgs e,ScrollViewer view,PdfTabViewModel tab)
    {
        int id=++_zoomId;
        var pt=e.GetPosition(view);
        var image=FindVisualChildren<Image>(DocumentPagesList).FirstOrDefault(x=>x.IsMouseOver || (x.Parent as UIElement)?.IsMouseOver==true);
        var page=image?.DataContext as PdfPageViewModel;
        var relative=image==null?default:e.GetPosition(image);
        double x=relative.X/Math.Max(1,image?.ActualWidth??1), y=relative.Y/Math.Max(1,image?.ActualHeight??1);
        if(page!=null)tab.CurrentPage=page.PageNumber;
        await tab.ChangeZoomAsync(Math.Clamp(tab.Zoom+Math.Sign(e.Delta)*.1,.25,3));
        if(id!=_zoomId || tab!=_viewModel.SelectedTab || page==null)return;
        DocumentPagesList.ScrollIntoView(page);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        if(id!=_zoomId || tab!=_viewModel.SelectedTab)return;
        var rendered=FindVisualChildren<Image>(DocumentPagesList).FirstOrDefault(i=>i.DataContext==page);
        if(rendered==null)return;
        var delta=rendered.TranslatePoint(new Point(rendered.ActualWidth*x,rendered.ActualHeight*y),view)-pt;
        view.ScrollToVerticalOffset(view.VerticalOffset+delta.Y);view.ScrollToHorizontalOffset(view.HorizontalOffset+delta.X);
    }
    private static void Trim(PdfTabViewModel tab)
    {
        foreach(var p in tab.Pages)
            if(Math.Abs(p.PageNumber-tab.CurrentPage)>5 && (p.IsLoaded||p.IsBusy)) p.Invalidate();
    }
}
