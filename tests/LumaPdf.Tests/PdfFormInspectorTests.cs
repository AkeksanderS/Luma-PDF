using System.IO;
using System.Text;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfFormInspectorTests
{
    [Fact]
    public async Task ReadsActualAcroFormWithoutChangingFile()
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R 6 0 R] >>",
            "<< /FT /Tx /T (person) /V (Alice) >>", "<< /FT /Btn /T (accept) /V /Yes >>");
        try
        {
            var original = File.ReadAllBytes(path);
            var result = await PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken);
            Assert.Collection(result.Fields,
                f => { Assert.Equal("person", f.Name); Assert.Equal("Текст", f.Type); },
                f => { Assert.Equal("accept", f.Name); Assert.Equal("Флажок", f.Type); });
            Assert.Contains("скрыты ради конфиденциальности", result.Status);
            Assert.Null(typeof(PdfFormField).GetProperty("Value"));
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("<< /FT /Tx /T (parent) /V (secret) /Ff 8192 /Kids [6 0 R] >>", "<< /T (child) /Ff 0 /Parent 5 0 R >>")]
    [InlineData("<< /FT /Tx /T (parent) /V (secret) /Kids [6 0 R] >>", "<< /T (child) /FT /Btn /Ff 8192 /Parent 5 0 R >>")]
    [InlineData("<< /FT /Tx /T (parent) /V (secret) /Kids [6 0 R] >>", "<< /Subtype /Widget /Ff 8192 /Parent 5 0 R >>")]
    public async Task ConflictingInheritedPasswordFlagsNeverExposeValue(string parent, string child)
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>", parent, child);
        try
        {
            var field = Assert.Single((await PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken)).Fields);
            Assert.Equal("parent", field.Name.Split('.')[0]);
            Assert.Null(typeof(PdfFormField).GetProperty("Value"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task OrdinaryWidgetDoesNotProduceDuplicateField()
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>",
            "<< /FT /Tx /T (field) /V (value) /Kids [6 0 R] >>", "<< /Subtype /Widget /Parent 5 0 R >>");
        try
        {
            var field = Assert.Single((await PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken)).Fields);
            Assert.Equal("field", field.Name);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("<< >>")]
    [InlineData("<< /Fields 42 >>")]
    [InlineData("<< /Fields null >>")]
    public async Task InvalidFieldsIsRejected(string form)
    {
        var path = WritePdf("/AcroForm 4 0 R", form, "<< >>", "<< >>");
        try
        {
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken));
            Assert.Contains("/Fields", error.Message);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("<< /Subtype /Widget /V (private) >>")]
    [InlineData("<< /Subtype /Widget /FT /Tx /V (private) >>")]
    public async Task NamelessWidgetWithValueIsRejected(string widget)
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>",
            "<< /FT /Tx /T (field) /Kids [6 0 R] >>", widget);
        try
        {
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken));
            Assert.Contains("Безымянный виджет", error.Message);
            Assert.Contains("/V", error.Message);
            using var tab = new PdfTabViewModel(new PdfDocumentInfo(path, 0), null!, null!);
            await tab.LoadFormCommand.ExecuteAsync(null);
            Assert.Empty(tab.FormFields);
            Assert.Contains("безымянный виджет с /V", tab.FormStatus);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task WidgetClassificationDoesNotClaimAccuracyForMalformedForms()
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>",
            "<< /FT /Tx /T (parent) /Kids [6 0 R] >>", "<< /Subtype /Widget /Kids [] >>");
        try
        {
            var result = await PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken);
            Assert.Contains("могут быть неточными", result.Status);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("<< /Subtype /Widget /Kids [6 0 R] >>")]
    [InlineData("<< /Subtype /Widget /Kids [5 0 R] >>")]
    public async Task CyclesThroughOtherwiseSkippedWidgetsAreRejected(string widget)
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>",
            "<< /FT /Tx /T (field) /Kids [6 0 R] >>", widget);
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task EmptyAndXfaFormsAreReported()
    {
        var empty = WritePdf("", "<< >>", "<< >>", "<< >>");
        var xfa = WritePdf("/AcroForm 4 0 R", "<< /Fields [] /XFA (data) >>", "<< >>", "<< >>");
        try
        {
            Assert.Empty((await PdfFormInspector.InspectAsync(empty, TestContext.Current.CancellationToken)).Fields);
            var result = await PdfFormInspector.InspectAsync(xfa, TestContext.Current.CancellationToken);
            Assert.Empty(result.Fields);
            Assert.Contains("XFA", result.Status);
        }
        finally { File.Delete(empty); File.Delete(xfa); }
    }

    [Fact]
    public async Task PasswordProtectedPdfIsReportedWithoutChangingFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            using (var document = new PdfSharp.Pdf.PdfDocument())
            {
                document.AddPage();
                document.SecuritySettings.UserPassword = "test-password";
                document.Save(path);
            }
            var original = File.ReadAllBytes(path);
            using var tab = new PdfTabViewModel(new PdfDocumentInfo(path, 0), null!, null!);
            await tab.LoadFormCommand.ExecuteAsync(null);
            Assert.Empty(tab.FormFields);
            Assert.Contains("зашифрован", tab.FormStatus);
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task NestedFieldsInheritTypeValueAndHidePasswords()
    {
        var path = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>",
            "<< /FT /Tx /T (parent) /V (secret) /Ff 8192 /Kids [6 0 R] >>", "<< /T (child) /Parent 5 0 R >>");
        try
        {
            var field = Assert.Single((await PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken)).Fields);
            Assert.Equal("parent.child", field.Name);
            Assert.Equal("Текст", field.Type);
            Assert.Null(typeof(PdfFormField).GetProperty("Value"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task CyclesAndOversizedInputsAreRejected()
    {
        var cycle = WritePdf("/AcroForm 4 0 R", "<< /Fields [5 0 R] >>",
            "<< /T (loop) /Kids [5 0 R] >>", "<< >>");
        var large = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => PdfFormInspector.InspectAsync(cycle, TestContext.Current.CancellationToken));
            using (var file = new FileStream(large, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write("%PDF-1.4\n"u8);
                file.SetLength(PdfFormInspector.MaxBytes + 1L);
            }
            await Assert.ThrowsAsync<InvalidDataException>(() => PdfFormInspector.InspectAsync(large, TestContext.Current.CancellationToken));
        }
        finally { File.Delete(cycle); File.Delete(large); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("%PDF-1.7\ninvalid")]
    public async Task InvalidInputIsRejected(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        File.WriteAllText(path, content);
        try { await Assert.ThrowsAnyAsync<Exception>(() => PdfFormInspector.InspectAsync(path, TestContext.Current.CancellationToken)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ClosingTabCancelsAndDiscardsLateResult()
    {
        var pending = new TaskCompletionSource<PdfFormResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        using var tab = new PdfTabViewModel(new PdfDocumentInfo("unused.pdf", 0), null!, null!);
        tab.InspectFormAsync = (_, token) => { observed = token; return pending.Task; };
        var load = tab.LoadFormCommand.ExecuteAsync(null);
        Assert.True(tab.IsFormLoading);
        tab.Dispose();
        Assert.True(observed.IsCancellationRequested);
        pending.SetResult(new([new("secret", "Текст")], "готово"));
        await load;
        Assert.Empty(tab.FormFields);
        Assert.NotEqual("готово", tab.FormStatus);
    }

    [Fact]
    public async Task ResultsRemainOnTheirOwningTabAfterSwitch()
    {
        var pending = new TaskCompletionSource<PdfFormResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var first = new PdfTabViewModel(new PdfDocumentInfo("first.pdf", 0), null!, null!);
        using var second = new PdfTabViewModel(new PdfDocumentInfo("second.pdf", 0), null!, null!);
        using var owner = new MainViewModel(null!);
        owner.Documents.Add(first); owner.Documents.Add(second); owner.SelectedTab = first;
        first.InspectFormAsync = (_, _) => pending.Task;
        var load = first.LoadFormCommand.ExecuteAsync(null);
        owner.SelectedTab = second;
        pending.SetResult(new([new("first", "Текст")], "готово"));
        await load;
        Assert.Empty(second.FormFields);
        Assert.Equal("first", Assert.Single(first.FormFields).Name);
    }

    private static string WritePdf(string catalogExtra, string form, string first, string second)
    {
        string[] objects = [ $"<< /Type /Catalog /Pages 2 0 R {catalogExtra} >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>", form, first, second ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++) { offsets.Add(pdf.Length); pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
        return path;
    }
}
