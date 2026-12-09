using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using HCalc.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace HCalc.App.Services;

/// <summary>
/// The icon of HCalc in the tray (Task 14). It is there as long as the app runs, also
/// when the window is hidden. The menu of the icon holds the actions that make sense
/// without the window.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly App _app;

    private MainViewModel? _vm;
    private TaskbarIcon? _icon;
    private ToggleMenuFlyoutItem? _pinItem;

    /// <summary>Creates the service; the icon itself comes with <see cref="Create"/>.</summary>
    public TrayService(App app)
    {
        _app = app;
    }

    /// <summary>
    /// The view model of the window. It comes later than the icon: the icon is there from
    /// the first moment, the view model only when the window has loaded.
    /// </summary>
    public void Attach(MainViewModel vm) => _vm = vm;

    /// <summary>Puts the icon in the tray.</summary>
    public void Create()
    {
        if (_icon is not null)
        {
            return;
        }

        var menu = new MenuFlyout();
        menu.Items.Add(Item("Show HCalc", () => _app.ShowMainWindow()));
        _pinItem = new ToggleMenuFlyoutItem
        {
            Text = "Pin on top",
            Command = new RelayCommand(() => _app.TogglePin()),
        };
        menu.Items.Add(_pinItem);
        menu.Items.Add(Item("New tape", () => _vm?.KeyCommand.Execute("C")));
        menu.Items.Add(Item("Settings…", () => _app.OpenSettings?.Invoke()));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Quit", () => App.ExitApp()));

        var icon = new TaskbarIcon
        {
            ToolTipText = "HCalc",
            IconSource = new BitmapImage(new Uri(IconPath())),
            MenuActivation = PopupActivationMode.RightClick,

            // the menu of the icon is a menu of Windows itself: it also works while the
            // window of the app is hidden
            ContextMenuMode = H.NotifyIcon.ContextMenuMode.PopupMenu,
            ContextFlyout = menu,
        };

        // a click on the icon shows the window or hides it again
        icon.LeftClickCommand = new RelayCommand(() => _app.ToggleMainWindow());

        // no efficiency mode: the app is used, not only left running
        icon.ForceCreate(false);

        _icon = icon;
    }

    /// <summary>Marks the item "Pin on top" as checked or not.</summary>
    public void SetPinned(bool pinned)
    {
        if (_pinItem is not null)
        {
            _pinItem.IsChecked = pinned;
        }
    }

    /// <summary>Takes the icon out of the tray.</summary>
    public void Dispose()
    {
        _icon?.Dispose();
        _icon = null;
        _pinItem = null;
    }

    private static MenuFlyoutItem Item(string text, Action action) => new()
    {
        Text = text,
        Command = new RelayCommand(action),
    };

    /// <summary>The icon of the app; it sits next to the exe.</summary>
    private static string IconPath() => Path.Combine(AppContext.BaseDirectory, "Assets", "HCalc.ico");
}
