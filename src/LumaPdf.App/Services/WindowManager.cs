using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using LumaPdf.ViewModels;
using LumaPdf.Views;

namespace LumaPdf.Services;

public sealed class FileOperationBusyException : InvalidOperationException
{
    public FileOperationBusyException() : base("Файл сейчас сохраняется.") { }
}

/// <summary>
/// Управляет множественными окнами приложения и передачей вкладок между ними
/// </summary>
public sealed class WindowManager
{
    private static WindowManager? _instance;
    public static WindowManager Instance => _instance ??= new WindowManager();

    private readonly ObservableCollection<MainWindow> _windows = [];
    private readonly HashSet<string> _saving = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _opening = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<MainWindow> Windows => _windows;

    public bool TryBeginSave(string path)
    {
        path = Path.GetFullPath(path);
        if (_saving.Contains(path) || _opening.ContainsKey(path) || _windows.Any(window =>
            window.ViewModel.Documents.Any(tab => string.Equals(tab.Document.FilePath, path, StringComparison.OrdinalIgnoreCase))))
            return false;
        return _saving.Add(path);
    }

    public void EndSave(string path) => _saving.Remove(Path.GetFullPath(path));

    public bool TryBeginOpen(string path)
    {
        path = Path.GetFullPath(path);
        if (_saving.Contains(path)) return false;
        _opening.TryGetValue(path, out var count);
        _opening[path] = count + 1;
        return true;
    }

    public void EndOpen(string path)
    {
        path = Path.GetFullPath(path);
        if (_opening[path] == 1) _opening.Remove(path);
        else _opening[path]--;
    }

    private WindowManager() { }

    public void RegisterWindow(MainWindow window)
    {
        if (!_windows.Contains(window))
        {
            _windows.Add(window);
            window.Closed += (_, _) => _windows.Remove(window);
        }
    }

    public MainWindow CreateNewWindow()
    {
        var window = new MainWindow();
        RegisterWindow(window);
        window.Show();
        return window;
    }

    public async Task MoveTabToNewWindow(PdfTabViewModel tab, MainWindow sourceWindow)
    {
        if (tab is null || sourceWindow is null)
            return;

        // Удаляем вкладку из исходного окна
        var viewModel = sourceWindow.ViewModel;
        if (!viewModel.Documents.Contains(tab))
            return;

        viewModel.Documents.Remove(tab);
        if (ReferenceEquals(viewModel.SelectedTab, tab))
            viewModel.SelectedTab = viewModel.Documents.LastOrDefault();

        // Создаём новое окно
        var newWindow = CreateNewWindow();
        var newViewModel = newWindow.ViewModel;
        
        // Добавляем вкладку в новое окно
        newViewModel.Documents.Add(tab);
        newViewModel.SelectedTab = tab;

        // Восстанавливаем привязку к новому окну
        await Task.Yield();
    }

    public bool MoveTabToWindow(PdfTabViewModel tab, MainWindow sourceWindow, MainWindow targetWindow)
    {
        if (tab is null || sourceWindow is null || targetWindow is null || ReferenceEquals(sourceWindow, targetWindow))
            return false;

        var sourceViewModel = sourceWindow.ViewModel;
        var targetViewModel = targetWindow.ViewModel;

        if (!sourceViewModel.TryMoveTabTo(tab, targetViewModel))
            return false;

        targetWindow.Activate();
        return true;
    }
}
