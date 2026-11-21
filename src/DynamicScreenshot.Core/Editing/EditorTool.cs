using System.Numerics;

namespace DynamicScreenshot.Core.Editing;

/// <summary>The editor's tools, in toolbar order.</summary>
public enum EditorTool
{
    Select,
    Crop,
    Pen,
    Highlighter,
    Arrow,
    Shape,
    Text,
    Step,
    Stamp,
    Spotlight,
    Blur,
    Redact,
    Eraser,
}

/// <summary>An immutable set of editor tools with value equality (one bit per tool).</summary>
public readonly record struct EditorToolSet
{
    private readonly uint _bits;

    private EditorToolSet(uint bits) => _bits = bits;

    public static EditorToolSet Empty => default;

    public bool IsEmpty => _bits == 0;

    public int Count => BitOperations.PopCount(_bits);

    /// <summary>The tools in the set, in toolbar order.</summary>
    public IEnumerable<EditorTool> Tools => Enum.GetValues<EditorTool>().Where(Contains);

    public static EditorToolSet Of(params IEnumerable<EditorTool> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        return tools.Aggregate(Empty, (set, tool) => set.With(tool, true));
    }

    /// <summary>Builds a set from tool names, ignoring unknown names (for tolerant settings files).</summary>
    public static EditorToolSet FromNames(IEnumerable<string?>? names) =>
        names is null
            ? Empty
            : Of(names
                .Select(name => Enum.TryParse<EditorTool>(name, ignoreCase: true, out var tool) && Enum.IsDefined(tool) ? tool : (EditorTool?)null)
                .Where(tool => tool is not null)
                .Select(tool => tool!.Value));

    public bool Contains(EditorTool tool) => (_bits & Bit(tool)) != 0;

    public EditorToolSet With(EditorTool tool, bool included) => new(included ? _bits | Bit(tool) : _bits & ~Bit(tool));

    public override string ToString() => IsEmpty ? "(none)" : string.Join(", ", Tools);

    private static uint Bit(EditorTool tool) => Enum.IsDefined(tool) ? 1u << (int)tool : 0;
}
