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
        StopMotion();ShowPair();QueueScale();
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
        var item=FindVisualChildren<ListBoxItem>(DocumentPagesList)
            .FirstOrDefault(x=>x.IsMouseOver && x.DataContext is PdfPageViewModel);
        var page=item?.DataContext as PdfPageViewModel;
        var relative=item==null?default:e.GetPosition(item);
        double x=relative.X/Math.Max(1,item?.ActualWidth??1), y=relative.Y/Math.Max(1,item?.ActualHeight??1);
        if(page!=null)tab.CurrentPage=page.PageNumber;
        await tab.ChangeZoomAsync(Math.Clamp(tab.Zoom+Math.Sign(e.Delta)*.1,.25,3));
        if(id!=_zoomId || tab!=_viewModel.SelectedTab || page==null)return;
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if(id!=_zoomId || tab!=_viewModel.SelectedTab)return;
        if(DocumentPagesList.ItemContainerGenerator.ContainerFromItem(page) is not FrameworkElement resized)return;
        var delta=resized.TranslatePoint(new Point(resized.ActualWidth*x,resized.ActualHeight*y),view)-pt;
        view.ScrollToVerticalOffset(view.VerticalOffset+delta.Y);view.ScrollToHorizontalOffset(view.HorizontalOffset+delta.X);
    }
    private static void Trim(PdfTabViewModel tab) => tab.TrimImages();
}
