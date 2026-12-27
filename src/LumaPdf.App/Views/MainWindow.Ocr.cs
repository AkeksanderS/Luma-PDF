using System.Windows;
using System.Windows.Controls;
using LumaPdf.Services;
using Microsoft.Win32;
using Windows.Globalization;

namespace LumaPdf.Views;

public partial class MainWindow
{
    private void Ocr_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab is not { } tab) return;
        try
        {
            var languages = PageOcrService.Languages();
            if (languages.Count == 0)
            {
                MessageBox.Show(this, "В Windows нет установленных языков распознавания. Установите языковой компонент OCR в параметрах Windows.", "OCR", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int page = tab.CurrentPage;
            var window = new Window { Title = $"OCR · {tab.Title} · страница {page}", Owner = this, Width = 680, Height = 500, MinWidth = 400, MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background, Foreground = Foreground };
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var language = new ComboBox { ItemsSource = languages, DisplayMemberPath = nameof(Windows.Globalization.Language.DisplayName), Width = 210, SelectedIndex = 0, ToolTip = "Язык распознавания Windows" };
            var start = new Button { Content = "Распознать", Margin = new Thickness(8, 0, 0, 0) };
            var copy = new Button { Content = "Копировать", Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
            var save = new Button { Content = "Сохранить TXT", Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
            top.Children.Add(language); top.Children.Add(start); top.Children.Add(copy); top.Children.Add(save);
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            var status = new TextBlock { Text = "Распознаётся только эта страница; данные не отправляются в сеть.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(status, Dock.Top); root.Children.Add(status);
            var resultState = new OcrResultState();
            var resultLabel = new TextBlock { Text = resultState.Label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(resultLabel, Dock.Top); root.Children.Add(resultLabel);
            var text = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            root.Children.Add(text); window.Content = root;
            var lifetime = new OcrWindowLifetime(this, window, _viewModel, tab);
            copy.Click += (_, _) =>
            {
                try { if (text.Text.Length > 0) Clipboard.SetText(text.Text); }
                catch (Exception ex) { MessageBox.Show(window, "Не удалось скопировать текст: " + ex.Message, "OCR"); }
            };
            save.Click += (_, _) =>
            {
                try
                {
                    var dialog = new SaveFileDialog
                    {
                        Title = "Сохранить распознанный текст в новый файл",
                        Filter = "Текстовые файлы (*.txt)|*.txt",
                        DefaultExt = ".txt", AddExtension = true, OverwritePrompt = false,
                        FileName = System.IO.Path.GetFileNameWithoutExtension(tab.Document.FilePath) + $"_page_{page}.txt"
                    };
                    if (dialog.ShowDialog(window) != true || lifetime.IsClosed) return;
                    OcrTextExport.Save(dialog.FileName, tab.Document.FilePath, text.Text);
                    status.Text = "Текст сохранён в UTF-8.";
                }
                catch (Exception ex)
                {
                    if (!lifetime.IsClosed) MessageBox.Show(window, "Не удалось сохранить текст: " + ex.Message, "OCR", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };
            start.Click += async (_, _) =>
            {
                if (language.SelectedItem is not Language selected || !lifetime.TryStart()) return;
                await RunOcrAsync(lifetime, start, language, copy, save, text, status, resultLabel, resultState, $"{selected.DisplayName} ({selected.LanguageTag})",
                    token => new PageOcrService().RecognizeAsync(tab.Document, page, selected.LanguageTag, token));
            };
            try { window.Show(); }
            catch { lifetime.Close(); throw; }
        }
        catch (Exception ex) { MessageBox.Show(this, "Не удалось запустить OCR: " + ex.Message, "OCR", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    internal static async Task RunOcrAsync(OcrWindowLifetime lifetime, Button start, ComboBox language,
        Button copy, Button save, TextBox text, TextBlock status, TextBlock resultLabel, OcrResultState resultState,
        string resultLanguage, Func<CancellationToken, Task<string>> recognize)
    {
        var token = lifetime.Token;
        start.IsEnabled = language.IsEnabled = false;
        resultState.Start();
        resultLabel.Text = resultState.Label;
        status.Text = "Распознавание… Закрытие окна отменяет ожидание; текущая операция может завершиться позже.";
        try
        {
            var result = await recognize(token);
            if (lifetime.IsClosed || token.IsCancellationRequested) return;
            text.Text = result;
            resultState.Succeed(resultLanguage);
            resultLabel.Text = resultState.Label;
            status.Text = result.Length == 0 ? "Текст не найден." : "Распознавание завершено. Проверьте результат: возможны ошибки.";
            copy.IsEnabled = save.IsEnabled = result.Length > 0;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!lifetime.IsClosed) status.Text = "Ошибка OCR: " + ex.Message; }
        finally { if (!lifetime.IsClosed) start.IsEnabled = language.IsEnabled = true; lifetime.Finish(); }
    }
}
