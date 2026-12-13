using System.IO;

namespace LumaPdf.Services;

public static class RenderBudget
{
    public const int MaxSide = 16384;
    public const long MaxPixels = 32_000_000;

    public static (int Width, int Height) Measure(double widthPoints, double heightPoints, int dpi)
    {
        if (dpi is < 1 or > 420) throw new ArgumentOutOfRangeException(nameof(dpi));
        int Side(double points)
        {
            double pixels = Math.Ceiling(points * dpi / 72d);
            if (!double.IsFinite(pixels) || pixels < 1 || pixels > MaxSide)
                throw new InvalidDataException("Недопустимый размер страницы. Попробуйте уменьшить масштаб.");
            return (int)pixels;
        }
        int w = Side(widthPoints), h = Side(heightPoints);
        if ((long)w * h > MaxPixels)
            throw new InvalidDataException("Изображение превышает 32 Мп. Уменьшите масштаб.");
        return (w, h);
    }
}
