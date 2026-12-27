using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using LumaPdf.Views;
using Xunit;

namespace LumaPdf.Tests;

public sealed class OcrResultTests
{
    private sealed class Context : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
    }

    [Theory]
    [InlineData(false, "previous")]
    [InlineData(true, "new")]
    public void Repeat_KeepsPreviousUntilSuccessAndRetainsItOnError(bool success, string expected)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var owner = new Window(); var window = new Window();
                var lifetime = new OcrWindowLifetime(owner, window, new Context(), new Context());
                var start = new Button(); var language = new ComboBox();
                var copy = new Button { IsEnabled = true }; var save = new Button { IsEnabled = true };
                var text = new TextBox { Text = "previous" }; var status = new TextBlock();
                var state = new OcrResultState(); state.Succeed("Русский (ru)");
                var label = new TextBlock { Text = state.Label };
                var completion = new TaskCompletionSource<string>();
                Assert.True(lifetime.TryStart());
                var task = MainWindow.RunOcrAsync(lifetime, start, language, copy, save, text, status, label, state, "English (en)", _ => completion.Task);
                Assert.Equal("previous", text.Text);
                Assert.Contains("Предыдущий результат · язык: Русский (ru)", label.Text);
                Assert.True(copy.IsEnabled); Assert.True(save.IsEnabled);
                Assert.False(start.IsEnabled); Assert.False(language.IsEnabled);
                if (success) completion.SetResult("new"); else completion.SetException(new InvalidOperationException("failed"));
                task.GetAwaiter().GetResult();
                Assert.Equal(expected, text.Text);
                Assert.Equal(success ? "Текущий результат · язык: English (en)" : "Предыдущий результат · язык: Русский (ru)", label.Text);
                Assert.True(copy.IsEnabled); Assert.True(save.IsEnabled);
                Assert.True(start.IsEnabled); Assert.True(language.IsEnabled);
                if (!success) Assert.Contains("failed", status.Text);
                lifetime.Close();
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void State_TracksEmptyResultsAndRepeatedFailures()
    {
        var state = new OcrResultState();
        state.Start();
        Assert.Equal("Результата распознавания пока нет.", state.Label);
        state.Succeed("Русский (ru)");
        Assert.Equal("Текущий результат · язык: Русский (ru)", state.Label);
        state.Start();
        state.Start();
        Assert.Equal("Предыдущий результат · язык: Русский (ru)", state.Label);
        state.Succeed("English (en)");
        Assert.Equal("Текущий результат · язык: English (en)", state.Label);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosingDuringAttempt_DoesNotReplaceResult(bool canceled)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var lifetime = new OcrWindowLifetime(new Window(), new Window(), new Context(), new Context());
                var state = new OcrResultState(); state.Succeed("Русский (ru)");
                var label = new TextBlock { Text = state.Label }; var text = new TextBox { Text = "previous" };
                var completion = new TaskCompletionSource<string>();
                Assert.True(lifetime.TryStart());
                var task = MainWindow.RunOcrAsync(lifetime, new Button(), new ComboBox(), new Button(), new Button(), text, new TextBlock(), label, state, "English (en)", _ => completion.Task);
                lifetime.Close();
                if (canceled) completion.SetCanceled(); else completion.SetResult("late");
                task.GetAwaiter().GetResult();
                Assert.Equal("previous", text.Text);
                Assert.Equal("Предыдущий результат · язык: Русский (ru)", label.Text);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
