namespace Broadside.Viewer.WinForms.Tests;

/// <summary>
/// The Windows Forms shell's framework-free files are the WPF shell's (#676): the same code in another namespace, so a fix made to one
/// shell's controller must be made to the other's, and this test says so until it is. Comments may differ (they name the framework).
/// </summary>
public sealed class SharedSourceTests
{
    public static TheoryData<string> SharedFiles =>
    [
        "ViewerController.cs",
        "ViewerFrame.cs",
        "IViewerHost.cs",
        "TileImageSurface.cs",
        "PdfViewState.cs",
        "ReadingOrder.cs",
        "FileFlows.cs",
        "SidebarPanels.Core.cs",
    ];

    [Theory]
    [MemberData(nameof(SharedFiles))]
    public void The_shared_file_is_the_WPF_shells_code(string file)
    {
        string root = RepositoryRoot();
        string[] wpf = Code(Path.Combine(root, "src", "Broadside.Viewer.Wpf", file));
        string[] winForms = Code(Path.Combine(root, "src", "Broadside.Viewer.WinForms", file));
        Assert.Equal(wpf, winForms);
    }

    // The file's code lines: no comments, no blank lines, and neither the namespace nor the side panels' element alias.
    private static string[] Code(string path) =>
    [
        .. File.ReadLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal))
            .Where(line => !line.StartsWith("namespace Broadside.Viewer.", StringComparison.Ordinal))
            .Where(line => !line.StartsWith("using UiElement = ", StringComparison.Ordinal)),
    ];

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Broadside.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("The repository root (Broadside.slnx) was not found above " + AppContext.BaseDirectory);
    }
}
