using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.ComponentModel;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Microsoft.Win32;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace LumaPdf.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new(new PdfiumRenderingService());
    private readonly PdfDocumentEditingService _documentEditingService = new();
    private readonly WindowLayoutStore _windowLayoutStore = new();
    private bool _isLightTheme;
    private bool _isClosed;
    private Point? _notePosition;
    private string? _notePositionDocumentPath;
    private int _notePositionPage;
    private PdfTextSelectionPosition? _selectionAnchor;
    private PdfTextSelection? _textSelection;
    private bool _isSelectingText;
    private Point _tabDragStart;
    private bool _isDraggingTab;
    private PdfTabViewModel? _draggedTab;

    public MainViewModel ViewModel => _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        SetupReader();
        Frame(); StateChanged+=(_,_)=>FrameInsets();
        SetupModern();
        EnableFit();
        RestoreWindowLayout();
        Closed += (_, _) => { _isClosed = true; StopMotion(); TrackZoom(null); _viewModel.Dispose(); };
        DocumentPagesList.PreviewMouseDown += (_, _) => StopMotion();
        PreviewKeyDown += (_, _) => StopMotion();
        Closing += MainWindow_Closing;
        DataContext = _viewModel;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        WindowManager.Instance.RegisterWindow(this);
        Loaded += (_, _) => InitializeTabDragDrop(DocumentTabs);
    }

    public Task OpenFileAsync(string filePath) => OpenDocumentAsync(filePath);

    private void RestoreWindowLayout()
    {
        var layout = _windowLayoutStore.Load();
        if (layout is null)
            return;

        var workArea = SystemParameters.WorkArea;
        var constrainedLayout = layout.ConstrainToDesktop(workArea.Left, workArea.Top, workArea.Width, workArea.Height);
        Width = Math.Max(MinWidth, constrainedLayout.Width);
        Height = Math.Max(MinHeight, constrainedLayout.Height);
        Left = constrainedLayout.Left;
        Top = constrainedLayout.Top;
        WindowState = constrainedLayout.IsMaximized ? WindowState.Maximized : WindowState.Normal;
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

    private async Task OpenDocumentAsync(string filePath, string? copySourcePath = null, bool selectTab = true)
    {
        if (_isClosed) return;
        try
        {
            await _viewModel.OpenAsync(filePath, selectTab, copySourcePath);
            if (_isClosed) return;
            if(_viewModel.SelectedTab is {} opened && string.Equals(opened.Document.FilePath,Path.GetFullPath(filePath),StringComparison.OrdinalIgnoreCase))
            {
                Hub.Visibility=Visibility.Collapsed;
                if(LayoutPrefs.History){ LayoutPrefs.Visit(opened.Document.FilePath);SaveOptions(); }
            }
        }
        catch (Exception ex) when (_isClosed)
        {
            System.Diagnostics.Trace.TraceError("PDF open failed after window closed ({0})", ex.GetType().Name);
        }
        catch (OperationCanceledException)
        {
        }
        catch (FileOperationBusyException)
        {
            MessageBox.Show(this, "Файл сейчас сохраняется. Повторите открытие после завершения операции.", "Файл занят", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось открыть документ. Возможно, файл повреждён или имеет неподдерживаемую защиту.\n\n{ex.Message}", "Ошибка открытия PDF", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OpenPreviousCopySource_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab?.PreviousCopySourcePath is { } path)
            await OpenDocumentAsync(path);
    }

    private async Task<bool> SaveToAvailablePathAsync(string path, Func<Task> save)
    {
        if (File.Exists(path))
        {
            MessageBox.Show(this, "Файл уже существует. Выберите новое имя: перезапись запрещена.", "Файл существует", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        if (!WindowManager.Instance.TryBeginSave(path))
        {
            MessageBox.Show(this, "Файл открыт или занят другой операцией. Выберите другое имя или закройте документ.", "Файл занят", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        try { await save(); }
        catch (Exception ex) when (_isClosed)
        {
            System.Diagnostics.Trace.TraceError("PDF save failed after window closed ({0})", ex.GetType().Name);
            return false;
        }
        finally { WindowManager.Instance.EndSave(path); }
        return !_isClosed;
    }

    private async void ThumbnailList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThumbnailList.SelectedValue is int page && _viewModel.SelectedTab is { } tab && page != tab.CurrentPage)
        {
            await tab.NavigateAsync(page);
            ScrollToPage(tab, page);
        }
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
        {
            await tab.NavigateAsync(result.PageNumber);
            ScrollToPage(tab, result.PageNumber);
        }
    }

    private async void AddText_Click(object sender, RoutedEventArgs e)
    {
        var tab = _viewModel.SelectedTab;
        var originalText = PageTextBox.Text;
        var text = originalText.Trim();
        if (tab is null || text.Length == 0)
            return;
        if (_notePosition is null || !string.Equals(_notePositionDocumentPath, tab.Document.FilePath, StringComparison.OrdinalIgnoreCase) || _notePositionPage != tab.CurrentPage)
        {
            MessageBox.Show(this, "Сначала щёлкните правой кнопкой по странице, чтобы выбрать место текста.", "Не выбрано место", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var page = tab.CurrentPage;
        var position = _notePosition.Value;
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить PDF с текстом",
            Filter = "PDF-документы (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(tab.Document.FilePath) + "_with_text.pdf",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            var sourcePath = tab.Document.FilePath;
            if (!await SaveToAvailablePathAsync(dialog.FileName, () => _documentEditingService.AddTextCopyAsync(tab.Document.FilePath, page, text, position.X, position.Y, dialog.FileName, TextFontSizeSlider.Value, (PdfTextColor)TextColorComboBox.SelectedIndex))) return;
            if (PageTextBox.Text == originalText) PageTextBox.Clear();
            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF text save failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, $"Не удалось сохранить PDF с текстом. Исходный файл не изменён.\n\n{ex.Message}", "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void AddRectangle_Click(object sender, RoutedEventArgs e) => await AddShapeAsync(false);

    private async void AddEllipse_Click(object sender, RoutedEventArgs e) => await AddShapeAsync(true);

    private async Task AddShapeAsync(bool ellipse)
    {
        var shape = ellipse ? "эллипсом" : "рамкой";
        var tab = _viewModel.SelectedTab;
        if (tab is null) return;
        if (_notePosition is not { } position || !string.Equals(_notePositionDocumentPath, tab.Document.FilePath, StringComparison.OrdinalIgnoreCase) || _notePositionPage != tab.CurrentPage)
        {
            MessageBox.Show(this, "Сначала щёлкните правой кнопкой по странице, чтобы выбрать верхний левый угол фигуры.", "Не выбрано место", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var page = tab.CurrentPage;
        var width = ShapeWidthSlider.Value;
        var height = ShapeHeightSlider.Value;
        var color = (PdfTextColor)ShapeColorComboBox.SelectedIndex;
        var dialog = new SaveFileDialog { Title = $"Сохранить PDF с {shape}", Filter = "PDF-документы (*.pdf)|*.pdf", DefaultExt = ".pdf", AddExtension = true, FileName = Path.GetFileNameWithoutExtension(tab.Document.FilePath) + (ellipse ? "_with_ellipse.pdf" : "_with_rectangle.pdf"), OverwritePrompt = false };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var sourcePath = tab.Document.FilePath;
            if (!await SaveToAvailablePathAsync(dialog.FileName, () => ellipse ? _documentEditingService.AddEllipseCopyAsync(tab.Document.FilePath, page, position.X, position.Y, dialog.FileName, width, height, color) : _documentEditingService.AddRectangleCopyAsync(tab.Document.FilePath, page, position.X, position.Y, dialog.FileName, width, height, color))) return;
            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF shape save failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, $"Не удалось сохранить PDF с {shape}. Исходный файл не изменён.\n\n{ex.Message}", "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void AddNote_Click(object sender, RoutedEventArgs e)
    {
        var tab = _viewModel.SelectedTab;
        var originalNote = NoteTextBox.Text;
        var note = originalNote.Trim();
        if (tab is null || note.Length == 0)
            return;
        if (_notePosition is null || !string.Equals(_notePositionDocumentPath, tab.Document.FilePath, StringComparison.OrdinalIgnoreCase) || _notePositionPage != tab.CurrentPage)
        {
            MessageBox.Show(this, "Сначала щёлкните правой кнопкой по странице, чтобы выбрать место заметки.", "Не выбрано место", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Сохранить PDF с заметкой",
            Filter = "PDF-документы (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(tab.Document.FilePath) + "_with_note.pdf",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var sourcePath = tab.Document.FilePath;
            if (!await SaveToAvailablePathAsync(dialog.FileName, () => _documentEditingService.AddNoteCopyAsync(tab.Document.FilePath, tab.CurrentPage, note, _notePosition.Value.X, _notePosition.Value.Y, dialog.FileName))) return;
            if (NoteTextBox.Text == originalNote) NoteTextBox.Clear();
            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF annotation save failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, "Не удалось сохранить PDF с заметкой. Исходный файл не изменён.", "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedTab))
        {
            StopMotion();
            SelectionUpdated();
            TrackZoom(_viewModel.SelectedTab);
            RefreshMarks(); OutlineList.ItemsSource=null; OutlineStatus.Text="";
            ShowPair();
            if(!Pair.IsChecked && _readingTab!=null) RestorePosition(_readingTab);
            ClearTextSelection();
        }
    }

    private async void DocumentPage_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PdfPageViewModel page } && _viewModel.SelectedTab is { } tab)
        {
            await page.EnsureLoadedAsync(tab.Zoom);
            UpdateSelectionHighlights();
        }
    }

    private void TextSelectionCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Canvas canvas || !TryGetSelectionPosition(canvas, e.GetPosition(canvas), out var position))
            return;

        _selectionAnchor = position;
        _textSelection = new PdfTextSelection(position, position);
        _isSelectingText = true;
        _viewModel.SelectedTab!.CurrentPage = position.PageNumber;
        Mouse.Capture(DocumentPagesList);
        UpdateSelectionHighlights();
        e.Handled = true;
    }

    private void TextSelectionCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isSelectingText && sender is Canvas canvas)
            UpdateTextSelection(canvas, e.GetPosition(canvas));
    }

    private void TextSelectionCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => CompleteTextSelection();

    private void DocumentPagesList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isSelectingText || e.LeftButton != MouseButtonState.Pressed)
            return;

        var canvas = FindCanvasAt(e.GetPosition(DocumentPagesList));
        if (canvas is not null)
            UpdateTextSelection(canvas, e.GetPosition(canvas));
    }

    private void DocumentPagesList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => CompleteTextSelection();

    private void PageCanvas_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Canvas { DataContext: PdfPageViewModel page } canvas || _viewModel.SelectedTab is not { } tab ||
            canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0)
            return;

        var point = e.GetPosition(canvas);
        _notePosition = new Point(
            Math.Clamp(point.X / canvas.ActualWidth, 0, 1),
            Math.Clamp(point.Y / canvas.ActualHeight, 0, 1));
        _notePositionDocumentPath = tab.Document.FilePath;
        _notePositionPage = page.PageNumber;
        tab.CurrentPage = page.PageNumber;
        NotePlacementText.Text = $"Место заметки выбрано · стр. {page.PageNumber}";
        TextPlacementText.Text = $"Место текста выбрано · стр. {page.PageNumber}";
    }

    private void UpdateTextSelection(Canvas canvas, Point point)
    {
        if (_selectionAnchor is null || !TryGetSelectionPosition(canvas, point, out var position))
            return;

        _textSelection = new PdfTextSelection(_selectionAnchor, position);
        _viewModel.SelectedTab!.CurrentPage = position.PageNumber;
        UpdateSelectionHighlights();
    }

    private void CompleteTextSelection()
    {
        if (!_isSelectingText)
            return;

        _isSelectingText = false;
        Mouse.Capture(null);
    }

    private bool TryGetSelectionPosition(Canvas canvas, Point point, out PdfTextSelectionPosition position)
    {
        position = default!;
        if (canvas.DataContext is not PdfPageViewModel page || page.TextLines.Count == 0 ||
            canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0)
            return false;

        var normalizedY = Math.Clamp(point.Y / canvas.ActualHeight, 0, 1);
        var lineIndex = Enumerable.Range(0, page.TextLines.Count)
            .OrderBy(index => Math.Abs((page.TextLines[index].Top + page.TextLines[index].Height / 2) - normalizedY))
            .First();
        var line = page.TextLines[lineIndex];
        var normalizedX = Math.Clamp(point.X / canvas.ActualWidth, line.Left, line.Left + line.Width);
        var characterIndex = line.Width <= 0 || line.Text.Length == 0
            ? 0
            : Math.Clamp((int)Math.Round((normalizedX - line.Left) / line.Width * line.Text.Length), 0, line.Text.Length);

        position = new PdfTextSelectionPosition(page.PageNumber, lineIndex, characterIndex);
        return true;
    }

    private Canvas? FindCanvasAt(Point point)
    {
        var hit = VisualTreeHelper.HitTest(DocumentPagesList, point)?.VisualHit;
        while (hit is not null)
        {
            if (hit is Canvas { Name: "PageTextSelectionCanvas" } canvas)
                return canvas;
            hit = VisualTreeHelper.GetParent(hit);
        }

        return null;
    }

    private void UpdateSelectionHighlights()
    {
        foreach (var canvas in FindVisualChildren<Canvas>(DocumentPagesList).Where(canvas => canvas.Name == "PageTextSelectionCanvas"))
        {
            canvas.Children.Clear();
            if (_textSelection is null || canvas.DataContext is not PdfPageViewModel page ||
                canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0)
                continue;

            for (var lineIndex = 0; lineIndex < page.TextLines.Count; lineIndex++)
            {
                var line = page.TextLines[lineIndex];
                var selection = PdfTextSelection.GetLineRange(_textSelection, page.PageNumber, lineIndex, line.Text.Length);
                if (selection is not { } range || line.Text.Length == 0)
                    continue;

                var lineLeft = Math.Clamp(line.Left, 0, 1) * canvas.ActualWidth;
                var lineTop = Math.Clamp(line.Top, 0, 1) * canvas.ActualHeight;
                var lineWidth = Math.Clamp(line.Width, 0, 1 - Math.Clamp(line.Left, 0, 1)) * canvas.ActualWidth;
                var lineHeight = Math.Clamp(line.Height, 0, 1 - Math.Clamp(line.Top, 0, 1)) * canvas.ActualHeight;
                var selectionLeft = lineLeft + lineWidth * range.Start / line.Text.Length;
                var selectionWidth = lineWidth * range.Length / line.Text.Length;
                if (selectionWidth <= 0 || lineHeight <= 0)
                    continue;

                var rectangle = new Rectangle
                {
                    Width = selectionWidth,
                    Height = lineHeight,
                    Fill = new SolidColorBrush(Color.FromArgb(112, 109, 94, 245)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(rectangle, selectionLeft);
                Canvas.SetTop(rectangle, lineTop);
                canvas.Children.Add(rectangle);
            }
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T typedChild)
                yield return typedChild;
            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }

    private void ClearTextSelection()
    {
        _selectionAnchor = null;
        _textSelection = null;
        _isSelectingText = false;
        UpdateSelectionHighlights();
    }

    private async Task SelectAllTextAsync()
    {
        if (_viewModel.SelectedTab is not { } tab)
            return;

        foreach (var page in tab.Pages)
            await page.EnsureTextLoadedAsync();

        var firstPage = tab.Pages.FirstOrDefault(page => page.TextLines.Any(line => line.Text.Length > 0));
        var lastPage = tab.Pages.LastOrDefault(page => page.TextLines.Any(line => line.Text.Length > 0));
        if (firstPage is null || lastPage is null)
            return;

        var firstLine = firstPage.TextLines.ToList().FindIndex(line => line.Text.Length > 0);
        var lastLine = lastPage.TextLines.ToList().FindLastIndex(line => line.Text.Length > 0);
        _selectionAnchor = new PdfTextSelectionPosition(firstPage.PageNumber, firstLine, 0);
        _textSelection = new PdfTextSelection(
            _selectionAnchor,
            new PdfTextSelectionPosition(lastPage.PageNumber, lastLine, lastPage.TextLines[lastLine].Text.Length));
        UpdateSelectionHighlights();
    }

    private async void CopySelectedText_Click(object sender, RoutedEventArgs e) => await CopySelectedTextAsync();

    private async Task CopySelectedTextAsync()
    {
        if (_textSelection is null || _viewModel.SelectedTab is not { } tab)
            return;

        var range = _textSelection.Normalized;
        for (var pageNumber = range.Start.PageNumber; pageNumber <= range.End.PageNumber; pageNumber++)
            await tab.Pages[pageNumber - 1].EnsureTextLoadedAsync();

        var text = PdfTextSelection.CopyText(tab.Pages.Select(page => (IReadOnlyList<PdfTextLine>)page.TextLines.ToArray()).ToArray(), _textSelection);
        if (string.IsNullOrEmpty(text))
            return;

        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("Failed to copy text: {0}", ex.GetType().Name);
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
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var sourcePath = tab.Document.FilePath;
            if (!await SaveToAvailablePathAsync(dialog.FileName, () => _documentEditingService.RotatePageCopyAsync(tab.Document.FilePath, tab.CurrentPage, degrees, dialog.FileName))) return;
            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF page rotation failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, "Не удалось повернуть страницу. Исходный файл не изменён.", "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ExtractPages_Click(object sender, RoutedEventArgs e) =>
        await RunPageOrganizationAsync("Сохранить извлечённые страницы", "_pages.pdf", (tab, range, path) => _documentEditingService.ExtractPagesCopyAsync(tab.Document.FilePath, range, path));

    private async void RemovePages_Click(object sender, RoutedEventArgs e) =>
        await RunPageOrganizationAsync("Сохранить копию без выбранных страниц", "_without_pages.pdf", (tab, range, path) => _documentEditingService.RemovePagesCopyAsync(tab.Document.FilePath, range, path));

    private async void DuplicatePages_Click(object sender, RoutedEventArgs e) =>
        await RunPageOrganizationAsync("Сохранить копию с дубликатами страниц", "_duplicated_pages.pdf", (tab, range, path) => _documentEditingService.DuplicatePagesCopyAsync(tab.Document.FilePath, range, path));

    private async void InsertBlankPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab is not { } tab)
            return;

        var page = tab.CurrentPage;
        var dialog = CreatePdfSaveDialog("Сохранить копию с пустой страницей", Path.GetFileNameWithoutExtension(tab.Document.FilePath) + "_blank_page.pdf");
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var sourcePath = tab.Document.FilePath;
            if (!await SaveToAvailablePathAsync(dialog.FileName, () => _documentEditingService.InsertBlankPageCopyAsync(tab.Document.FilePath, page, dialog.FileName))) return;
            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF blank page insertion failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, $"Не удалось добавить страницу. Исходный файл не изменён.\n\n{ex.Message}", "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ReorderPages_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab is not { } tab || tab.Thumbnails.Count < 2)
            return;

        var orderWindow = new PageOrderWindow(tab.Thumbnails) { Owner = this };
        if (orderWindow.ShowDialog() != true)
            return;

        var pageOrder = orderWindow.PageOrder;
        if (pageOrder.SequenceEqual(Enumerable.Range(1, tab.Document.PageCount)))
        {
            MessageBox.Show(this, "Порядок страниц не изменён.", "Страницы", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!ConfirmRecreatedPdf())
            return;

        var sourcePath = tab.Document.FilePath;
        var dialog = CreatePdfSaveDialog(
            "Сохранить PDF с новым порядком страниц",
            Path.GetFileNameWithoutExtension(sourcePath) + "_reordered.pdf");
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            if (!await SaveToAvailablePathAsync(
                    dialog.FileName,
                    () => _documentEditingService.ReorderPagesCopyAsync(sourcePath, pageOrder, dialog.FileName)))
                return;

            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF page reorder failed ({0})", ex.GetType().Name);
            if (!_isClosed)
                MessageBox.Show(this, "Не удалось изменить порядок страниц. Исходный файл не изменён.", "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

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
        if (dialog.ShowDialog(this) != true || !ConfirmRecreatedPdf())
            return;

        try
        {
            var sourcePath = tab.Document.FilePath;
            if (!await SaveToAvailablePathAsync(dialog.FileName, () => operation(tab, range, dialog.FileName))) return;
            await OpenDocumentAsync(dialog.FileName, sourcePath, ReferenceEquals(_viewModel.SelectedTab, tab));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF page organization failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, $"Не удалось выполнить операцию. Исходный файл не изменён.\n\n{ex.Message}", "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Error);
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
        if (saveDialog.ShowDialog(this) != true || !ConfirmRecreatedPdf())
            return;

        try
        {
            var selectedAtStart = _viewModel.SelectedTab;
            if (!await SaveToAvailablePathAsync(saveDialog.FileName, () => _documentEditingService.MergeCopiesAsync(openDialog.FileNames, saveDialog.FileName))) return;
            await OpenDocumentAsync(saveDialog.FileName, selectTab: ReferenceEquals(_viewModel.SelectedTab, selectedAtStart));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF merge failed ({0})", ex.GetType().Name);
            if (!_isClosed) MessageBox.Show(this, $"Не удалось объединить PDF. Исходные файлы не изменены.\n\n{ex.Message}", "Ошибка объединения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool ConfirmRecreatedPdf() => MessageBox.Show(this,
        "Операция создаёт новый PDF из страниц. Структура каталога исходного документа может быть утрачена: например, оглавление, формы, вложения и метаданные могут не сохраниться или работать некорректно. Цифровые подписи могут быть нарушены. Исходные файлы не изменяются. Продолжить?",
        "Предупреждение о структуре PDF", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static SaveFileDialog CreatePdfSaveDialog(string title, string fileName) => new()
    {
        Title = title,
        Filter = "PDF-документы (*.pdf)|*.pdf",
        DefaultExt = ".pdf",
        AddExtension = true,
        FileName = fileName,
        OverwritePrompt = false
    };

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            foreach(var path in files.Where(p=>Path.GetExtension(p).Equals(".pdf",StringComparison.OrdinalIgnoreCase)))
                await OpenDocumentAsync(path);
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
            if (_viewModel.SelectedTab is { } tab)
                ScrollToPage(tab, tab.CurrentPage);
            e.Handled = true;
        }
    }

    private void FitWidth_Click(object sender,RoutedEventArgs e)=>ChooseScale(PdfTabViewModel.ScaleMode.Width);
    private void FitPage_Click(object sender,RoutedEventArgs e)=>ChooseScale(PdfTabViewModel.ScaleMode.Page);

    private void MenuOpen(object sender,RoutedEventArgs e){var b=(Button)sender;b.ContextMenu.PlacementTarget=b;b.ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;b.ContextMenu.IsOpen=true;}
    private void ExitWindow(object sender,RoutedEventArgs e)=>Close();
    private void HandMode(object sender,RoutedEventArgs e){DocumentPagesList.Cursor=Hand.IsChecked?Cursors.Hand:null;DocumentPagesList.ForceCursor=Hand.IsChecked;}
    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ChangeTheme(!_isLightTheme);
    }

    private void ApplyTheme(bool isLight)
    {
        SetBrush("AccentBrush",Palette[LayoutPrefs.Accent]);
        SetBrush("WindowBrush", isLight ? "#F4F5F9" : "#171922");
        SetBrush("PanelBrush", isLight ? "#FFFFFF" : "#222530");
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
        if(e.Key==Key.OemComma && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;if(!e.IsRepeat)Settings(0);return;}
        if(e.Key==Key.T && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;OpenHub(0);return;}
        if(e.Key==Key.F8 && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;if(!e.IsRepeat)ToolsToggle(this,e);return;}
        if(Hub.IsVisible && e.Key==Key.Escape){BackToPdf(this,e);e.Handled=true;return;}
        if(Hub.IsVisible && e.Key==Key.W && Keyboard.Modifiers==ModifierKeys.Control){BackToPdf(this,e);e.Handled=true;return;}
        if(Hub.IsVisible && e.Key is not (Key.O or Key.Tab or Key.T))return;
        if(e.Key==Key.P && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;if(!e.IsRepeat)Print(this,e);return;}
        if(e.Key==Key.F4 && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;if(!e.IsRepeat)PanelToggle(this,e);return;}
        if(e.Key==Key.T && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){e.Handled=true;if(!e.IsRepeat)Reopen(this,e);return;}
        if(e.Key==Key.F11 || (_full && e.Key==Key.Escape)){if(!e.IsRepeat)Full(this,e);e.Handled=true;return;}
        if(e.Key==Key.D && Keyboard.Modifiers==ModifierKeys.Control){if(!e.IsRepeat)Mark(this,e);e.Handled=true;return;}
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C && !e.Handled && e.OriginalSource is not TextBox)
        {
            await CopySelectedTextAsync();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A && !e.Handled && e.OriginalSource is not TextBox)
        {
            await SelectAllTextAsync();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Tab)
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
            if (_viewModel.SelectedTab is { } tab)
                ScrollToPage(tab, tab.CurrentPage);
            e.Handled = true;
        }
        else if (e.Key == Key.PageUp)
        {
            await _viewModel.PreviousPageCommand.ExecuteAsync(null);
            if (_viewModel.SelectedTab is { } tab)
                ScrollToPage(tab, tab.CurrentPage);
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

    private void ScrollToPage(PdfTabViewModel tab, int pageNumber)
    {
        StopMotion();
        if (tab != _viewModel.SelectedTab || pageNumber < 1 || pageNumber > tab.Pages.Count)
            return;

        if(Pair.IsChecked){ShowPair();return;}
        DocumentPagesList.ScrollIntoView(tab.Pages[pageNumber - 1]);
    }

    // Методы для drag-and-drop вкладок
    public void InitializeTabDragDrop(TabControl tabControl)
    {
        if (tabControl is null)
            return;

        tabControl.PreviewMouseLeftButtonDown += TabControl_PreviewMouseLeftButtonDown;
        tabControl.PreviewMouseMove += TabControl_PreviewMouseMove;
        tabControl.PreviewMouseLeftButtonUp += TabControl_PreviewMouseLeftButtonUp;
        tabControl.Drop += TabControl_Drop;
        tabControl.DragOver += TabControl_DragOver;
        tabControl.AllowDrop = true;
    }

    private void TabControl_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.Source is DependencyObject source)
        {
            var tabItem = FindVisualParent<TabItem>(source);
            if (tabItem?.DataContext is PdfTabViewModel tab)
            {
                _draggedTab = tab;
                _isDraggingTab = false;
                _tabDragStart = e.GetPosition((IInputElement)sender);
            }
        }
    }

    private void TabControl_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && _draggedTab is not null && !_isDraggingTab)
        {
            var mousePos = e.GetPosition((IInputElement)sender);
            var distance = Math.Abs(mousePos.X - _tabDragStart.X) + Math.Abs(mousePos.Y - _tabDragStart.Y);

            if (distance > SystemParameters.MinimumHorizontalDragDistance + SystemParameters.MinimumVerticalDragDistance)
            {
                _isDraggingTab = true;
                var payload = new TabDragPayload(_draggedTab, this);
                var effect = DragDrop.DoDragDrop((DependencyObject)sender, payload, DragDropEffects.Move);
                if (payload.Rejected)
                    MessageBox.Show(this, "Не удалось перенести вкладку. Возможно, этот файл уже открыт или открывается в целевом окне. Вкладка осталась в исходном окне.", "Перенос вкладки", MessageBoxButton.OK, MessageBoxImage.Information);
                else if (effect == DragDropEffects.None)
                    _ = WindowManager.Instance.MoveTabToNewWindow(_draggedTab, this);
                _isDraggingTab = false;
                _draggedTab = null;
            }
        }
    }

    private void TabControl_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _draggedTab = null;
        _isDraggingTab = false;
    }

    private void TabControl_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(TabDragPayload)) is TabDragPayload payload)
        {
            var targetWindow = Window.GetWindow(sender as DependencyObject);
            if (targetWindow is MainWindow mainWindow)
            {
                if (!ReferenceEquals(payload.SourceWindow, mainWindow))
                {
                    var moved = WindowManager.Instance.MoveTabToWindow(payload.Tab, payload.SourceWindow, mainWindow);
                    payload.Rejected = !moved;
                    e.Effects = moved ? DragDropEffects.Move : DragDropEffects.None;
                }
                else if(e.OriginalSource is Visual hit && (hit as TabItem ?? FindVisualParent<TabItem>(hit))?.DataContext is PdfTabViewModel dest)
                {
                    var docs=_viewModel.Documents;
                    if(docs.Contains(payload.Tab)&&docs.Contains(dest)&&payload.Tab!=dest)docs.Move(docs.IndexOf(payload.Tab),docs.IndexOf(dest));
                    _viewModel.SelectedTab=payload.Tab;
                    e.Effects = DragDropEffects.Move;
                }
                else
                    e.Effects = DragDropEffects.Move;
            }
            e.Handled = true;
        }
    }

    private void TabControl_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(TabDragPayload)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(child);
        while (parent is not null)
        {
            if (parent is T typedParent)
                return typedParent;
            parent = VisualTreeHelper.GetParent(parent);
        }
        return null;
    }

    private async void MoveTabToNewWindow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: PdfTabViewModel tab })
        {
            await WindowManager.Instance.MoveTabToNewWindow(tab, this);
        }
    }

    private sealed record TabDragPayload(PdfTabViewModel Tab, MainWindow SourceWindow)
    {
        public bool Rejected { get; set; }
    }
}
