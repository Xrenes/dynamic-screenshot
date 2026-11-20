using System.Windows.Input;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>How a tool appears in the editor toolbar and in Settings.</summary>
/// <param name="Group">Tools in different groups are separated by a divider in the toolbar.</param>
internal sealed record ToolInfo(EditorTool Tool, string Name, string Description, Key Shortcut, string IconKey, int Group)
{
    public string ShortcutText => Shortcut.ToString();

    public string ToolTip => $"{Description}  ({ShortcutText})";
}

/// <summary>Every editor tool, in toolbar order. The toolbar and the Settings tool list are built from this.</summary>
internal static class ToolCatalog
{
    public static IReadOnlyList<ToolInfo> All { get; } =
    [
        new(EditorTool.Select, "Select", "Select and move", Key.V, "Icon.Select", 0),
        new(EditorTool.Crop, "Crop", "Crop", Key.C, "Icon.Crop", 0),
        new(EditorTool.Pen, "Pen", "Pen", Key.P, "Icon.Pen", 1),
        new(EditorTool.Highlighter, "Highlighter", "Highlighter", Key.H, "Icon.Highlighter", 1),
        new(EditorTool.Arrow, "Arrow", "Arrow", Key.A, "Icon.Arrow", 1),
        new(EditorTool.Shape, "Shapes", "Rectangle, ellipse or line", Key.R, "Icon.Shape", 1),
        new(EditorTool.Text, "Text", "Text with fonts and styles", Key.T, "Icon.Text", 1),
        new(EditorTool.Step, "Steps", "Numbered step", Key.N, "Icon.Step", 1),
        new(EditorTool.Stamp, "Stickers", "Stickers: check, cross, star, heart…", Key.S, "Icon.Stamp", 1),
        new(EditorTool.Spotlight, "Spotlight", "Spotlight: dim everything else", Key.F, "Icon.Spotlight", 2),
        new(EditorTool.Blur, "Blur", "Blur or pixelate", Key.B, "Icon.Blur", 2),
        new(EditorTool.Redact, "Redact", "Redact", Key.D, "Icon.Redact", 2),
        new(EditorTool.Eraser, "Eraser", "Eraser", Key.E, "Icon.Eraser", 2),
    ];

    public static ToolInfo Get(EditorTool tool) => All.First(info => info.Tool == tool);

    /// <summary>The tool for a shortcut key, if that tool is in the toolbar.</summary>
    public static EditorTool? ForKey(Key key, EditorToolSet hidden) =>
        All.FirstOrDefault(info => info.Shortcut == key && !hidden.Contains(info.Tool))?.Tool;
}
