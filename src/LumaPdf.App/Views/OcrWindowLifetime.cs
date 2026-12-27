using System.ComponentModel;
using System.Windows;
using LumaPdf.ViewModels;

namespace LumaPdf.Views;

// All methods and event handlers run on the owning window's dispatcher.
internal sealed class OcrWindowLifetime
{
    private readonly Window _owner, _window;
    private readonly INotifyPropertyChanged _viewModel, _tab;
    private readonly CancellationTokenSource _cancellation = new();
    private bool _running;

    internal OcrWindowLifetime(Window owner, Window window, INotifyPropertyChanged viewModel, INotifyPropertyChanged tab)
    {
        _owner = owner; _window = window; _viewModel = viewModel; _tab = tab;
        owner.Closed += OnClosed;
        window.Closed += OnClosed;
        viewModel.PropertyChanged += ContextChanged;
        tab.PropertyChanged += ContextChanged;
    }

    internal bool IsClosed { get; private set; }
    internal CancellationToken Token => _cancellation.Token;

    internal bool TryStart()
    {
        if (IsClosed || _running) return false;
        _running = true;
        return true;
    }

    internal void Finish()
    {
        _running = false;
        if (IsClosed) _cancellation.Dispose();
    }

    internal void Close()
    {
        if (IsClosed) return;
        IsClosed = true;
        _owner.Closed -= OnClosed;
        _window.Closed -= OnClosed;
        _viewModel.PropertyChanged -= ContextChanged;
        _tab.PropertyChanged -= ContextChanged;
        _cancellation.Cancel();
        if (!_running) _cancellation.Dispose();
    }

    private void OnClosed(object? sender, EventArgs e) => Close();

    private void ContextChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((sender == _viewModel && e.PropertyName == nameof(MainViewModel.SelectedTab)) ||
            (sender == _tab && e.PropertyName == nameof(PdfTabViewModel.CurrentPage)))
            _window.Close();
    }
}
