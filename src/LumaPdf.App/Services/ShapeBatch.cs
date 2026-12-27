namespace LumaPdf.Services;

public enum ShapeKind { Rectangle, Ellipse }

public abstract record BatchCommand;
public sealed record ShapeCommand(ShapeKind Kind, double X, double Y, double Width, double Height, PdfTextColor Color) : BatchCommand;
public sealed record TextCommand(string Text, double X, double Y, double FontSize, PdfTextColor Color) : BatchCommand;

public sealed class ShapeBatch
{
    public const int MaxCommands = 1000;
    public const int MaxHistoryOperations = 2000;
    private sealed record Operation(bool IsAdd, int Index, BatchCommand Command, BatchCommand? Previous = null);
    private readonly List<BatchCommand> _commands = [];
    private readonly List<Operation> _history = [];
    private int _position;

    public IReadOnlyList<BatchCommand> Commands => _commands.ToArray();
    // Keep undone additions visible after the active commands, as in the original UI.
    public IReadOnlyList<BatchCommand> History => _commands.Concat(_history.Skip(_position).Where(op => op.IsAdd).Select(op => op.Command)).ToArray();
    public int Position => _commands.Count;
    internal (int Additions, int Removals, int Changes) RedoCounts => (
        _history.Skip(_position).Count(op => op.IsAdd),
        _history.Skip(_position).Count(op => !op.IsAdd && op.Previous is null),
        _history.Skip(_position).Count(op => op.Previous is not null));
    public bool CanUndo => _position > 0;
    public bool CanRedo => _position < _history.Count;
    // Redo entries are also unsaved work and must not be silently discarded.
    public bool HasUnsavedWork => _history.Count > 0;

    public bool ConfirmSave(Func<bool> confirmDiscardRedo) => !CanRedo || confirmDiscardRedo();

    public bool Add(BatchCommand command, Func<bool>? confirmDiscardRedo = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_commands.Count >= MaxCommands) throw new InvalidOperationException($"В пакете допускается не более {MaxCommands} команд.");
        return Apply(new Operation(true, _commands.Count, command), confirmDiscardRedo);
    }

    public bool RemoveAt(int index, Func<bool>? confirmDiscardRedo = null)
    {
        if (index < 0 || index >= _commands.Count) return false;
        return Apply(new Operation(false, index, _commands[index]), confirmDiscardRedo);
    }

    public bool ReplaceAt(int index, BatchCommand command, Func<bool>? confirmDiscardRedo = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (index < 0 || index >= _commands.Count || Equals(_commands[index], command)) return false;
        return Apply(new Operation(false, index, command, _commands[index]), confirmDiscardRedo);
    }

    private bool Apply(Operation operation, Func<bool>? confirmDiscardRedo)
    {
        if (_position >= MaxHistoryOperations)
            throw new InvalidOperationException($"Достигнут лимит истории: {MaxHistoryOperations} действий. Отмените действие, чтобы создать новую ветвь.");
        if (CanRedo && (confirmDiscardRedo is null || !confirmDiscardRedo())) return false;
        if (CanRedo) _history.RemoveRange(_position, _history.Count - _position);
        _history.Add(operation);
        Execute(operation, forward: true);
        _position++;
        return true;
    }

    private void Execute(Operation operation, bool forward)
    {
        if (operation.Previous is not null) _commands[operation.Index] = forward ? operation.Command : operation.Previous;
        else if (operation.IsAdd == forward) _commands.Insert(operation.Index, operation.Command);
        else _commands.RemoveAt(operation.Index);
    }

    public void Undo() { if (CanUndo) Execute(_history[--_position], forward: false); }
    public void Redo() { if (CanRedo) Execute(_history[_position++], forward: true); }
}
