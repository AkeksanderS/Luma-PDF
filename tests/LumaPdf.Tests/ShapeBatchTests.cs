using System.IO;
using LumaPdf.Services;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace LumaPdf.Tests;

public sealed class ShapeBatchTests
{
    private static readonly ShapeCommand A = new(ShapeKind.Rectangle, 0.1, 0.2, 40, 30, PdfTextColor.Red);
    private static readonly ShapeCommand B = new(ShapeKind.Ellipse, 0.3, 0.4, 50, 60, PdfTextColor.Blue);

    [Fact]
    public void Replace_IsSingleUndoableOperationAndPreservesRedoUntilConfirmed()
    {
        var batch = new ShapeBatch();
        var text = new TextCommand("До", 0.1, 0.2, 12, PdfTextColor.Black);
        var changed = text with { Text = "После" };
        batch.Add(A); batch.Add(text); batch.Add(B); batch.Undo();
        Assert.False(batch.ReplaceAt(1, changed));
        Assert.False(batch.ReplaceAt(1, changed, () => false));
        Assert.False(batch.ReplaceAt(2, changed, () => throw new Exception()));
        Assert.False(batch.ReplaceAt(1, text, () => throw new Exception()));
        Assert.True(batch.CanRedo);
        Assert.True(batch.ReplaceAt(1, changed, () => true));
        Assert.Equal(new BatchCommand[] { A, changed }, batch.Commands);
        Assert.False(batch.CanRedo);
        batch.Undo(); Assert.Equal(new BatchCommand[] { A, text }, batch.Commands);
        batch.Redo(); Assert.Equal(new BatchCommand[] { A, changed }, batch.Commands);
        batch.Undo(); batch.Undo(); Assert.Equal(new BatchCommand[] { A }, batch.Commands);
        batch.Redo(); batch.Redo(); Assert.Equal(new BatchCommand[] { A, changed }, batch.Commands);
    }

    [Fact]
    public void HistoryLimit_RejectsEditsWithoutLosingCommandsAndSupportsUndoRedoAndBranch()
    {
        var batch = new ShapeBatch();
        batch.Add(A);
        for (var i = 1; i < ShapeBatch.MaxHistoryOperations; i++)
        {
            if (i % 2 == 1) batch.Add(B);
            else batch.RemoveAt(1);
        }
        var before = batch.Commands.ToArray();
        Assert.Throws<InvalidOperationException>(() => batch.Add(A));
        Assert.Throws<InvalidOperationException>(() => batch.RemoveAt(0));
        Assert.Throws<InvalidOperationException>(() => batch.ReplaceAt(0, B));
        Assert.Equal(before, batch.Commands);
        Assert.True(batch.CanUndo);
        Assert.False(batch.CanRedo);
        batch.Undo();
        Assert.Equal(new[] { A }, batch.Commands);
        Assert.True(batch.CanRedo);
        Assert.False(batch.Add(A, () => false));
        Assert.Equal(new[] { A }, batch.Commands);
        batch.Redo();
        Assert.Equal(before, batch.Commands);
        batch.Undo();
        Assert.True(batch.Add(A, () => true));
        Assert.Equal(new[] { A, A }, batch.Commands);
        Assert.False(batch.CanRedo);
        Assert.Throws<InvalidOperationException>(() => batch.RemoveAt(0));
        batch.Undo();
        Assert.Equal(new[] { A }, batch.Commands);
        batch.Redo();
        Assert.Equal(new[] { A, A }, batch.Commands);
    }

    [Theory]
    [InlineData(false, "", false, false)]
    [InlineData(true, "", true, false)]
    [InlineData(false, " ", false, true)]
    [InlineData(true, "черновик", true, true)]
    public void DiscardWarnings_DistinguishCommandsAndDraft(bool hasCommands, string draft, bool commandsExpected, bool draftExpected)
    {
        var close = BatchDiscardWarning.ForClose(hasCommands, draft);
        var save = BatchDiscardWarning.ForSave(hasCommands, draft);
        Assert.Equal(commandsExpected || draftExpected, close is not null);
        Assert.Equal(commandsExpected || draftExpected, save is not null);
        if (close is not null)
        {
            Assert.Equal(commandsExpected, close.Contains("команды"));
            Assert.Equal(draftExpected, close.Contains("не добавленный"));
        }
        if (save is not null)
        {
            Assert.Equal(commandsExpected, save.Contains("отменённые добавления, удаления и изменения"));
            Assert.Equal(draftExpected, save.Contains("не добавленный"));
        }
    }

    [Fact]
    public void RedoCounts_TrackAllOperationTypesAndBranching()
    {
        var batch = new ShapeBatch();
        batch.Add(A); batch.Add(B); batch.ReplaceAt(0, B); batch.RemoveAt(1);
        batch.Undo(); batch.Undo(); batch.Undo();
        Assert.Equal(new[] { A }, batch.Commands);
        Assert.Equal((1, 1, 1), batch.RedoCounts);
        Assert.False(batch.Add(A, () => false));
        Assert.Equal((1, 1, 1), batch.RedoCounts);
        batch.Redo();
        Assert.Equal((0, 1, 1), batch.RedoCounts);
        Assert.True(batch.RemoveAt(0, () => true));
        Assert.Equal((0, 0, 0), batch.RedoCounts);
    }

    [Fact]
    public void SaveConfirmation_DecliningRedoLossPreservesHistory()
    {
        var batch = new ShapeBatch(); batch.Add(A); batch.Add(B); batch.Undo();
        Assert.False(batch.ConfirmSave(() => false));
        Assert.Equal(new[] { A }, batch.Commands);
        Assert.Equal(new[] { A, B }, batch.History);
        Assert.True(batch.CanRedo);
        Assert.True(batch.ConfirmSave(() => true));
        batch.Redo();
        Assert.True(batch.ConfirmSave(() => throw new Exception("Unexpected prompt")));
    }

    [Fact]
    public async Task Snapshot_RemainsStableAfterSourceChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.Save(source); }
            var snapshot = await PdfBatchSnapshot.CreateAsync(source);
            File.WriteAllBytes(source, [1, 2, 3]);
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(snapshot, source, 1, new[] { A }, output);
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Single(result.Pages[0].Annotations);
            Assert.Equal(2, Directory.GetFiles(directory).Length);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Snapshot_RejectsEmptyAndOversizedFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf");
        try
        {
            File.WriteAllBytes(source, []);
            await Assert.ThrowsAsync<InvalidDataException>(() => PdfBatchSnapshot.CreateAsync(source));
            using (var file = File.OpenWrite(source)) file.SetLength((long)PdfBatchSnapshot.MaxBytes + 1);
            await Assert.ThrowsAsync<InvalidDataException>(() => PdfBatchSnapshot.CreateAsync(source));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void History_UndoRedoAndBranchPreserveCommands()
    {
        var batch = new ShapeBatch();
        batch.Undo(); batch.Redo();
        batch.Add(A); batch.Add(B); batch.Undo();
        Assert.Equal(new[] { A }, batch.Commands);
        Assert.Equal(new[] { A, B }, batch.History);
        Assert.True(batch.CanRedo);
        batch.Redo(); Assert.Equal(new[] { A, B }, batch.Commands);
        batch.Undo(); batch.Undo(); Assert.True(batch.HasUnsavedWork);
        batch.Redo(); Assert.True(batch.Add(A, () => true));
        Assert.False(batch.CanRedo);
        Assert.Equal(new[] { A, A }, batch.Commands);
    }

    [Fact]
    public void Add_RequiresConfirmationBeforeDiscardingRedo()
    {
        var batch = new ShapeBatch();
        Assert.True(batch.Add(A, () => throw new Exception("Unexpected prompt")));
        batch.Add(B); batch.Undo();
        Assert.False(batch.Add(A));
        Assert.False(batch.Add(A, () => false));
        Assert.Equal(1, batch.Position);
        Assert.Equal(new[] { A }, batch.Commands);
        Assert.Equal(new[] { A, B }, batch.History);
        Assert.True(batch.CanRedo);
        Assert.True(batch.Add(A, () => true));
        Assert.Equal(new[] { A, A }, batch.History);
        Assert.False(batch.CanRedo);
    }

    [Fact]
    public void Remove_IsUndoableByIndexEvenForEqualCommandsAndBranchesSafely()
    {
        var batch = new ShapeBatch();
        batch.Add(A); batch.Add(B); batch.Add(A);
        Assert.True(batch.RemoveAt(1));
        Assert.Equal(new[] { A, A }, batch.Commands);
        batch.Undo(); Assert.Equal(new[] { A, B, A }, batch.Commands);
        Assert.False(batch.RemoveAt(0));
        Assert.False(batch.RemoveAt(0, () => false));
        Assert.True(batch.CanRedo);
        batch.Redo(); Assert.Equal(new[] { A, A }, batch.Commands);
        batch.Undo();
        Assert.True(batch.RemoveAt(0, () => true));
        Assert.Equal(new[] { B, A }, batch.Commands);
        Assert.False(batch.CanRedo);
        batch.Undo(); Assert.Equal(new[] { A, B, A }, batch.Commands);
        batch.Redo(); Assert.Equal(new[] { B, A }, batch.Commands);
        Assert.False(batch.RemoveAt(2));
    }

    [Fact]
    public void RemoveLast_LeavesUndoAndUnsavedWorkEvenWithEmptyPackage()
    {
        var batch = new ShapeBatch(); batch.Add(A); batch.RemoveAt(0);
        Assert.Empty(batch.Commands); Assert.True(batch.CanUndo); Assert.True(batch.HasUnsavedWork);
        batch.Undo(); Assert.Equal(new[] { A }, batch.Commands);
        batch.Redo(); Assert.Empty(batch.Commands);
        batch.Undo(); batch.Undo(); Assert.True(batch.HasUnsavedWork);
        batch.Redo(); batch.Redo(); Assert.Empty(batch.Commands);
    }

    [Fact]
    public async Task SaveAfterRemoval_WritesOnlyRemainingCommands()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.Save(source); }
            var batch = new ShapeBatch(); batch.Add(A); batch.Add(B); batch.RemoveAt(0);
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 1, batch.Commands, output);
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Single(result.Pages[0].Annotations);
            Assert.Equal("/Circle", result.Pages[0].Annotations[0].Elements.GetName("/Subtype"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task BatchSave_ReopensAllShapesOnSelectedPageAndPreservesSource()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.AddPage(); pdf.Save(source); }
            var original = File.ReadAllBytes(source);
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 2, new[] { A, B }, output);
            Assert.Equal(original, File.ReadAllBytes(source));
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Empty(result.Pages[0].Annotations);
            Assert.Equal(2, result.Pages[1].Annotations.Count);
            Assert.Equal("/Square", result.Pages[1].Annotations[0].Elements.GetName("/Subtype"));
            Assert.Equal("/Circle", result.Pages[1].Annotations[1].Elements.GetName("/Subtype"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task BatchSave_InvalidLaterCommandAndExistingDestinationDoNotDamageFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.Save(source); }
            var original = File.ReadAllBytes(source); byte[] existing = [1, 2, 3]; File.WriteAllBytes(output, existing);
            var service = new PdfDocumentEditingService();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddShapeBatchCopyAsync(source, 1, new[] { A, B with { X = 1 } }, output));
            await Assert.ThrowsAsync<IOException>(() => service.AddShapeBatchCopyAsync(source, 1, new[] { A, B }, output));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddShapeBatchCopyAsync(source, 1, new[] { A }, source));
            Assert.Equal(original, File.ReadAllBytes(source)); Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void BoundedStream_EnforcesExtentIncludingSeekAndSetLength()
    {
        using var file = new MemoryStream();
        using var bounded = new BoundedWriteStream(file, 4);
        bounded.Write(new byte[4]);
        Assert.Throws<IOException>(() => bounded.WriteByte(1));
        Assert.Throws<IOException>(() => bounded.SetLength(5));
        Assert.Throws<IOException>(() => bounded.Seek(1, SeekOrigin.End));
        bounded.Position = 3;
        bounded.WriteByte(2);
        Assert.Equal(4, file.Length);
    }

    [Fact]
    public async Task CommandLimit_RejectsExcessWithoutChangingFiles()
    {
        var batch = new ShapeBatch();
        for (var i = 0; i < ShapeBatch.MaxCommands; i++) batch.Add(A);
        Assert.Throws<InvalidOperationException>(() => batch.Add(A));
        batch.Undo(); Assert.True(batch.Add(B, () => true));
        Assert.Equal(ShapeBatch.MaxCommands, batch.Position);
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.Save(source); }
            var original = File.ReadAllBytes(source);
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 1, batch.Commands, output);
            var result = File.ReadAllBytes(output);
            await Assert.ThrowsAsync<InvalidOperationException>(() => new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 1, Enumerable.Repeat(A, ShapeBatch.MaxCommands + 1), output));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(result, File.ReadAllBytes(output));
            Assert.Equal(2, Directory.GetFiles(directory).Length);
        }
        finally { Directory.Delete(directory, true); }
    }
}
