namespace Broadside.Viewer.WinForms.ElementHost.Sample;

/// <summary>Starts the sample: <c>Broadside.Viewer.WinForms.ElementHost.Sample.exe [file.pdf]</c> opens the file, or the first sample document.</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var form = new MainForm(args.Length > 0 ? args[0] : null);
        Application.Run(form);
    }
}
