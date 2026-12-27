namespace LumaPdf.Services;

internal static class BatchDiscardWarning
{
    internal static string? ForClose(bool hasCommands, string draft)
    {
        var items = new List<string>();
        if (hasCommands) items.Add("несохранённые команды пакета и история отмены/повтора");
        if (draft.Length > 0) items.Add("введённый, но не добавленный в пакет текст");
        return items.Count == 0 ? null : "При закрытии будут потеряны: " + string.Join("; ", items) + ".\n\nЗакрыть окно?";
    }

    internal static string? ForSave(bool hasRedo, string draft)
    {
        var items = new List<string>();
        if (hasRedo) items.Add("отменённые добавления, удаления и изменения не будут повторены в PDF, а история повтора будет потеряна");
        if (draft.Length > 0) items.Add("введённый, но не добавленный в пакет текст не войдёт в PDF и будет потерян при закрытии окна");
        return items.Count == 0 ? null : string.Join(";\n", items) + ".\n\nПродолжить сохранение?";
    }
}
