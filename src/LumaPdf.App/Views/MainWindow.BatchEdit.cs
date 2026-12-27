using System.Windows;
using System.Windows.Controls;
using LumaPdf.Services;

namespace LumaPdf.Views;

public partial class MainWindow
{
    private static BatchCommand? EditBatchCommand(Window owner, BatchCommand command)
    {
        var dialog = new Window { Title = "Параметры команды", Owner = owner, Width = 460, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = owner.Background, Foreground = owner.Foreground, ResizeMode = ResizeMode.NoResize };
        var panel = new StackPanel { Margin = new Thickness(16) };
        dialog.Content = panel;
        Slider AddSlider(string label, double min, double max, double value, double tick)
        {
            var caption = new TextBlock();
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = tick, IsSnapToTickEnabled = true };
            void Update() => caption.Text = $"{label}: {slider.Value:0.0}";
            slider.ValueChanged += (_, _) => Update(); Update();
            panel.Children.Add(caption); panel.Children.Add(slider);
            return slider;
        }
        var x = AddSlider("X, %", 0, 100, (command is ShapeCommand s ? s.X : ((TextCommand)command).X) * 100, 0.1);
        var y = AddSlider("Y, %", 0, 100, (command is ShapeCommand s2 ? s2.Y : ((TextCommand)command).Y) * 100, 0.1);
        var selectedColor = command is ShapeCommand shape ? shape.Color : ((TextCommand)command).Color;
        panel.Children.Add(new TextBlock { Text = "Цвет" });
        var color = new ComboBox { ItemsSource = new[] { "Чёрный", "Красный", "Синий", "Зелёный" }, SelectedIndex = (int)selectedColor };
        panel.Children.Add(color);
        Slider? width = null, height = null, fontSize = null;
        TextBox? text = null;
        ComboBox? kind = null;
        if (command is ShapeCommand figure)
        {
            panel.Children.Add(new TextBlock { Text = "Фигура" });
            kind = new ComboBox { ItemsSource = new[] { "Рамка", "Эллипс" }, SelectedIndex = (int)figure.Kind };
            panel.Children.Add(kind);
            width = AddSlider("Ширина, пт", 10, 500, figure.Width, 10);
            height = AddSlider("Высота, пт", 10, 500, figure.Height, 10);
        }
        else if (command is TextCommand entry)
        {
            panel.Children.Add(new TextBlock { Text = "Текст (одна строка, до 200 символов)" });
            text = new TextBox { Text = entry.Text, MaxLength = 200 };
            panel.Children.Add(text);
            fontSize = AddSlider("Arial, пт", 6, 72, entry.FontSize, 1);
        }
        panel.Children.Add(new TextBlock { Text = "Команда должна целиком помещаться на странице; результат проверяется в предпросмотре и при сохранении.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var accept = new Button { Content = "Применить", IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Отмена", IsCancel = true };
        buttons.Children.Add(accept); buttons.Children.Add(cancel); panel.Children.Add(buttons);
        BatchCommand? result = null;
        accept.Click += (_, _) =>
        {
            if (text is not null && (string.IsNullOrWhiteSpace(text.Text) || text.Text.Length > 200 || text.Text.Any(char.IsControl)))
            {
                MessageBox.Show(dialog, "Введите одну строку текста длиной до 200 символов без управляющих символов.", "Пакет", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            result = text is not null
                ? new TextCommand(text.Text, x.Value / 100, y.Value / 100, fontSize!.Value, (PdfTextColor)color.SelectedIndex)
                : new ShapeCommand((ShapeKind)kind!.SelectedIndex, x.Value / 100, y.Value / 100, width!.Value, height!.Value, (PdfTextColor)color.SelectedIndex);
            dialog.DialogResult = true;
        };
        return dialog.ShowDialog() == true ? result : null;
    }
}
