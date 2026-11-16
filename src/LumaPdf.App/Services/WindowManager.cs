using System.Collections.ObjectModel;
using System.Windows;
using LumaPdf.ViewModels;
using LumaPdf.Views;

namespace LumaPdf.Services;

/// <summary>
/// Управляет множественными окнами приложения и передачей вкладок между ними
/// </summary>
public sealed class WindowManager
{
    private static WindowManager? _instance;
    public static WindowManager Instance => _instance ??= new WindowManager();

    private readonly ObservableCollection<MainWindow> _windows = [];

    public IReadOnlyList<MainWindow> Windows => _windows;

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

    public async Task MoveTabToWindow(PdfTabViewModel tab, MainWindow sourceWindow, MainWindow targetWindow)
    {
        if (tab is null || sourceWindow is null || targetWindow is null || ReferenceEquals(sourceWindow, targetWindow))
            return;

        var sourceViewModel = sourceWindow.ViewModel;
        var targetViewModel = targetWindow.ViewModel;

        if (!sourceViewModel.Documents.Contains(tab))
            return;

        // Удаляем из источника
        sourceViewModel.Documents.Remove(tab);
        if (ReferenceEquals(sourceViewModel.SelectedTab, tab))
            sourceViewModel.SelectedTab = sourceViewModel.Documents.LastOrDefault();

        // Добавляем в целевое окно
        targetViewModel.Documents.Add(tab);
        targetViewModel.SelectedTab = tab;

        targetWindow.Activate();
        await Task.Yield();
    }
}
