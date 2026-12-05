namespace DynamicScreenshot.Core.Capture;

/// <summary>What the capture overlay is doing, as far as mouse and keyboard input are concerned.</summary>
public enum OverlayPhase
{
    /// <summary>No area yet: hovering windows, or dragging out a new area.</summary>
    Choosing,

    /// <summary>An area is selected: it can be adjusted, drawn on, saved, or scroll-captured.</summary>
    Selected,

    /// <summary>The scrolling capture runs; the drawing tools are paused.</summary>
    Live,
}

/// <summary>Where the mouse was pressed, relative to the selected area.</summary>
public enum SelectionSpot
{
    Outside,
    Inside,

    /// <summary>On one of the area's edges or resize handles.</summary>
    Edge,
}

public enum PressAction
{
    /// <summary>Nothing happens (keeps the selected area safe from a stray click).</summary>
    Ignore,

    /// <summary>A click picks the window under the mouse; a drag draws a new area.</summary>
    NewSelection,
    MoveSelection,
    ResizeSelection,

    /// <summary>The active drawing tool gets the press.</summary>
    Draw,

    /// <summary>The text being typed is finished; the press does nothing else.</summary>
    FinishText,
}

public enum EscapeAction
{
    CancelText,

    /// <summary>The active tool is put down, so a drag moves the area again.</summary>
    DropTool,

    /// <summary>The scrolling capture stops; the area, the drawings and the tool come back.</summary>
    ReturnToSelection,

    /// <summary>Something was captured: the first Esc only asks, the second one discards.</summary>
    ArmDiscard,
    Close,
}

/// <summary>The overlay's state as the input rules see it.</summary>
/// <param name="HasCaptured">During the scrolling capture: whether anything beyond the first view was captured.</param>
/// <param name="EscapeArmed">During the scrolling capture: whether Esc was pressed a moment ago.</param>
public readonly record struct OverlayInputState(OverlayPhase Phase, bool HasTool, bool IsTyping, bool HasCaptured = false, bool EscapeArmed = false);

/// <summary>
/// Who gets each input on the capture overlay. The Lightshot-style editing (select, resize, draw, Esc) and the
/// dynamic scrolling capture (direction buttons, arrow keys, mouse wheel) share one screen; these rules keep them from colliding:
/// typing text always wins, a drawing tool owns presses inside the area (its edges still resize it), and scrolling
/// pauses the tools instead of competing with them.
/// </summary>
public static class OverlayInput
{
    public static PressAction ForPress(OverlayInputState state, SelectionSpot spot)
    {
        if (state.IsTyping)
        {
            return PressAction.FinishText;
        }

        return state.Phase switch
        {
            OverlayPhase.Choosing => PressAction.NewSelection,
            OverlayPhase.Live => PressAction.Ignore,
            _ => spot switch
            {
                SelectionSpot.Edge => PressAction.ResizeSelection,
                SelectionSpot.Inside => state.HasTool ? PressAction.Draw : PressAction.MoveSelection,
                _ => state.HasTool ? PressAction.Ignore : PressAction.NewSelection,
            },
        };
    }

    public static EscapeAction ForEscape(OverlayInputState state)
    {
        if (state.IsTyping)
        {
            return EscapeAction.CancelText;
        }

        if (state.Phase == OverlayPhase.Live)
        {
            if (!state.HasCaptured)
            {
                return EscapeAction.ReturnToSelection;
            }

            return state.EscapeArmed ? EscapeAction.Close : EscapeAction.ArmDiscard;
        }

        return state.Phase == OverlayPhase.Selected && state.HasTool ? EscapeAction.DropTool : EscapeAction.Close;
    }

    /// <summary>Whether a direction button or arrow key starts the scrolling capture (a drawing tool pauses meanwhile).</summary>
    public static bool StartsScroll(OverlayInputState state) => state.Phase == OverlayPhase.Selected && !state.IsTyping;

    /// <summary>Whether single-letter tool shortcuts (P, A, T…) pick tools; while typing they are just letters.</summary>
    public static bool AcceptsToolShortcuts(OverlayInputState state) => state.Phase == OverlayPhase.Selected && !state.IsTyping;

    /// <summary>The drawing tools are paused (hidden, not lost) while the scrolling capture runs.</summary>
    public static bool ToolsPaused(OverlayInputState state) => state.Phase == OverlayPhase.Live;
}
