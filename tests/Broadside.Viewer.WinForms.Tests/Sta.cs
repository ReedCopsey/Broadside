using System.Runtime.ExceptionServices;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>Runs a test body on a fresh STA thread with a Windows Forms message loop, as a Windows Forms application's UI thread runs the view.</summary>
internal static class Sta
{
    public static void Run(Func<Task> body)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            var context = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
            using var loop = new ApplicationContext();
            context.Post(
                async _ =>
                {
                    try
                    {
                        await body();
                    }
#pragma warning disable CA1031 // rethrown on the test's thread
                    catch (Exception exception)
#pragma warning restore CA1031
                    {
                        failure = ExceptionDispatchInfo.Capture(exception);
                    }
                    finally
                    {
                        loop.ExitThread();
                    }
                },
                null);
            Application.Run(loop);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromMinutes(3)))
        {
            Assert.Fail("The STA test body did not finish within three minutes.");
        }

        failure?.Throw();
    }

    /// <summary>Lets the message loop run what is queued (continuations, paints) once.</summary>
    public static async Task YieldAsync() => await Task.Yield();
}
