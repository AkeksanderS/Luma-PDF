namespace LumaPdf.Models;

public sealed record PdfTextSelectionPosition(int PageNumber, int LineIndex, int CharacterIndex)
{
    public static int Compare(PdfTextSelectionPosition left, PdfTextSelectionPosition right)
    {
        var pageComparison = left.PageNumber.CompareTo(right.PageNumber);
        if (pageComparison != 0)
            return pageComparison;

        var lineComparison = left.LineIndex.CompareTo(right.LineIndex);
        return lineComparison != 0 ? lineComparison : left.CharacterIndex.CompareTo(right.CharacterIndex);
    }
}

public sealed record PdfTextSelection(PdfTextSelectionPosition Start, PdfTextSelectionPosition End)
{
    public PdfTextSelection Normalized => PdfTextSelectionPosition.Compare(Start, End) <= 0
        ? this
        : new PdfTextSelection(End, Start);

    public bool IsEmpty => PdfTextSelectionPosition.Compare(Start, End) == 0;

    public static string CopyText(
        IReadOnlyList<IReadOnlyList<PdfTextLine>> pages,
        PdfTextSelection selection)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(selection);

        var range = selection.Normalized;
        var selectedLines = new List<string>();

        for (var pageIndex = Math.Max(0, range.Start.PageNumber - 1);
             pageIndex < pages.Count && pageIndex < range.End.PageNumber;
             pageIndex++)
        {
            var pageNumber = pageIndex + 1;
            var lines = pages[pageIndex];
            var firstLine = pageNumber == range.Start.PageNumber ? range.Start.LineIndex : 0;
            var lastLine = pageNumber == range.End.PageNumber ? range.End.LineIndex : lines.Count - 1;

            for (var lineIndex = Math.Max(0, firstLine); lineIndex <= lastLine && lineIndex < lines.Count; lineIndex++)
            {
                var text = lines[lineIndex].Text;
                var start = pageNumber == range.Start.PageNumber && lineIndex == range.Start.LineIndex
                    ? Math.Clamp(range.Start.CharacterIndex, 0, text.Length)
                    : 0;
                var end = pageNumber == range.End.PageNumber && lineIndex == range.End.LineIndex
                    ? Math.Clamp(range.End.CharacterIndex, 0, text.Length)
                    : text.Length;

                if (end > start)
                    selectedLines.Add(text[start..end]);
            }
        }

        return string.Join(Environment.NewLine, selectedLines);
    }

    public static (int Start, int Length)? GetLineRange(PdfTextSelection selection, int pageNumber, int lineIndex, int lineLength)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var range = selection.Normalized;
        var lineStart = new PdfTextSelectionPosition(pageNumber, lineIndex, 0);
        var lineEnd = new PdfTextSelectionPosition(pageNumber, lineIndex, lineLength);

        if (PdfTextSelectionPosition.Compare(range.End, lineStart) <= 0 ||
            PdfTextSelectionPosition.Compare(range.Start, lineEnd) >= 0)
            return null;

        var start = PdfTextSelectionPosition.Compare(range.Start, lineStart) > 0
            ? Math.Clamp(range.Start.CharacterIndex, 0, lineLength)
            : 0;
        var end = PdfTextSelectionPosition.Compare(range.End, lineEnd) < 0
            ? Math.Clamp(range.End.CharacterIndex, 0, lineLength)
            : lineLength;

        return end > start ? (start, end - start) : null;
    }
}
