using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LumaPdf.ViewModels;

namespace LumaPdf.Views;

public partial class PageOrderWindow : Window
{
    private readonly IReadOnlyList<PageThumbnailViewModel> _originalPages;
    private Point _dragStart;
    private PageThumbnailViewModel? _draggedPage;

    public PageOrderWindow(IReadOnlyList<PageThumbnailViewModel> pages)
    {
        InitializeComponent();
        _originalPages = pages;
        Pages = new ObservableCollection<PageThumbnailViewModel>(pages);
        DataContext = this;
        if (Pages.Count > 0)
            PagesList.SelectedIndex = 0;
    }

    public ObservableCollection<PageThumbnailViewModel> Pages { get; }
    public IReadOnlyList<int> PageOrder => Pages.Select(page => page.PageNumber).ToArray();

    private async void PageItem_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PageThumbnailViewModel page })
            await page.EnsurePreviewAsync();
    }

    private void PagesList_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(PagesList);
        _draggedPage = e.OriginalSource is DependencyObject source
            ? FindParent<ListBoxItem>(source)?.DataContext as PageThumbnailViewModel
            : null;
    }

    private void PagesList_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedPage is not { } page)
            return;

        var current = e.GetPosition(PagesList);
        if (Math.Abs(current.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _draggedPage = null;
        DragDrop.DoDragDrop(PagesList, page, DragDropEffects.Move);
    }

    private void PagesList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(PageThumbnailViewModel)) is not PageThumbnailViewModel page ||
            e.OriginalSource is not DependencyObject source)
            return;

        var targetContainer = FindParent<ListBoxItem>(source);
        if (targetContainer?.DataContext is not PageThumbnailViewModel target || ReferenceEquals(page, target))
            return;

        var oldIndex = Pages.IndexOf(page);
        var newIndex = Pages.IndexOf(target);
        if (oldIndex < 0 || newIndex < 0)
            return;

        Pages.Move(oldIndex, newIndex);
        PagesList.SelectedItem = page;
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void PagesList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(PageThumbnailViewModel)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

    private void MoveSelected(int offset)
    {
        if (PagesList.SelectedItem is not PageThumbnailViewModel page)
            return;

        var oldIndex = Pages.IndexOf(page);
        var newIndex = oldIndex + offset;
        if (newIndex < 0 || newIndex >= Pages.Count)
            return;

        Pages.Move(oldIndex, newIndex);
        PagesList.SelectedItem = page;
        PagesList.ScrollIntoView(page);
    }

    private void ResetOrder_Click(object sender, RoutedEventArgs e)
    {
        Pages.Clear();
        foreach (var page in _originalPages)
            Pages.Add(page);
        if (Pages.Count > 0)
            PagesList.SelectedIndex = 0;
    }

    private void SaveOrder_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(child); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is T match)
                return match;
        return null;
    }
}
