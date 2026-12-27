using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PrintPagesTests
{
    [Fact]
    public void PrintLayer_RendersAnnotationAppearance()
    {
        const string appearance = "1 0 0 rg 0 0 100 100 re f";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Stamp /Rect [0 0 100 100] /F 4 /AP << /N 5 0 R >> >>",
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /Length {appearance.Length} >>\nstream\n{appearance}\nendstream"
        ];
        using var pdf = new MemoryStream();
        void Write(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        Write("%PDF-1.4\n"); var offsets = new List<long>();
        for (int i = 0; i < objects.Length; i++) { offsets.Add(pdf.Position); Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        long xref = pdf.Position;
        Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        pdf.Position = 0;
        var image = new PrintPages(pdf, [1], 1, false, 72, new Size(300, 300)).Layers(0, CancellationToken.None).Single().Image;
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        byte[] pixel = new byte[4];
        converted.CopyPixels(new Int32Rect(image.PixelWidth / 2, image.PixelHeight / 2, 1, 1), pixel, 4, 0);
        Assert.True(pixel[2] > 200 && pixel[1] < 40 && pixel[0] < 40, $"BGRA: {string.Join(",", pixel)}");
    }

    [Fact]
    public void RenderOptions_DefaultAnnotationSetting()
    {
        Assert.False(new PDFtoImage.RenderOptions().WithAnnotations);
        Assert.False(new PDFtoImage.RenderOptions(Dpi: 72, Width: 100, Height: 100, WithAspectRatio: false).WithAnnotations);
    }
}
