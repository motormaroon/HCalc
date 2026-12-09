using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace HCalc.App;

/// <summary>
/// The entry point of the app. It is written by hand because the app has to know whether
/// it is the first copy: a second copy hands its start over to the first one and leaves
/// (Task 14).
/// </summary>
public static class Program
{
    /// <summary>The key under which the running copy of the app registers itself.</summary>
    public const string InstanceKey = "HCalc-main";

    [STAThread]
    public static void Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        var instance = AppInstance.FindOrRegisterForKey(InstanceKey);

        if (!instance.IsCurrent)
        {
            // another copy is already running: it gets the start and this copy leaves
            RedirectTo(instance);
            return;
        }

        // the copy that is already running has to hear about the new start, also when it
        // is still starting itself
        AppInstance.GetCurrent().Activated += (_, _) => App.RequestActivation();

        Application.Start(p =>
        {
            var queue = DispatcherQueue.GetForCurrentThread();
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(queue));
            _ = new App();
        });
    }

    /// <summary>
    /// Hands the start over to the copy that is already running and waits until it has
    /// taken it. The waiting happens on this copy's own thread, so it cannot leave before
    /// the other one has the window.
    /// </summary>
    private static void RedirectTo(AppInstance instance)
    {
        var done = new ManualResetEventSlim(false);

        var redirect = instance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
        redirect.Completed = (_, _) => done.Set();

        done.Wait();
    }
}
