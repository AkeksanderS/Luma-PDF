using LumaPdf.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace LumaPdf.Services;

public sealed class PdfTextLayerService : IPdfTextLayerService
{
    public async Task<IReadOnlyList<PdfTextLine>> GetPageLinesAsync(string filePath, int pageNumber, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageNumber);

        return await Task.Run(() =>
        {
            var validatedPath = PdfInputPolicy.ValidateFile(filePath);
            using var document = PdfDocument.Open(validatedPath);
            PdfInputPolicy.ValidatePageCount(document.NumberOfPages);
            if (pageNumber > document.NumberOfPages)
                return (IReadOnlyList<PdfTextLine>)Array.Empty<PdfTextLine>();

            var page = document.GetPage(pageNumber);
            var letters = page.Letters
                .Where(letter => !string.IsNullOrEmpty(letter.Value))
                .Select(letter => new PositionedLetter(
                    letter.Value,
                    (double)letter.BoundingBox.Left,
                    (double)letter.BoundingBox.Bottom,
                    (double)letter.BoundingBox.Right,
                    (double)letter.BoundingBox.Top,
                    (double)letter.StartBaseLine.Y))
                .OrderByDescending(letter => letter.Baseline)
                .ThenBy(letter => letter.Left)
                .ToList();

            var groups = new List<List<PositionedLetter>>();
            foreach (var letter in letters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = groups.LastOrDefault();
                var baselineTolerance = Math.Max(2, (letter.Top - letter.Bottom) * 0.4);
                if (line is null || Math.Abs(line[0].Baseline - letter.Baseline) > baselineTolerance)
                {
                    groups.Add([letter]);
                    continue;
                }

                line.Add(letter);
            }

            return (IReadOnlyList<PdfTextLine>)groups
                .Select(group => CreateLine(group, (double)page.Width, (double)page.Height))
                .Where(line => !string.IsNullOrWhiteSpace(line.Text))
                .ToArray();
        }, cancellationToken);
    }

    private static PdfTextLine CreateLine(IReadOnlyList<PositionedLetter> letters, double pageWidth, double pageHeight)
    {
        var ordered = letters.OrderBy(letter => letter.Left).ToArray();
        var text = new System.Text.StringBuilder();
        var previous = (PositionedLetter?)null;
        foreach (var letter in ordered)
        {
            if (previous is { } prior && !char.IsWhiteSpace(prior.Value[^1]) && !char.IsWhiteSpace(letter.Value[0]))
            {
                var horizontalGap = letter.Left - prior.Right;
                var letterHeight = Math.Max(prior.Top - prior.Bottom, letter.Top - letter.Bottom);
                if (horizontalGap > Math.Max(1, letterHeight * 0.18))
                    text.Append(' ');
            }

            text.Append(letter.Value);
            previous = letter;
        }

        var left = ordered.Min(letter => letter.Left);
        var right = ordered.Max(letter => letter.Right);
        var top = ordered.Max(letter => letter.Top);
        var bottom = ordered.Min(letter => letter.Bottom);
        return PdfTextLine.FromPdfCoordinates(text.ToString(), left, top, right, bottom, pageWidth, pageHeight);
    }

    private sealed record PositionedLetter(string Value, double Left, double Bottom, double Right, double Top, double Baseline);
}
