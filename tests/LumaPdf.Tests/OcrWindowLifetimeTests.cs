using System.ComponentModel;
using System.Windows;
using LumaPdf.Views;
using Xunit;

namespace LumaPdf.Tests;

public sealed class OcrWindowLifetimeTests
{
    private sealed class Context : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        public int Subscribers { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { _changed += value; Subscribers++; }
            remove { _changed -= value; Subscribers--; }
        }
        public void Change(string name) => _changed?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void ClosingEitherWindow_CancelsAndUnsubscribes(bool closeOwner, bool running) => OnSta(() =>
    {
        var owner = new Window(); owner.Show();
        var child = new Window { Owner = owner };
        var model = new Context(); var tab = new Context();
        var lifetime = new OcrWindowLifetime(owner, child, model, tab);
        var token = lifetime.Token;
        if (running) Assert.True(lifetime.TryStart());
        child.Show();
        if (closeOwner) owner.Close(); else child.Close();
        Assert.True(lifetime.IsClosed);
        Assert.True(token.IsCancellationRequested);
        Assert.Equal(0, model.Subscribers); Assert.Equal(0, tab.Subscribers);
        Assert.False(lifetime.TryStart());
        lifetime.Close();
        if (running)
        {
            using var registration = token.Register(() => { });
            lifetime.Finish();
        }
        if (!closeOwner) owner.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ContextChange_ClosesChildAndUnsubscribes(bool selectedTab) => OnSta(() =>
    {
        var owner = new Window(); owner.Show(); var child = new Window { Owner = owner };
        var model = new Context(); var tab = new Context();
        var lifetime = new OcrWindowLifetime(owner, child, model, tab);
        child.Show();
        if (selectedTab) model.Change("SelectedTab"); else tab.Change("CurrentPage");
        Assert.True(lifetime.IsClosed);
        Assert.Equal(0, model.Subscribers); Assert.Equal(0, tab.Subscribers);
        owner.Close();
    });

    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
