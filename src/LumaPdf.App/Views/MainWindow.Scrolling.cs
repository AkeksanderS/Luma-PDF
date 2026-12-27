using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LumaPdf.Services;
using LumaPdf.ViewModels;

namespace LumaPdf.Views;

public partial class MainWindow
{
    private ScrollViewer? _moving;
    private double _target;
    private long _frame;
    private long _lastWheel = Environment.TickCount64;
    private bool _switching;
    private PdfTabViewModel? _readingTab;
    private (PdfPageViewModel Page, double RelativeTop)? _zoomAnchor;

    private void TrackZoom(PdfTabViewModel? tab)
    {
        if (_readingTab != null) { _readingTab.PropertyChanged -= ReaderZoomChanged; Trim(_readingTab); }
        _readingTab = tab;FileSizeInfo();
        if (tab != null) tab.PropertyChanged += ReaderZoomChanged;
        _sliderTarget=null;RefreshSheet();QueueScale();
    }

    private void ReaderZoomChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if(e.PropertyName is nameof(PdfTabViewModel.PageImage) or nameof(PdfTabViewModel.CurrentPage))QueueScale();
        if(e.PropertyName==nameof(PdfTabViewModel.Zoom))RefreshSheet();
        if (e.PropertyName != nameof(PdfTabViewModel.Zoom)) return;
        StopMotion();
        if (sender == _readingTab && Reader is { } view && _viewModel.SelectedTab is { } selected)
        {
            var page = selected.CurrentPageView;
            if (page is not null && DocumentPagesList.ItemContainerGenerator.ContainerFromIndex(page.PageNumber - 1) is FrameworkElement item)
                _zoomAnchor = (page, item.TranslatePoint(new Point(), view).Y);
        }
        if(Pair.IsChecked){ Dispatcher.InvokeAsync(ShowPair); return; }
        Dispatcher.InvokeAsync(() =>
        {
            if (sender != _readingTab || _readingTab == null) return;
            foreach (var item in FindVisualChildren<ListBoxItem>(DocumentPagesList))
                if (item.DataContext is PdfPageViewModel page) _ = page.EnsureLoadedAsync(_readingTab.Zoom);
            RestoreZoomAnchor();
        }, DispatcherPriority.Loaded);
    }

    private void RestoreZoomAnchor()
    {
        if (_zoomAnchor is not { } anchor || Reader is not { } view || _viewModel.SelectedTab is not { } tab)
            return;
        if (DocumentPagesList.ItemContainerGenerator.ContainerFromIndex(anchor.Page.PageNumber - 1) is FrameworkElement item)
        {
            var currentTop = item.TranslatePoint(new Point(), view).Y;
            view.ScrollToVerticalOffset(view.VerticalOffset + currentTop - anchor.RelativeTop);
        }
        _zoomAnchor = null;
    }

    private void StopMotion()
    {
        if (_moving is null) return;
        CompositionTarget.Rendering -= AnimateReader;
        _moving = null;
    }

    private void AnimateReader(object? sender, EventArgs args)
    {
        if (_moving is not { IsVisible: true } view) { StopMotion(); return; }
        var now = Stopwatch.GetTimestamp();
        _target = Math.Clamp(_target, 0, view.ScrollableHeight);
        var offset = WheelMotion.Advance(view.VerticalOffset, _target, Stopwatch.GetElapsedTime(_frame, now).TotalSeconds);
        _frame = now;
        if (Math.Abs(offset - view.VerticalOffset) < .55) offset = _target;
        view.ScrollToVerticalOffset(offset);
        if (offset == _target) StopMotion();
    }

    private void ReaderWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0 || _viewModel.SelectedTab is not { } tab ||
            FindVisualChildren<ScrollViewer>(DocumentPagesList).FirstOrDefault() is not { } view) return;
        e.Handled = true;
        long now = Environment.TickCount64, pause = now - _lastWheel;
        _lastWheel = now;
        if (_switching) return;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            StopMotion();
            ZoomAt(e,view,tab);
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Shift)
        {
            StopMotion();
            view.ScrollToHorizontalOffset(view.HorizontalOffset - e.Delta * .65);
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        int direction = -Math.Sign(e.Delta);
        double current = view.VerticalOffset;
        bool edge = direction > 0 ? current >= view.ScrollableHeight - .5 : current <= .5;
        if (edge)
        {
            StopMotion();
            int neighbor = WheelMotion.Neighbor(_viewModel.Documents.IndexOf(tab), _viewModel.Documents.Count,
                direction, pause, CrossFiles.IsChecked == true);
            if (neighbor >= 0) ChangeReaderFile(_viewModel.Documents[neighbor], direction);
            return;
        }
        double start = _moving == view && Math.Sign(_target - current) == direction ? _target : current;
        _target = Math.Clamp(start - e.Delta * .65 * Preferences.Speed, 0, view.ScrollableHeight);
        if (!SystemParameters.ClientAreaAnimation)
        {
            StopMotion();
            view.ScrollToVerticalOffset(_target);
            return;
        }
        if (_moving == view) return;
        StopMotion();
        _moving = view;
        _frame = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += AnimateReader;
    }

    private async void ChangeReaderFile(PdfTabViewModel tab, int direction)
    {
        _switching = true;
        try
        {
            _viewModel.SelectedTab = tab;
            int number = direction > 0 ? 1 : tab.Pages.Count;
            _offsets[tab.Document.FilePath]=0;
            await tab.NavigateAsync(number);
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            if (_viewModel.SelectedTab != tab) return;
            var view = FindVisualChildren<ScrollViewer>(DocumentPagesList).FirstOrDefault();
            if (direction > 0) view?.ScrollToTop(); else view?.ScrollToBottom();
        }
        finally { _lastWheel = Environment.TickCount64; _switching = false; }
    }

    private void ReaderScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (Pair.IsChecked || _switching || _isSelectingText || e.VerticalChange == 0 ||
            e.OriginalSource is not ScrollViewer view || _viewModel.SelectedTab is not { } tab) return;
        double best = 0;
        int number = tab.CurrentPage;
        foreach (var item in FindVisualChildren<ListBoxItem>(DocumentPagesList))
        {
            if (item.DataContext is not PdfPageViewModel page || !item.IsVisible) continue;
            double top = item.TranslatePoint(new Point(), view).Y;
            double visible = Math.Min(view.ViewportHeight, top + item.ActualHeight) - Math.Max(0, top);
            if (visible > best) { best = visible; number = page.PageNumber; }
        }
        if (number <= tab.Pages.Count && best>0)
        {
            bool changed=tab.CurrentPage!=number;
            tab.CurrentPage=number;
            if(DocumentPagesList.ItemContainerGenerator.ContainerFromIndex(number-1) is FrameworkElement item)
                _offsets[tab.Document.FilePath]=Math.Max(0,-item.TranslatePoint(new Point(),view).Y);
            if(changed)Trim(tab);
        }
    }

    private void PageReused(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is FrameworkElement { IsLoaded: true } element && e.NewValue is PdfPageViewModel)
            DocumentPage_Loaded(element, new RoutedEventArgs());
    }

    private void PreviousReaderPage(object sender, RoutedEventArgs e) => StepReader(-1);
    private void NextReaderPage(object sender, RoutedEventArgs e) => StepReader(1);
    private void StepReader(int step)
    {
        if (_viewModel.SelectedTab is not { } tab) return;
        int number = Math.Clamp(tab.CurrentPage + step, 1, tab.Pages.Count);
        tab.CurrentPage = number;
        ScrollToPage(tab, number);
    }
}
