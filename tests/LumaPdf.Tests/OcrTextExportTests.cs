using System.IO;
using System.Text;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class OcrTextExportTests
{
    [Fact]
    public void Save_WritesUtf8ToNewFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var output = Path.Combine(directory, "ocr.txt");
            OcrTextExport.Save(output, Path.Combine(directory, "source.pdf"), "Привет\n世界");
            Assert.Equal(Encoding.UTF8.GetBytes("Привет\n世界"), File.ReadAllBytes(output));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Save_RejectsExistingFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var output = Path.Combine(directory, "ocr.txt");
            File.WriteAllText(output, "old");
            Assert.Throws<IOException>(() => OcrTextExport.Save(output, Path.Combine(directory, "source.pdf"), "new"));
            Assert.Equal("old", File.ReadAllText(output));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Save_RejectsSymlinkToSource()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "source.pdf");
            var alias = Path.Combine(directory, "alias.txt");
            File.WriteAllText(source, "original");
            try { File.CreateSymbolicLink(alias, source); }
            catch (UnauthorizedAccessException) { Assert.Skip("Creating symbolic links requires Windows Developer Mode or elevated privileges."); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) == 1314) { Assert.Skip("Creating symbolic links requires Windows Developer Mode or elevated privileges."); }
            Assert.Throws<IOException>(() => OcrTextExport.Save(alias, source, "new"));
            Assert.Equal("original", File.ReadAllText(source));
            Assert.Equal("original", File.ReadAllText(alias));
            Assert.Equal(2, Directory.GetFiles(directory).Length);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Save_RejectsSourceAndNonTextDestinations()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "source.txt");
            File.WriteAllText(source, "original");
            Assert.Throws<IOException>(() => OcrTextExport.Save(source, source, "new"));
            Assert.Throws<IOException>(() => OcrTextExport.Save(Path.Combine(directory, "other.pdf"), source, "new"));
            Assert.Equal("original", File.ReadAllText(source));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }
}
