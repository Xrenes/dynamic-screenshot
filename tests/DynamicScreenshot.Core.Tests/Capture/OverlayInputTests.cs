using DynamicScreenshot.Core.Capture;

namespace DynamicScreenshot.Core.Tests.Capture;

/// <summary>
/// The input rules that keep the Lightshot-style editing and the dynamic scrolling capture from fighting over the same
/// mouse and keyboard input.
/// </summary>
public sealed class OverlayInputTests
{
    private static readonly OverlayInputState Choosing = new(OverlayPhase.Choosing, HasTool: false, IsTyping: false);
    private static readonly OverlayInputState Selected = new(OverlayPhase.Selected, HasTool: false, IsTyping: false);
    private static readonly OverlayInputState Drawing = Selected with { HasTool = true };
    private static readonly OverlayInputState Typing = Drawing with { IsTyping = true };
    private static readonly OverlayInputState Live = new(OverlayPhase.Live, HasTool: false, IsTyping: false);

    [Theory]
    [InlineData(SelectionSpot.Inside, PressAction.MoveSelection)]
    [InlineData(SelectionSpot.Edge, PressAction.ResizeSelection)]
    [InlineData(SelectionSpot.Outside, PressAction.NewSelection)]
    public void Press_WithoutATool_AdjustsTheArea(SelectionSpot spot, PressAction expected) =>
        Assert.Equal(expected, OverlayInput.ForPress(Selected, spot));

    [Theory]
    [InlineData(SelectionSpot.Inside, PressAction.Draw)]
    [InlineData(SelectionSpot.Edge, PressAction.ResizeSelection)]
    [InlineData(SelectionSpot.Outside, PressAction.Ignore)]
    public void Press_WithATool_DrawsInsideAndNeverLosesTheArea(SelectionSpot spot, PressAction expected) =>
        Assert.Equal(expected, OverlayInput.ForPress(Drawing, spot));

    [Theory]
    [InlineData(SelectionSpot.Inside)]
    [InlineData(SelectionSpot.Edge)]
    [InlineData(SelectionSpot.Outside)]
    public void Press_WhileTyping_OnlyFinishesTheText(SelectionSpot spot) =>
        Assert.Equal(PressAction.FinishText, OverlayInput.ForPress(Typing, spot));

    [Fact]
    public void Press_BeforeAnAreaIsChosen_StartsOne() =>
        Assert.Equal(PressAction.NewSelection, OverlayInput.ForPress(Choosing, SelectionSpot.Outside));

    [Theory]
    [InlineData(SelectionSpot.Inside)]
    [InlineData(SelectionSpot.Outside)]
    public void Press_DuringTheScrollingCapture_IsIgnored(SelectionSpot spot) =>
        Assert.Equal(PressAction.Ignore, OverlayInput.ForPress(Live with { HasTool = true }, spot));

    [Fact]
    public void Escape_WhileTyping_CancelsTheTextOnly() =>
        Assert.Equal(EscapeAction.CancelText, OverlayInput.ForEscape(Typing));

    [Fact]
    public void Escape_WithATool_PutsTheToolDownFirst() =>
        Assert.Equal(EscapeAction.DropTool, OverlayInput.ForEscape(Drawing));

    [Fact]
    public void Escape_WithoutATool_Closes()
    {
        Assert.Equal(EscapeAction.Close, OverlayInput.ForEscape(Selected));
        Assert.Equal(EscapeAction.Close, OverlayInput.ForEscape(Choosing));
    }

    [Fact]
    public void Escape_DuringTheScrollingCapture_GoesBackToTheArea_WhenNothingWasCaptured() =>
        Assert.Equal(EscapeAction.ReturnToSelection, OverlayInput.ForEscape(Live with { HasTool = true }));

    [Fact]
    public void Escape_DuringTheScrollingCapture_AsksBeforeDiscardingWhatWasCaptured()
    {
        var captured = Live with { HasCaptured = true };

        Assert.Equal(EscapeAction.ArmDiscard, OverlayInput.ForEscape(captured));
        Assert.Equal(EscapeAction.Close, OverlayInput.ForEscape(captured with { EscapeArmed = true }));
    }

    [Fact]
    public void ScrollInput_StartsTheCapture_WithOrWithoutATool()
    {
        Assert.True(OverlayInput.StartsScroll(Selected));
        Assert.True(OverlayInput.StartsScroll(Drawing)); // the tool pauses while scrolling and comes back after
    }

    [Fact]
    public void ScrollInput_DoesNothing_WhileTypingOrBeforeAnAreaIsChosen()
    {
        Assert.False(OverlayInput.StartsScroll(Typing));
        Assert.False(OverlayInput.StartsScroll(Choosing));
        Assert.False(OverlayInput.StartsScroll(Live)); // already capturing: the input steers it instead
    }

    [Fact]
    public void ToolShortcuts_WorkOnTheAreaButNotWhileTyping()
    {
        Assert.True(OverlayInput.AcceptsToolShortcuts(Selected));
        Assert.True(OverlayInput.AcceptsToolShortcuts(Drawing));
        Assert.False(OverlayInput.AcceptsToolShortcuts(Typing));
        Assert.False(OverlayInput.AcceptsToolShortcuts(Choosing));
        Assert.False(OverlayInput.AcceptsToolShortcuts(Live));
    }

    [Fact]
    public void ToolsArePaused_OnlyWhileScrolling()
    {
        Assert.True(OverlayInput.ToolsPaused(Live));
        Assert.False(OverlayInput.ToolsPaused(Drawing));
        Assert.False(OverlayInput.ToolsPaused(Choosing));
    }
}
