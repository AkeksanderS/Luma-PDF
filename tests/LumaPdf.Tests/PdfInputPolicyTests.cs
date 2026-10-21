using System.IO;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfInputPolicyTests
{
    [Fact]
    public void ValidateFile_AcceptsPdfHeaderWithinFirstKilobyte()
    {
        var path = CreateTempFile("document.pdf", [0, 0, 0, 0, (byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'7']);
        try
        {
            Assert.Equal(Path.GetFullPath(path), PdfInputPolicy.ValidateFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("document.txt")]
    [InlineData("document.exe")]
    public void ValidateFile_RejectsNonPdfExtension(string fileName)
    {
        var path = CreateTempFile(fileName, "%PDF-1.7"u8.ToArray());
        try
        {
            Assert.Throws<InvalidDataException>(() => PdfInputPolicy.ValidateFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ValidateFile_RejectsFileWithoutPdfHeader()
    {
        var path = CreateTempFile("document.pdf", "not a PDF"u8.ToArray());
        try
        {
            Assert.Throws<InvalidDataException>(() => PdfInputPolicy.ValidateFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ValidatePageCount_RejectsCountsOutsideSafeRange()
    {
        Assert.Throws<InvalidDataException>(() => PdfInputPolicy.ValidatePageCount(0));
        Assert.Throws<InvalidDataException>(() => PdfInputPolicy.ValidatePageCount(PdfInputPolicy.MaxPageCount + 1));
    }

    private static string CreateTempFile(string fileName, byte[] contents)
    {
        var path = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}-{fileName}");
        File.WriteAllBytes(path, contents);
        return path;
    }
}
