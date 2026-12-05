using System.Collections.Immutable;

namespace DynamicScreenshot.Core.Editing;

/// <summary>Immutable undo/redo history of immutable states. Every operation returns a new history.</summary>
public sealed class History<T>
{
    private readonly ImmutableList<T> _undo;
    private readonly ImmutableList<T> _redo;

    private History(T present, ImmutableList<T> undo, ImmutableList<T> redo, int capacity)
    {
        Present = present;
        _undo = undo;
        _redo = redo;
        Capacity = capacity;
    }

    public T Present { get; }

    public int Capacity { get; }

    public bool CanUndo => !_undo.IsEmpty;

    public bool CanRedo => !_redo.IsEmpty;

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    public static History<T> Start(T initial, int capacity = 100)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        return new History<T>(initial, ImmutableList<T>.Empty, ImmutableList<T>.Empty, capacity);
    }

    /// <summary>Records a new present state; the redo stack is discarded.</summary>
    public History<T> Push(T state)
    {
        var undo = _undo.Add(Present);
        if (undo.Count > Capacity)
        {
            undo = undo.RemoveAt(0);
        }

        return new History<T>(state, undo, ImmutableList<T>.Empty, Capacity);
    }

    /// <summary>
    /// Changes the present state without a new undo step, so a run of small changes (a few mouse-wheel turns) is undone
    /// in one go. The redo stack is discarded, as with <see cref="Push"/>.
    /// </summary>
    public History<T> ReplacePresent(T state) => new(state, _undo, ImmutableList<T>.Empty, Capacity);

    public History<T> Undo() =>
        CanUndo ? new History<T>(_undo[^1], _undo.RemoveAt(_undo.Count - 1), _redo.Add(Present), Capacity) : this;

    public History<T> Redo() =>
        CanRedo ? new History<T>(_redo[^1], _undo.Add(Present), _redo.RemoveAt(_redo.Count - 1), Capacity) : this;
}
