using System.Windows.Input;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// A button on the capture overlay's tool bar. Line, Rectangle and Ellipse are the editor's shape tool with the shape
/// fixed, so every mark drawn here is an ordinary editor mark.
/// </summary>
/// <param name="Shape">For the shape tool: the shape this button draws.</param>
/// <param name="Group">0 = Lightshot's tools (in Lightshot's order), 1 = Dynamic Screenshot's own, after a divider.</param>
internal sealed record OverlayToolInfo(EditorTool Tool, ShapeChoice? Shape, string Name, string Description, Key Shortcut, string IconKey, int Group)
{
    public string ToolTip => $"{Description}  ({Shortcut})";
}

/// <summary>The overlay's tool bar, top to bottom. Color and Undo follow Lightshot's group.</summary>
internal static class OverlayToolCatalog
{
    public const int LightshotGroup = 0;

    public static IReadOnlyList<OverlayToolInfo> All { get; } =
    [
        new(EditorTool.Pen, null, "Pen", "Pen", Key.P, "Icon.Pen", LightshotGroup),
        new(EditorTool.Shape, ShapeChoice.Line, "Line", "Line — hold Shift for 45°", Key.L, "Icon.Line", LightshotGroup),
        new(EditorTool.Arrow, null, "Arrow", "Arrow — hold Shift for 45°", Key.A, "Icon.Arrow", LightshotGroup),
        new(EditorTool.Shape, ShapeChoice.Rectangle, "Rectangle", "Rectangle — hold Shift for a square", Key.R, "Icon.Rectangle", LightshotGroup),
        new(EditorTool.Highlighter, null, "Marker", "Marker", Key.H, "Icon.Highlighter", LightshotGroup),
        new(EditorTool.Text, null, "Text", "Text", Key.T, "Icon.Text", LightshotGroup),
        new(EditorTool.Select, null, "Select", "Select and move what you drew", Key.V, "Icon.Select", 1),
        new(EditorTool.Shape, ShapeChoice.Ellipse, "Ellipse", "Ellipse — hold Shift for a circle", Key.O, "Icon.Ellipse", 1),
        new(EditorTool.Step, null, "Steps", "Numbered steps", Key.N, "Icon.Step", 1),
        new(EditorTool.Stamp, null, "Stickers", "Stickers: check, cross, star, heart…", Key.S, "Icon.Stamp", 1),
        new(EditorTool.Spotlight, null, "Spotlight", "Spotlight: dim everything else", Key.F, "Icon.Spotlight", 1),
        new(EditorTool.Blur, null, "Blur", "Blur or pixelate", Key.B, "Icon.Blur", 1),
        new(EditorTool.Redact, null, "Redact", "Redact", Key.D, "Icon.Redact", 1),
        new(EditorTool.Eraser, null, "Eraser", "Eraser", Key.E, "Icon.Eraser", 1),
    ];

    /// <summary>Tools hidden in Settings are left off the bar too (Select can't be hidden).</summary>
    public static bool IsShown(OverlayToolInfo info, EditorToolSet hidden) => info.Tool == EditorTool.Select || !hidden.Contains(info.Tool);

    public static OverlayToolInfo? ForKey(Key key, EditorToolSet hidden) =>
        All.FirstOrDefault(info => info.Shortcut == key && IsShown(info, hidden));

    /// <summary>The button for a tool (for the shape tool, the one for its current shape).</summary>
    public static OverlayToolInfo? For(EditorTool tool, ShapeChoice shape) => All.FirstOrDefault(info => Matches(info, tool, shape));

    public static bool Matches(OverlayToolInfo info, EditorTool tool, ShapeChoice shape) =>
        info.Tool == tool && (info.Shape is null || info.Shape == shape);
}
