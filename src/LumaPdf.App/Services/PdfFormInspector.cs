using System.IO;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace LumaPdf.Services;

public sealed record PdfFormField(string Name, string Type);
internal sealed record PdfFormResult(IReadOnlyList<PdfFormField> Fields, string Status);

// Limits bound our input and traversal, not PDFsharp's internal allocations or parsing time.
internal static class PdfFormInspector
{
    internal const int MaxBytes = 32 * 1024 * 1024;
    private const int MaxNodes = 2000, MaxDepth = 32, MaxText = 1024;
    private static readonly SemaphoreSlim Slot = new(1, 1);

    internal static async Task<PdfFormResult> InspectAsync(string path, CancellationToken token)
    {
        await Slot.WaitAsync(token);
        try { return await Task.Run(() => Inspect(path, token), token); }
        finally { Slot.Release(); }
    }

    private static PdfFormResult Inspect(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        path = PdfInputPolicy.ValidateFile(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > MaxBytes)
            throw new InvalidDataException("Для просмотра форм размер PDF ограничен 32 МБ.");
        using var document = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        token.ThrowIfCancellationRequested();
        var form = document.Internals.Catalog.Elements.GetDictionary("/AcroForm");
        if (form is null) return new([], "В документе нет AcroForm полей.");
        if (form.Elements.ContainsKey("/XFA"))
            return new([], "Формы XFA не поддерживаются; поля AcroForm не показаны.");
        var roots = form.Elements.GetArray("/Fields");
        if (roots is null) throw new InvalidDataException("Некорректный список /Fields формы.");
        if (roots.Elements.Count == 0) return new([], "В документе нет AcroForm полей.");
        ValidateTree(roots, token);
        var result = new List<PdfFormField>();
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(PdfItem Item, string Name, string Type, int Flags, int Depth)>();
        if (roots.Elements.Count > MaxNodes) throw new InvalidDataException("Слишком много полей формы.");
        for (int i = roots.Elements.Count - 1; i >= 0; i--) stack.Push((roots.Elements[i], "", "", 0, 0));
        while (stack.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var (item, parentName, parentType, parentFlags, depth) = stack.Pop();
            var node = Resolve(item) as PdfDictionary ?? throw new InvalidDataException("Некорректное поле формы.");
            if (!seen.Add(node) || seen.Count > MaxNodes || depth > MaxDepth)
                throw new InvalidDataException("Слишком сложная или циклическая форма.");
            var part = node.Elements.GetString("/T");
            var name = string.IsNullOrEmpty(part) ? parentName : string.IsNullOrEmpty(parentName) ? part : parentName + "." + part;
            if (name.Length > MaxText) throw new InvalidDataException("Слишком длинное имя поля.");
            var type = node.Elements.GetName("/FT");
            if (string.IsNullOrEmpty(type)) type = parentType;
            var flags = node.Elements.ContainsKey("/Ff") ? node.Elements.GetInteger("/Ff") : parentFlags;
            var kids = node.Elements.GetArray("/Kids");
            bool hasFieldKids = false;
            if (kids is not null)
            {
                if (kids.Elements.Count + seen.Count + stack.Count > MaxNodes) throw new InvalidDataException("Слишком много полей формы.");
                for (int i = kids.Elements.Count - 1; i >= 0; i--)
                {
                    var child = Resolve(kids.Elements[i]) as PdfDictionary ?? throw new InvalidDataException("Некорректное поле формы.");
                    // A widget without its own field name/type is an appearance of this field, not a separate field.
                    if (child.Elements.GetName("/Subtype") == "/Widget" && !child.Elements.ContainsKey("/T") && !child.Elements.ContainsKey("/FT")) continue;
                    hasFieldKids = true;
                    stack.Push((kids.Elements[i], name, type, flags, depth + 1));
                }
            }
            if (!hasFieldKids && (name.Length > 0 || type.Length > 0))
                result.Add(new(name.Length == 0 ? "(без имени)" : name, TypeLabel(type, flags)));
        }
        return new(result, $"Показано полей: {result.Count}. Список и типы могут быть неточными для некорректных форм. Значения скрыты ради конфиденциальности.");
    }

    private static void ValidateTree(PdfArray roots, CancellationToken token)
    {
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(PdfItem Item, int Depth)>();
        if (roots.Elements.Count > MaxNodes) throw new InvalidDataException("Слишком много полей формы.");
        foreach (var root in roots.Elements.Items) pending.Push((root, 0));
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var (item, depth) = pending.Pop();
            var node = Resolve(item) as PdfDictionary ?? throw new InvalidDataException("Некорректное поле формы.");
            if (depth > MaxDepth || !seen.Add(node) || seen.Count > MaxNodes)
                throw new InvalidDataException("Слишком сложная или циклическая форма.");
            if (node.Elements.GetName("/Subtype") == "/Widget" && !node.Elements.ContainsKey("/T") && node.Elements.ContainsKey("/V"))
                throw new InvalidDataException("Безымянный виджет содержит /V; структура формы некорректна.");
            var kids = node.Elements.GetArray("/Kids");
            if (kids is null)
            {
                if (node.Elements.ContainsKey("/Kids")) throw new InvalidDataException("Некорректное дерево полей формы.");
                continue;
            }
            if (kids.Elements.Count > MaxNodes - seen.Count - pending.Count)
                throw new InvalidDataException("Слишком много полей формы.");
            foreach (var child in kids.Elements.Items) pending.Push((child, depth + 1));
        }
    }

    private static PdfItem? Resolve(PdfItem? item) => item is PdfReference reference ? reference.Value : item;
    private static string TypeLabel(string type, int flags) => type switch
    {
        "/Tx" => "Текст", "/Btn" when (flags & 65536) != 0 => "Кнопка",
        "/Btn" when (flags & 32768) != 0 => "Переключатель", "/Btn" => "Флажок",
        "/Ch" => "Выбор", "/Sig" => "Подпись", _ => "Неизвестный тип"
    };
}
