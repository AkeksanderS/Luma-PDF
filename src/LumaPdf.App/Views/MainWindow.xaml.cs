using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.Specialized;
using System.ComponentModel;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Microsoft.Win32;

namespace LumaPdf.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new(new PdfiumRenderingService());
    private readonly PdfDocumentEditingService _documentEditingService = new();
    private readonly WindowLayoutStore _windowLayoutStore = new();
    private bool _isLightTheme;
    private Point? _notePosition;
    private string? _notePositionDocumentPath;
    private int _notePositionPage;
    private PdfTabViewModel? _textLayerTab;

    public MainWindow()
    {
        InitializeComponent();
        RestoreWindowLayout();
        Closing += MainWindow_Closing;
        DataContext = _viewModel;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        BindTextLayer(_viewModel.SelectedTab);
    }

    public Task OpenFileAsync(string filePath) => OpenDocumentAsync(filePath);

    private void RestoreWindowLayout()
    {
        var layout = _windowLayoutStore.Load();
        if (layout is null)
            return;

        Width = Math.Max(MinWidth, layout.Width);
        Height = Math.Max(MinHeight, layout.Height);
        Left = layout.Left;
        Top = layout.Top;
        WindowState = layout.IsMaximized ? WindowState.Maximized : WindowState.Normal;
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        var bounds = RestoreBounds;
        _windowLayoutStore.Save(new WindowLayout(bounds.Width, bounds.Height, bounds.Left, bounds.Top, WindowState == WindowState.Maximized));
    }

    private async void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Открыть PDF",
            Filter = "PDF-документы (*.pdf)|*.pdf|Все файлы (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == true)
        {
            foreach (var fileName in dialog.FileNames)
                await OpenDocumentAsync(fileName);
        }
    }

    private async Task OpenDocumentAsync(string filePath)
    {
        try
        {
            await _viewModel.OpenAsync(filePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось открыть документ. Возможно, файл повреждён или имеет неподдерживаемую защиту.\n\n{ex.Message}", "Ошибка открытия PDF", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ThumbnailList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThumbnailList.SelectedValue is int page && _viewModel.SelectedTab is { } tab && page != tab.CurrentPage)
            await tab.NavigateAsync(page);
    }

    private async void ThumbnailItem_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PageThumbnailViewModel thumbnail })
            await thumbnail.EnsurePreviewAsync();
    }

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _viewModel.SearchCommand.ExecuteAsync(null);
            e.Handled = true;
        }
    }

    private async void SearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: PdfSearchResult result } && _viewModel.SelectedTab is { } tab)
            await tab.NavigateAsync(result.PageNumber);
    }

    private async void AddNote_Click(object sender, RoutedEventArgs e)
    {
        var tab = _viewModel.SelectedTab;
        var note = NoteTextBox.Text.Trim();
        if (tab is null || note.Length == 0)
            return;
        if (_notePosition is null || !string.Equals(_notePositionDocumentPath, tab.Document.FilePath, StringComparison.OrdinalIgnoreCase) || _notePositionPage != tab.CurrentPage)
        {
            MessageBox.Show(this, "Сначала щёлкните по странице, чтобы выбрать место заметки.", "Не выбрано место", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Сохранить PDF с заметкой",
            Filter = "PDF-документы (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(tab.Document.FilePath) + "_with_note.pdf",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            await _documentEditingService.AddNoteCopyAsync(tab.Document.FilePath, tab.CurrentPage, note, _notePosition.Value.X, _notePosition.Value.Y, dialog.FileName);
            NoteTextBox.Clear();
            _notePosition = null;
            NotePlacementText.Text = "Щёлкните по странице, чтобы выбрать место заметки";
            await OpenDocumentAsync(dialog.FileName);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF annotation save failed ({0}): {1}", ex.GetType().Name, ex.Message);
            MessageBox.Show(this, "Не удалось сохранить PDF с заметкой. Исходный файл не изменён.", "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PdfPageImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var tab = _viewModel.SelectedTab;
        if (tab is null || PdfPageImage.ActualWidth <= 0 || PdfPageImage.ActualHeight <= 0)
            return;

        var point = e.GetPosition(PdfPageImage);
        _notePosition = new Point(Math.Clamp(point.X / PdfPageImage.ActualWidth, 0, 1), Math.Clamp(point.Y / PdfPageImage.ActualHeight, 0, 1));
        _notePositionDocumentPath = tab.Document.FilePath;
        _notePositionPage = tab.CurrentPage;
        NotePlacementText.Text = $"Место заметки выбрано · стр. {tab.CurrentPage}";
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedTab))
            BindTextLayer(_viewModel.SelectedTab);
    }

    private void BindTextLayer(PdfTabViewModel? tab)
    {
        if (_textLayerTab is not null)
            _textLayerTab.TextLines.CollectionChanged -= TextLines_CollectionChanged;

        _textLayerTab = tab;
        if (_textLayerTab is not null)
            _textLayerTab.TextLines.CollectionChanged += TextLines_CollectionChanged;

        RebuildTextSelectionLayer();
    }

    private void TextLines_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildTextSelectionLayer();

    private void PdfPageImage_SizeChanged(object sender, SizeChangedEventArgs e) => RebuildTextSelectionLayer();

    private void RebuildTextSelectionLayer()
    {
        TextSelectionCanvas.Children.Clear();
        var width = PdfPageImage.ActualWidth;
        var height = PdfPageImage.ActualHeight;
        TextSelectionCanvas.Width = width;
        TextSelectionCanvas.Height = height;
        if (width <= 0 || height <= 0 || _textLayerTab is null)
            return;

        foreach (var line in _textLayerTab.TextLines)
        {
            var left = Math.Clamp(line.Left, 0, 1) * width;
            var top = Math.Clamp(line.Top, 0, 1) * height;
            var lineWidth = Math.Clamp(line.Width, 0, 1 - Math.Clamp(line.Left, 0, 1)) * width;
            var lineHeight = Math.Clamp(line.Height, 0, 1 - Math.Clamp(line.Top, 0, 1)) * height;
            if (lineWidth <= 0 || lineHeight <= 0)
                continue;

            var textBox = new TextBox
            {
                Text = line.Text,
                IsReadOnly = true,
                IsTabStop = false,
                AcceptsReturn = false,
                TextWrapping = TextWrapping.NoWrap,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Brushes.Transparent,
                SelectionBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#806D5EF5")),
                SelectionTextBrush = Brushes.White,
                FontSize = Math.Max(1, lineHeight * 0.78),
                Width = lineWidth,
                Height = Math.Max(lineHeight, 1),
                ToolTip = "Выделите текст мышью; Ctrl+C — копировать"
            };
            var copyMenuItem = new MenuItem { Header = "Копировать" };
            copyMenuItem.Click += CopySelectedText_Click;
            textBox.ContextMenu = new ContextMenu();
            textBox.ContextMenu.Items.Add(copyMenuItem);
            Canvas.SetLeft(textBox, left);
            Canvas.SetTop(textBox, top);
            TextSelectionCanvas.Children.Add(textBox);
        }
    }

    private void CopySelectedText_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: TextBox textBox } })
            return;

        var text = textBox.SelectedText;
        if (string.IsNullOrEmpty(text))
        {
            text = textBox.Text;
            textBox.SelectAll();
        }

        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException ex)
        {
            System.Diagnostics.Trace.TraceWarning("Could not copy PDF text to the clipboard: {0}", ex.Message);
            MessageBox.Show(this, "Не удалось скопировать текст в буфер обмена. Повторите попытку.", "Копирование", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void RotatePage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab is not { } tab || sender is not FrameworkElement { Tag: string value } || !int.TryParse(value, out var degrees))
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Сохранить PDF с поворотом страницы",
            Filter = "PDF-документы (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(tab.Document.FilePath) + "_rotated.pdf",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            await _documentEditingService.RotatePageCopyAsync(tab.Document.FilePath, tab.CurrentPage, degrees, dialog.FileName);
            await OpenDocumentAsync(dialog.FileName);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF page rotation failed ({0}): {1}", ex.GetType().Name, ex.Message);
            MessageBox.Show(this, "Не удалось повернуть страницу. Исходный файл не изменён.", "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ExtractPages_Click(object sender, RoutedEventArgs e) =>
        await RunPageOrganizationAsync("Сохранить извлечённые страницы", "_pages.pdf", (tab, range, path) => _documentEditingService.ExtractPagesCopyAsync(tab.Document.FilePath, range, path));

    private async void RemovePages_Click(object sender, RoutedEventArgs e) =>
        await RunPageOrganizationAsync("Сохранить копию без выбранных страниц", "_without_pages.pdf", (tab, range, path) => _documentEditingService.RemovePagesCopyAsync(tab.Document.FilePath, range, path));

    private async void RotateRange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string value } || !int.TryParse(value, out var degrees))
            return;

        await RunPageOrganizationAsync("Сохранить PDF с поворотом страниц", "_rotated_pages.pdf", (tab, range, path) => _documentEditingService.RotatePagesCopyAsync(tab.Document.FilePath, range, degrees, path));
    }

    private async Task RunPageOrganizationAsync(string title, string suffix, Func<PdfTabViewModel, string, string, Task> operation)
    {
        if (_viewModel.SelectedTab is not { } tab)
            return;

        var range = OrganizePageRangeBox.Text.Trim();
        var dialog = CreatePdfSaveDialog(title, Path.GetFileNameWithoutExtension(tab.Document.FilePath) + suffix);
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            await operation(tab, range, dialog.FileName);
            await OpenDocumentAsync(dialog.FileName);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF page organization failed ({0}): {1}", ex.GetType().Name, ex.Message);
            MessageBox.Show(this, $"Не удалось выполнить операцию. Исходный файл не изменён.\n\n{ex.Message}", "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void MergePdfs_Click(object sender, RoutedEventArgs e)
    {
        var openDialog = new OpenFileDialog
        {
            Title = "Выберите PDF для объединения в нужном порядке",
            Filter = "PDF-документы (*.pdf)|*.pdf",
            CheckFileExists = true,
            Multiselect = true
        };
        if (openDialog.ShowDialog(this) != true)
            return;

        var saveDialog = CreatePdfSaveDialog("Сохранить объединённый PDF", "merged.pdf");
        if (saveDialog.ShowDialog(this) != true)
            return;

        try
        {
            await _documentEditingService.MergeCopiesAsync(openDialog.FileNames, saveDialog.FileName);
            await OpenDocumentAsync(saveDialog.FileName);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF merge failed ({0}): {1}", ex.GetType().Name, ex.Message);
            MessageBox.Show(this, $"Не удалось объединить PDF. Исходные файлы не изменены.\n\n{ex.Message}", "Ошибка объединения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static SaveFileDialog CreatePdfSaveDialog(string title, string fileName) => new()
    {
        Title = title,
        Filter = "PDF-документы (*.pdf)|*.pdf",
        DefaultExt = ".pdf",
        AddExtension = true,
        FileName = fileName,
        OverwritePrompt = true
    };

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files && Path.GetExtension(files[0]).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            await OpenDocumentAsync(files[0]);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void PageNumberBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _viewModel.GoToPageCommand.ExecuteAsync(null);
            e.Handled = true;
        }
    }

    private async void FitWidth_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.FitToWidthAsync(Math.Max(100, DocumentScrollViewer.ViewportWidth - 52));

    private async void FitPage_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.FitPageAsync(Math.Max(100, DocumentScrollViewer.ViewportWidth - 52), Math.Max(100, DocumentScrollViewer.ViewportHeight - 52));

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _isLightTheme = !_isLightTheme;
        ApplyTheme(_isLightTheme);
    }

    private void ApplyTheme(bool isLight)
    {
        SetBrush("WindowBrush", isLight ? "#F4F5F8" : "#17181F");
        SetBrush("PanelBrush", isLight ? "#FFFFFF" : "#20212A");
        SetBrush("SurfaceBrush", isLight ? "#E9EAF0" : "#292B36");
        SetBrush("HoverBrush", isLight ? "#DCDDE5" : "#363846");
        SetBrush("DocumentCanvasBrush", isLight ? "#E5E7ED" : "#14151B");
        SetBrush("TextBrush", isLight ? "#242530" : "#F2F2F6");
        SetBrush("MutedBrush", isLight ? "#666875" : "#A5A6B2");
        ThemeButton.Content = isLight ? "☾ Тёмная тема" : "☼ Светлая тема";
    }

    private static void SetBrush(string key, string value) =>
        Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Tab)
        {
            _viewModel.SelectRelativeTab(1);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Tab)
        {
            _viewModel.SelectRelativeTab(-1);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.W)
        {
            _viewModel.CloseTabCommand.Execute(_viewModel.SelectedTab);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            OpenButton_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            NavigationPanelTabs.SelectedIndex = 1;
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.PageDown)
        {
            await _viewModel.NextPageCommand.ExecuteAsync(null);
            e.Handled = true;
        }
        else if (e.Key == Key.PageUp)
        {
            await _viewModel.PreviousPageCommand.ExecuteAsync(null);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Add)
        {
            await _viewModel.ZoomInCommand.ExecuteAsync(null);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Subtract)
        {
            await _viewModel.ZoomOutCommand.ExecuteAsync(null);
            e.Handled = true;
        }
    }
}
