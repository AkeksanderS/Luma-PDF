namespace LumaPdf.Views;

// Owned by the OCR window's dispatcher; only a successful attempt replaces the result language.
internal sealed class OcrResultState
{
    private string? _language;
    private bool _previous;

    internal string Label => _language is null ? "Результата распознавания пока нет." :
        $"{(_previous ? "Предыдущий результат" : "Текущий результат")} · язык: {_language}";

    internal void Start() => _previous = _language is not null;

    internal void Succeed(string language)
    {
        _language = language;
        _previous = false;
    }
}
