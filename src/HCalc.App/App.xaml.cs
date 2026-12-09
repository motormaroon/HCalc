using HCalc.App.Services;
using HCalc.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace HCalc.App;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// It owns the one window of the app, the icon in the tray and the way the app leaves
/// (§13).
/// </summary>
public partial class App : Application
{
    /// <summary>The app that is running; there is only ever one of them.</summary>
    private static App? _current;

    /// <summary>True when a second copy of the app wants the window to come forward.</summary>
    private static volatile bool _activationPending;

    private Window? _window;
    private MainWindow? _mainWindow;
    private DispatcherQueue? _queue;

    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        InitializeComponent();

        _current = this;
    }

    /// <summary>The folder with the settings, the session state and the recovery copies.</summary>
    public static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HCalc");

    /// <summary>The settings of the app (§14).</summary>
    public static string SettingsPath => Path.Combine(DataFolder, "settings.json");

    /// <summary>The state of the app at the last exit (§8.4).</summary>
    public static string SessionPath => Path.Combine(DataFolder, "session.json");

    /// <summary>What the update check knows: when it last asked, what it found, what was dismissed (§14).</summary>
    public static string UpdatePath => Path.Combine(DataFolder, "update.json");

    /// <summary>The copies of the tapes that could not be saved (§8.1).</summary>
    public static string RecoveryFolder => Path.Combine(DataFolder, "recovery");

    /// <summary>True while the app is leaving: the window does not hide itself any more.</summary>
    public static bool IsExiting { get; private set; }

    /// <summary>The settings as they were read at startup.</summary>
    public AppSettings Settings { get; private set; } = new();

    /// <summary>The icon in the tray (§13).</summary>
    public TrayService? Tray { get; private set; }

    /// <summary>Whether the window floats above the other windows.</summary>
    public bool IsPinned { get; set; }

    /// <summary>Opens the settings window; the window of the app takes this over.</summary>
    public Action? OpenSettings { get; set; }

    /// <summary>Pins the window or lets it go; the window of the app takes this over.</summary>
    public Action? TogglePinAction { get; set; }

    /// <summary>
    /// Invoked when the application is launched.
    /// </summary>
    /// <param name="args">Details about the launch request and process.</param>
    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        _queue = DispatcherQueue.GetForCurrentThread();

        Settings = JsonStore.Load(SettingsPath, () => new AppSettings());

        // the registry is the truth about the start with Windows
        var startWithWindows = StartupService.IsEnabled();
        if (startWithWindows != Settings.StartWithWindows)
        {
            Settings = Settings with { StartWithWindows = startWithWindows };
            JsonStore.Save(SettingsPath, Settings);
        }

        new ThemeService().Apply(Settings);

        // the icon in the tray is there as long as the app runs, also when the window
        // stays away (§13)
        Tray = new TrayService(this);
        Tray.Create();

        _mainWindow = new MainWindow(Settings);
        _window = _mainWindow;
        _mainWindow.Activate();

        // started by Windows: the window stays away when the owner wants it in the tray
        if (Settings.CloseToTray && StartedByWindows(args))
        {
            HideMainWindow();
        }

        // a second copy of the app came while this one was still starting
        if (_activationPending)
        {
            ShowMainWindow();
        }
    }

    /// <summary>
    /// True when Windows started the app. The arguments of the launch are empty in an
    /// app that is not installed as a package, so the command line of the process is the
    /// one that tells.
    /// </summary>
    private static bool StartedByWindows(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        if (args.Arguments.Contains("--startup", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Environment.GetCommandLineArgs()
            .Any(argument => string.Equals(argument, "--startup", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A second copy of the app wants the window to come forward. The call comes from a
    /// thread of its own, so the work goes to the thread of the window.
    /// </summary>
    internal static void RequestActivation()
    {
        var app = _current;
        if (app is null)
        {
            // the app is not up yet: the window comes forward as soon as it is
            _activationPending = true;
            return;
        }

        app._queue?.TryEnqueue(() => app.ShowMainWindow());
    }

    /// <summary>Shows the window and brings it to the front.</summary>
    public void ShowMainWindow()
    {
        if (_window is null)
        {
            // the window is not there yet: it comes forward as soon as it is
            _activationPending = true;
            return;
        }

        _activationPending = false;

        var appWindow = AppWindowOf(_window);
        appWindow.Show();

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            // a window that was minimized comes back as it was
            presenter.Restore();
        }

        _window.Activate();
    }

    /// <summary>Hides the window; the icon in the tray stays.</summary>
    public void HideMainWindow()
    {
        if (_window is null)
        {
            return;
        }

        AppWindowOf(_window).Hide();
    }

    /// <summary>Shows the window or hides it when it is already there.</summary>
    public void ToggleMainWindow()
    {
        if (_window is null)
        {
            return;
        }

        if (AppWindowOf(_window).IsVisible)
        {
            HideMainWindow();
        }
        else
        {
            ShowMainWindow();
        }
    }

    /// <summary>Pins the window or lets it go.</summary>
    public void TogglePin() => TogglePinAction?.Invoke();

    /// <summary>
    /// The way the app leaves: the settings and the session are written, the tray goes
    /// away and the windows close. Every other way out leads here.
    /// </summary>
    public static void ExitApp()
    {
        var app = (App)Current;
        if (app is null || IsExiting)
        {
            return;
        }

        IsExiting = true;

        // the state of the app is written before the window goes: `Window.Close()` does
        // not raise `AppWindow.Closing`, so the session would be lost on this way out
        app._mainWindow?.SaveState();

        // the window writes the session state when it closes
        app._mainWindow?.Close();

        app.Tray?.Dispose();
        app.Tray = null;

        Current.Exit();
    }

    /// <summary>The window of the app as the system knows it.</summary>
    private static AppWindow AppWindowOf(Window window)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        return AppWindow.GetFromWindowId(id);
    }
}
