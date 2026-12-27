using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LumaPdf.Services;
using PdfSharp.Pdf;
using PDFtoImage;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfBatchPreviewTests
{
    [Fact]
    public void PreviewPixelLimitIncludesBoundaryAndRetainsDimensions()
    {
        Assert.Equal((2000, 2000), PdfBatchPreviewService.MeasurePreview(2000, 2000, 72));
        Assert.Equal((1000, 3999), PdfBatchPreviewService.MeasurePreview(1000, 3999, 72));
        Assert.Throws<InvalidDataException>(() => PdfBatchPreviewService.MeasurePreview(2001, 2000, 72));
        Assert.Throws<InvalidDataException>(() => PdfBatchPreviewService.MeasurePreview(0, 100, 72));
    }

    [Fact]
    public async Task PreviewOperationsAreSerializedAndWaitingCanBeCanceled()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        Task<BitmapSource>? first = null;
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            var service = new PdfBatchPreviewService(stream =>
            {
                entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                var bitmap = new BitmapImage();
                bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
                return bitmap;
            });
            first = service.RenderAsync(snapshot, 1, [], 110, CancellationToken.None);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            using var cancellation = new CancellationTokenSource();
            // An invalid page would fail during preparation if it entered concurrently.
            var waiting = new PdfBatchPreviewService().RenderAsync(snapshot, 0, [], 110, cancellation.Token);
            Assert.False(waiting.IsCompleted);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            release.Set();
            await first.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await service.RenderAsync(snapshot, 0, [], 110, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        }
        finally
        {
            release.Set();
            if (first != null) await first.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            File.Delete(path);
        }
    }

    [Fact]
    public async Task DecodeDoesNotBlockDispatcherSynchronizationContext()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        var dispatcherReady = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var decoding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcherReady.SetResult(dispatcher);
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var dispatcher = await dispatcherReady.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Task<BitmapSource>? preview = null;
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            var service = new PdfBatchPreviewService(stream =>
            {
                decoding.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                var bitmap = new BitmapImage();
                bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
                return bitmap;
            });
            preview = await dispatcher.InvokeAsync(() => service.RenderAsync(snapshot, 1, [], 110, CancellationToken.None)).Task;
            await decoding.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            var responsive = dispatcher.InvokeAsync(() => SynchronizationContext.Current is DispatcherSynchronizationContext).Task;
            Assert.True(await responsive.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            release.Set();
            Assert.True((await preview.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).IsFrozen);
        }
        finally
        {
            release.Set();
            if (preview != null) await preview.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
            File.Delete(path);
        }
    }

    [Fact]
    public async Task CoordinatorRendersSnapshotWithActiveHistoryAfterUndo()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            var batch = new ShapeBatch();
            batch.Add(new ShapeCommand(ShapeKind.Rectangle, 0.1, 0.1, 20, 20, PdfTextColor.Red));
            batch.Add(new ShapeCommand(ShapeKind.Ellipse, 0.3, 0.3, 20, 20, PdfTextColor.Blue));
            batch.Undo();
            File.Delete(path);
            BitmapSource? actual = null;
            Exception? error = null;
            var service = new PdfBatchPreviewService();
            using var coordinator = new BatchPreviewCoordinator<BitmapSource>(
                (commands, token) => service.RenderAsync(snapshot, 1, commands, 110, token),
                image => actual = image, ex => error = ex);
            await coordinator.RenderAsync(batch.Commands);
            var expected = await service.RenderAsync(snapshot, 1, batch.Commands, 110, CancellationToken.None);
            Assert.Null(error);
            Assert.NotNull(actual);
            Assert.Equal(Pixels(expected), Pixels(actual));
            Assert.True(batch.CanRedo);
            Assert.Equal(2, batch.History.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task PreviewTracksRemovalUndoAndRedo()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            var batch = new ShapeBatch();
            batch.Add(new ShapeCommand(ShapeKind.Rectangle, 0.1, 0.1, 80, 80, PdfTextColor.Red));
            batch.Add(new ShapeCommand(ShapeKind.Ellipse, 0.4, 0.4, 80, 80, PdfTextColor.Blue));
            var service = new PdfBatchPreviewService();
            var before = await service.RenderAsync(snapshot, 1, batch.Commands, 110, CancellationToken.None);
            batch.RemoveAt(0);
            var removed = await service.RenderAsync(snapshot, 1, batch.Commands, 110, CancellationToken.None);
            Assert.False(Pixels(before).SequenceEqual(Pixels(removed)));
            batch.Undo();
            var restored = await service.RenderAsync(snapshot, 1, batch.Commands, 110, CancellationToken.None);
            Assert.Equal(Pixels(before), Pixels(restored));
            batch.Redo();
            var redone = await service.RenderAsync(snapshot, 1, batch.Commands, 110, CancellationToken.None);
            Assert.Equal(Pixels(removed), Pixels(redone));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task PreviewMatchesSavedPageAndUsesSnapshotAndActiveCommands()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.AddPage(); document.Save(source); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(source);
            var batch = new ShapeBatch();
            batch.Add(new TextCommand("Preview", 0.1, 0.1, 18, PdfTextColor.Blue));
            batch.Add(new ShapeCommand(ShapeKind.Ellipse, 0.3, 0.3, 80, 50, PdfTextColor.Red));
            batch.Add(new TextCommand("Undo", 0.5, 0.5, 12, PdfTextColor.Black));
            batch.Undo();
            var commands = batch.Commands;
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(snapshot, source, 2, commands, output);
            File.Delete(source);
            var preview = await new PdfBatchPreviewService().RenderAsync(snapshot, 2, commands, 110, CancellationToken.None);
            var saved = await PdfRenderQueue.Shared.EnqueueAsync(PdfRenderPriority.CurrentPage, token => Task.Run(() =>
            {
                using var pdf = File.OpenRead(output);
                var size = Conversion.GetPageSize(pdf, 1, leaveOpen: true);
                var target = RenderBudget.Measure(size.Width, size.Height, 110);
                pdf.Position = 0;
                using var image = new MemoryStream();
                Conversion.SavePng(image, pdf, 1, options: new PDFtoImage.RenderOptions(Dpi: 110, Width: target.Width, Height: target.Height, WithAspectRatio: false, WithAnnotations: true));
                image.Position = 0;
                var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = image; bitmap.EndInit(); bitmap.Freeze();
                return bitmap;
            }, token), CancellationToken.None);
            Assert.Equal(saved.PixelWidth, preview.PixelWidth);
            Assert.Equal(saved.PixelHeight, preview.PixelHeight);
            Assert.Equal(Pixels(saved), Pixels(preview));
            Assert.Single(Directory.GetFiles(directory));
            Assert.True(batch.CanRedo);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task PreviewRejectsInvalidLimitsAndHonorsCancellation()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            var service = new PdfBatchPreviewService();
            var command = new ShapeCommand(ShapeKind.Rectangle, 0.1, 0.1, 20, 20, PdfTextColor.Red);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await service.RenderAsync(snapshot, 1, [command], 110, new CancellationToken(true)));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await service.RenderAsync(snapshot, 0, [command], 110, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await service.RenderAsync(snapshot, 1, [command], 421, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await service.RenderAsync(snapshot, 1, Enumerable.Repeat(command, ShapeBatch.MaxCommands + 1), 110, CancellationToken.None));
            Assert.Throws<InvalidDataException>(() => RenderBudget.Measure(20000, 20000, 420));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task PreviewCanBeCanceledWhileWaitingForSharedQueue()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? blocker = null;
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            blocker = PdfRenderQueue.Shared.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
            {
                entered.SetResult();
                await release.Task;
                return 0;
            }, CancellationToken.None);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            using var cancellation = new CancellationTokenSource();
            var preview = new PdfBatchPreviewService().RenderAsync(snapshot, 1, [], 110, cancellation.Token);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await preview.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        }
        finally
        {
            release.TrySetResult();
            if (blocker != null) await blocker;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task PreparationFailureDoesNotWaitForPdfiumQueue()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? blocker = null;
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(path); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(path);
            blocker = PdfRenderQueue.Shared.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
            {
                entered.SetResult();
                await release.Task;
                return 0;
            }, CancellationToken.None);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            var preview = new PdfBatchPreviewService().RenderAsync(snapshot, 0, [], 110, CancellationToken.None);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await preview.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        }
        finally
        {
            release.TrySetResult();
            if (blocker != null) await blocker;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task PublicBatchSaveCopiesCommandsBeforeReturning()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument()) { document.AddPage(); document.Save(source); }
            var commands = new List<BatchCommand> { new ShapeCommand(ShapeKind.Rectangle, 0.1, 0.1, 20, 20, PdfTextColor.Red) };
            var save = new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 1, commands, output);
            commands.Clear();
            await save;
            using var result = PdfSharp.Pdf.IO.PdfReader.Open(output, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            Assert.Single(result.Pages[0].Annotations);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static byte[] Pixels(BitmapSource bitmap)
    {
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        return pixels;
    }
}
