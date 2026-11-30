namespace Broadside.Viewer.Maui;

/// <content>What a <see cref="PdfCompareView"/> reaches in the views it hosts (#680).</content>
public sealed partial class PdfView
{
    /// <summary>Gets the controller, which draws a comparison's highlights over the pages.</summary>
    internal ViewerController Controller => _controller;
}
