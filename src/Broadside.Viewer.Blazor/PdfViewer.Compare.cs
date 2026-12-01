namespace Broadside.Viewer.Blazor;

/// <content>What a <see cref="PdfCompareView"/> reaches in the viewers it hosts (#680).</content>
public sealed partial class PdfViewer
{
    /// <summary>Gets the controller, which draws a comparison's highlights over the pages, once the viewer has a document.</summary>
    internal ViewerController? Controller => _controller;
}
