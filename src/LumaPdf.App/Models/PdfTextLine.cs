namespace LumaPdf.Models;

public sealed record PdfTextLine(string Text, double Left, double Top, double Width, double Height)
{
    public static PdfTextLine FromPdfCoordinates(
        string text,
        double left,
        double top,
        double right,
        double bottom,
        double pageWidth,
        double pageHeight)
    {
        if (pageWidth <= 0 || pageHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(pageWidth), "Размеры страницы должны быть положительными.");

        return new PdfTextLine(
            text,
            left / pageWidth,
            (pageHeight - top) / pageHeight,
            (right - left) / pageWidth,
            (top - bottom) / pageHeight);
    }
}
