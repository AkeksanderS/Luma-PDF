using System.Windows;
using System.Windows.Threading;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using ScaleMode=LumaPdf.ViewModels.PdfTabViewModel.ScaleMode;
namespace LumaPdf.Views;
public partial class MainWindow
{
    private readonly DispatcherTimer _resizeDelay=new(){Interval=TimeSpan.FromMilliseconds(175)};
    private bool _syncScale;
    private double? _sliderTarget;
    private void EnableFit()
    {
        DocumentPagesList.SizeChanged+=(_,_)=>QueueScale();
        _resizeDelay.Tick+=ApplyScale;
        Closed+=(_,_)=>_resizeDelay.Stop();
    }
    private void QueueScale()
    {
        _resizeDelay.Stop();
        if(_readingTab is not null)_resizeDelay.Start();
    }
    private void RefreshSheet()
    {
        var t=_readingTab;
        _syncScale=true;
        if(_sliderTarget==null)ScaleDial.Value=t?.Zoom??1;
        _syncScale=false;
        PaperInfo.Text=t?.PageImage is {} img && PdfiumRenderingService.Sheets.TryGetValue(img,out var m)?m.Label:"";
        FitLabel.Text=t?.Scaling switch { ScaleMode.Width=>"По ширине", ScaleMode.Page=>"Целиком",_=>"" };
        StarAction.Content=t!=null && LayoutPrefs.Stars.Contains(t.Document.FilePath,StringComparer.OrdinalIgnoreCase)?"★  Из избранного":"☆  В избранное";
    }
    private void DialChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_syncScale||_readingTab is not {} t)return;
        t.Scaling=ScaleMode.Manual;_sliderTarget=e.NewValue;QueueScale();
    }
    private void ChooseScale(ScaleMode mode)
    {
        if(_readingTab is not {} t)return;
        _sliderTarget=null;t.Scaling=mode;QueueScale();RefreshSheet();
    }
    private async void ApplyScale(object? sender,EventArgs e)
    {
        _resizeDelay.Stop();
        if(_readingTab is not {} tab)return;
        var target=_sliderTarget;_sliderTarget=null;
        if(target.HasValue)await tab.ChangeZoomAsync(target.Value);
        else if(!Pair.IsChecked && tab.Scaling!=ScaleMode.Manual && DocumentPagesList.ActualWidth>100 && DocumentPagesList.ActualHeight>100
            && tab.PageImage is {} image && PdfiumRenderingService.Sheets.TryGetValue(image,out var sheet))
        {
            double width=DocumentPagesList.ActualWidth-52-SystemParameters.VerticalScrollBarWidth;
            double height=DocumentPagesList.ActualHeight-72;
            double zoom=sheet.Fit(width,height,tab.Scaling==ScaleMode.Page);
            if(Math.Round(110*tab.Zoom)!=Math.Round(110*zoom))await tab.ChangeZoomAsync(zoom,true);
        }
        RefreshSheet();
    }
}
