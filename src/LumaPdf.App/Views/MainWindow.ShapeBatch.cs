using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using LumaPdf.Services;
using Microsoft.Win32;

namespace LumaPdf.Views;

public partial class MainWindow
{
    private async void ShapeBatch_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab is not { } tab) return;
        if (_notePosition is not { } point || _notePositionPage != tab.CurrentPage ||
            !string.Equals(_notePositionDocumentPath, tab.Document.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Сначала выберите точку правой кнопкой на текущей странице.", "Пакет фигур", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var source = Path.GetFullPath(tab.Document.FilePath);
        var page = tab.CurrentPage;
        PdfBatchSnapshot snapshot;
        var button = (Button)sender;
        button.IsEnabled = false;
        try { snapshot = await PdfBatchSnapshot.CreateAsync(source); }
        catch (Exception ex) { if (!_isClosed) MessageBox.Show(this, "Не удалось зафиксировать версию PDF.\n\n" + ex.Message, "Пакет фигур", MessageBoxButton.OK, MessageBoxImage.Error); return; }
        finally { button.IsEnabled = true; }
        if (_isClosed) return;
        if (MessageBox.Show(this, $"В памяти подготовлен новый снимок файла:\n{source}\nСтраница {page}, точка {point.X:P1}, {point.Y:P1}.\n\nЕго идентичность отображённой странице не гарантируется: файл мог измениться после отрисовки, и выбранная точка может оказаться неверной. Использовать этот снимок как источник пакета?", "Подтверждение источника", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var batch = new ShapeBatch();
        var window = new Window { Title = "Пакет текста и фигур", Owner = this, Width = 760, Height = 800, MinWidth = 420, MinHeight = 400, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background, Foreground = Foreground };
        var root = new StackPanel { Margin = new Thickness(14) };
        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = $"{Path.GetFileName(source)} · страница {page} · точка {point.X:P1}, {point.Y:P1}", TextWrapping = TextWrapping.Wrap });
        header.Children.Add(new TextBlock { Text = "Позиция задаётся отдельно для каждой команды в процентах от верхнего левого угла. Предпросмотр показывает активные команды на снимке; изменения только в памяти. Только неповёрнутая и необрезанная страница с обычным масштабом. Текст и фигуры должны целиком помещаться; фигуры — аннотации поверх текста. Подписи могут быть нарушены. До 1000 команд; снимок, подготовленный PDF и PNG ограничены по 128 МиБ, предпросмотр — 4 Мп. Абсолютного ограничения памяти нет: обработка PDF требует дополнительной памяти.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) });
        var positions = new WrapPanel();
        var xPosition = new Slider { Minimum = 0, Maximum = 100, Value = point.X * 100, Width = 140, ToolTip = "X в процентах" };
        var yPosition = new Slider { Minimum = 0, Maximum = 100, Value = point.Y * 100, Width = 140, ToolTip = "Y в процентах" };
        var xLabel = new TextBlock(); var yLabel = new TextBlock();
        void PositionLabels() { xLabel.Text = $"X: {xPosition.Value:0.0}% "; yLabel.Text = $" Y: {yPosition.Value:0.0}% "; }
        xPosition.ValueChanged += (_, _) => PositionLabels(); yPosition.ValueChanged += (_, _) => PositionLabels(); PositionLabels();
        positions.Children.Add(xLabel); positions.Children.Add(xPosition); positions.Children.Add(yLabel); positions.Children.Add(yPosition); header.Children.Add(positions);
        var size = new WrapPanel();
        var width = new Slider { Minimum = 10, Maximum = 500, Value = ShapeWidthSlider.Value, Width = 140, TickFrequency = 10, IsSnapToTickEnabled = true, ToolTip = "Ширина в пунктах" };
        var height = new Slider { Minimum = 10, Maximum = 500, Value = ShapeHeightSlider.Value, Width = 140, TickFrequency = 10, IsSnapToTickEnabled = true, ToolTip = "Высота в пунктах" };
        var widthLabel = new TextBlock(); var heightLabel = new TextBlock();
        void Labels() { widthLabel.Text = $"Ширина: {width.Value:0} пт "; heightLabel.Text = $" Высота: {height.Value:0} пт "; }
        width.ValueChanged += (_, _) => Labels(); height.ValueChanged += (_, _) => Labels(); Labels();
        size.Children.Add(widthLabel); size.Children.Add(width); size.Children.Add(heightLabel); size.Children.Add(height);
        header.Children.Add(size);
        var color = new ComboBox { ItemsSource = new[] { "Чёрный", "Красный", "Синий", "Зелёный" }, SelectedIndex = ShapeColorComboBox.SelectedIndex, Width = 150, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8), ToolTip = "Цвет текста или контура фигуры" };
        header.Children.Add(new TextBlock { Text = "Цвет следующей команды:" });
        header.Children.Add(color);
        var textSettings = new WrapPanel();
        var text = new TextBox { Width = 250, MaxLength = 200, ToolTip = "Одна строка, до 200 символов" };
        var fontSize = new Slider { Minimum = 6, Maximum = 72, Value = 12, Width = 140, TickFrequency = 1, IsSnapToTickEnabled = true, ToolTip = "Размер Arial в пунктах" };
        var fontLabel = new TextBlock();
        void FontLabel() => fontLabel.Text = $" Arial (6–72 пт): {fontSize.Value:0} пт ";
        fontSize.ValueChanged += (_, _) => FontLabel(); FontLabel();
        textSettings.Children.Add(new TextBlock { Text = "Текст: " }); textSettings.Children.Add(text); textSettings.Children.Add(fontLabel); textSettings.Children.Add(fontSize); header.Children.Add(textSettings);
        var controls = new WrapPanel();
        var rectangle = new Button { Content = "Добавить рамку", Margin = new Thickness(0, 0, 6, 6) };
        var ellipse = new Button { Content = "Добавить эллипс", Margin = new Thickness(0, 0, 6, 6) };
        var addText = new Button { Content = "Добавить текст", Margin = new Thickness(0, 0, 6, 6) };
        var undo = new Button { Content = "Отменить (Undo)", Margin = new Thickness(0, 0, 6, 6) };
        var redo = new Button { Content = "Повторить (Redo)", Margin = new Thickness(0, 0, 6, 6) };
        var remove = new Button { Content = "Удалить выбранную", Margin = new Thickness(0, 0, 6, 6) };
        var edit = new Button { Content = "Изменить выбранную…", Margin = new Thickness(0, 0, 6, 6) };
        controls.Children.Add(rectangle); controls.Children.Add(ellipse); controls.Children.Add(addText); controls.Children.Add(edit); controls.Children.Add(remove); controls.Children.Add(undo); controls.Children.Add(redo); header.Children.Add(controls);
        header.Children.Add(new TextBlock { Text = "Активные команды:", Margin = new Thickness(0, 4, 0, 4) });
        root.Children.Add(header);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var save = new Button { Content = "Сохранить новый PDF…", Margin = new Thickness(0, 0, 8, 0) };
        var close = new Button { Content = "Закрыть" }; footer.Children.Add(save); footer.Children.Add(close);
        var list = new ListBox { Height = 120 }; AutomationProperties.SetName(list, "Активные команды"); root.Children.Add(list);
        var redoSummary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetLiveSetting(redoSummary, AutomationLiveSetting.Polite);
        root.Children.Add(redoSummary);
        var previewStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
        AutomationProperties.SetName(previewStatus, "Состояние предпросмотра");
        AutomationProperties.SetLiveSetting(previewStatus, AutomationLiveSetting.Polite);
        root.Children.Add(previewStatus);
        var previewImage = new Image { Height = 300, Stretch = System.Windows.Media.Stretch.Uniform };
        AutomationProperties.SetName(previewImage, "Предпросмотр страницы с активными командами");
        root.Children.Add(previewImage); root.Children.Add(footer);
        window.Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var previewService = new PdfBatchPreviewService();
        using var coordinator = new BatchPreviewCoordinator<BitmapSource>(
            (commands, token) => previewService.RenderAsync(snapshot, page, commands, 110, token),
            image => { previewImage.Source = image; previewStatus.Text = "Предпросмотр актуален."; },
            error => { previewImage.Source = null; previewStatus.Text = "Не удалось создать предпросмотр: " + error.Message; });
        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        debounce.Tick += async (_, _) => { debounce.Stop(); await coordinator.RenderAsync(batch.Commands); };
        void SchedulePreview()
        {
            coordinator.Invalidate();
            debounce.Stop();
            previewImage.Source = null;
            previewStatus.Text = "Подготовка предпросмотра…";
            debounce.Start();
        }
        bool busy = false, saved = false, closed = false;
        void Refresh()
        {
            list.ItemsSource = batch.Commands.Select((c, i) => $"{i + 1}. " + (c switch
            {
                ShapeCommand s => $"{(s.Kind == ShapeKind.Rectangle ? "рамка" : "эллипс")}, {s.Width:0} × {s.Height:0} пт, {color.Items[(int)s.Color]}, X={s.X:P1}, Y={s.Y:P1}",
                TextCommand t => $"текст «{t.Text}», Arial {t.FontSize:0} пт, {color.Items[(int)t.Color]}, X={t.X:P1}, Y={t.Y:P1}",
                _ => "неизвестная команда"
            })).ToArray();
            var (additions, removals, changes) = batch.RedoCounts;
            redoSummary.Text = batch.CanRedo
                ? $"Можно повторить (Redo): добавлений — {additions}, удалений — {removals}, изменений — {changes}. Новое действие отбросит эту ветвь."
                : "Нет действий для повтора (Redo).";
            undo.IsEnabled = !busy && batch.CanUndo; redo.IsEnabled = !busy && batch.CanRedo;
            edit.IsEnabled = remove.IsEnabled = !busy && list.SelectedIndex >= 0 && list.SelectedIndex < batch.Position;
            rectangle.IsEnabled = ellipse.IsEnabled = addText.IsEnabled = !busy && batch.Position < ShapeBatch.MaxCommands;
            width.IsEnabled = height.IsEnabled = color.IsEnabled = xPosition.IsEnabled = yPosition.IsEnabled = fontSize.IsEnabled = text.IsEnabled = !busy;
            save.IsEnabled = !busy && batch.Position > 0; close.IsEnabled = !busy;
        }
        bool ApplyEdit(Func<bool> edit)
        {
            try { return edit(); }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(window, ex.Message, "Пакет фигур", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }
        void Add(ShapeKind kind)
        {
            if (ApplyEdit(() => batch.Add(new ShapeCommand(kind, xPosition.Value / 100, yPosition.Value / 100, width.Value, height.Value, (PdfTextColor)color.SelectedIndex),
                () => MessageBox.Show(window, "Добавление фигуры отбросит историю повтора, включая отменённые добавления, удаления и изменения. Продолжить?", "Пакет фигур", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes))) SchedulePreview();
            Refresh();
        }
        rectangle.Click += (_, _) => Add(ShapeKind.Rectangle); ellipse.Click += (_, _) => Add(ShapeKind.Ellipse);
        list.SelectionChanged += (_, _) => edit.IsEnabled = remove.IsEnabled = !busy && list.SelectedIndex >= 0 && list.SelectedIndex < batch.Position;
        edit.Click += (_, _) =>
        {
            var index = list.SelectedIndex;
            if (index < 0 || index >= batch.Position) return;
            var replacement = EditBatchCommand(window, batch.Commands[index]);
            if (replacement is null) return;
            if (ApplyEdit(() => batch.ReplaceAt(index, replacement, () => MessageBox.Show(window, "Изменение команды отбросит историю повтора, включая отменённые добавления, удаления и изменения. Продолжить?", "Пакет", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)))
            { Refresh(); list.SelectedIndex = index; SchedulePreview(); }
        };
        remove.Click += (_, _) =>
        {
            if (ApplyEdit(() => batch.RemoveAt(list.SelectedIndex, () => MessageBox.Show(window, "Удаление команды отбросит историю повтора, включая отменённые добавления, удаления и изменения. Продолжить?", "Пакет", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)))
            { Refresh(); SchedulePreview(); }
        };
        addText.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(text.Text) || text.Text.Any(char.IsControl))
            {
                MessageBox.Show(window, "Введите одну строку текста длиной до 200 символов без управляющих символов.", "Пакет", MessageBoxButton.OK, MessageBoxImage.Information); return;
            }
            if (ApplyEdit(() => batch.Add(new TextCommand(text.Text, xPosition.Value / 100, yPosition.Value / 100, fontSize.Value, (PdfTextColor)color.SelectedIndex),
                () => MessageBox.Show(window, "Добавление команды отбросит историю повтора, включая отменённые добавления, удаления и изменения. Продолжить?", "Пакет", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)))
            { text.Clear(); SchedulePreview(); }
            Refresh();
        };
        undo.Click += (_, _) => { batch.Undo(); Refresh(); SchedulePreview(); }; redo.Click += (_, _) => { batch.Redo(); Refresh(); SchedulePreview(); };
        void BatchPreviewKeyDown(object? _, KeyEventArgs args)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || args.OriginalSource is TextBoxBase)
                return;

            if (args.Key == Key.Z && batch.CanUndo)
            {
                batch.Undo();
                Refresh();
                SchedulePreview();
                args.Handled = true;
            }
            else if (args.Key == Key.Y && batch.CanRedo)
            {
                batch.Redo();
                Refresh();
                SchedulePreview();
                args.Handled = true;
            }
        }
        window.PreviewKeyDown += BatchPreviewKeyDown;
        close.Click += (_, _) => window.Close();
        window.Closing += (_, args) =>
        {
            if (busy) { args.Cancel = true; return; }
            var warning = saved ? null : BatchDiscardWarning.ForClose(batch.HasUnsavedWork, text.Text);
            if (warning is not null && MessageBox.Show(window, warning, "Пакет фигур", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) args.Cancel = true;
        };
        window.Closed += (_, _) => { closed = true; window.PreviewKeyDown -= BatchPreviewKeyDown; debounce.Stop(); coordinator.Dispose(); };
        CancelEventHandler ownerClosing = (_, args) => { if (closed) return; window.Close(); if (!closed) args.Cancel = true; };
        Closing += ownerClosing;
        save.Click += async (_, _) =>
        {
            var warning = BatchDiscardWarning.ForSave(batch.CanRedo, text.Text);
            if (warning is not null && MessageBox.Show(window, warning, "Пакет", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (closed) return;
            var dialog = new SaveFileDialog { Title = "Сохранить пакет текста и фигур в новый PDF", Filter = "PDF-документы (*.pdf)|*.pdf", DefaultExt = ".pdf", AddExtension = true, OverwritePrompt = false, FileName = Path.GetFileNameWithoutExtension(source) + "_edited.pdf" };
            if (dialog.ShowDialog(window) != true || closed) return;
            var destination = dialog.FileName;
            if (File.Exists(destination) || !WindowManager.Instance.TryBeginSave(destination))
            {
                MessageBox.Show(window, "Файл существует, открыт или занят. Выберите другое имя.", "Пакет фигур", MessageBoxButton.OK, MessageBoxImage.Information); return;
            }
            busy = true; Refresh();
            try
            {
                await _documentEditingService.AddShapeBatchCopyAsync(snapshot, source, page, batch.Commands, destination);
                saved = true;
                if (!closed) MessageBox.Show(window, "Пакет сохранён в новый PDF. Исходный файл не изменён.", "Пакет фигур");
            }
            catch (Exception ex) { if (!closed) MessageBox.Show(window, "Не удалось сохранить пакет. Исходный файл не изменён.\n\n" + ex.Message, "Пакет фигур", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { WindowManager.Instance.EndSave(destination); busy = false; if (!closed) Refresh(); }
            if (saved && !closed) window.Close();
        };
        Refresh(); SchedulePreview();
        try { window.ShowDialog(); }
        finally { Closing -= ownerClosing; }
    }
}
