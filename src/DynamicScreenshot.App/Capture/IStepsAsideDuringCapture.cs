namespace DynamicScreenshot.App.Capture;

/// <summary>
/// A window of this app (an editor, Settings) that hides while a capture runs, so the frozen screen shows the apps
/// behind it: the user selects, and the scrolling capture scrolls, those apps rather than this window. It comes back
/// when the capture ends.
/// </summary>
internal interface IStepsAsideDuringCapture
{
}
