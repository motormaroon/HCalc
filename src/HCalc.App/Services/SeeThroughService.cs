using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace HCalc.App.Services;

/// <summary>
/// "See-through" window: when the window is pinned and loses focus it fades to a set
/// opacity, so it can be pinned on top of other work without getting in the way.
/// Implemented with <c>WS_EX_LAYERED</c> + <c>SetLayeredWindowAttributes</c>.
/// </summary>
public sealed class SeeThroughService : IDisposable
{
    private const int GwlExStyle = -20;
    private const int WsExLayered = 0x00080000;
    private const uint LwaAlpha = 0x00000002;

    private readonly WindowService _ws;
    private readonly DispatcherQueueTimer _timer;

    private bool _isActive;
    private bool _cursorOverWindow;
    private bool _faded;
    private bool _layeredApplied;
    private byte _opacityPercent = 70;

    public SeeThroughService(WindowService ws)
    {
        _ws = ws;

        _timer = ws.Window.DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(150);
        _timer.IsRepeating = true;
        _timer.Tick += OnTimerTick;

        _ws.Window.Activated += OnWindowActivated;
        _ws.PinChanged += OnPinChanged;
    }

    /// <summary>Whether see-through is allowed at all (the setting from §12).</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
            {
                return;
            }

            _enabled = value;

            // switching it off while the window is faded has to un-fade it right away
            Update();
        }
    }

    private bool _enabled = true;

    /// <summary>Fade opacity in percent, clamped to 30–90.</summary>
    public byte OpacityPercent
    {
        get => _opacityPercent;
        set
        {
            _opacityPercent = (byte)Math.Clamp(value, (byte)30, (byte)90);
            if (_faded)
            {
                Update();
            }
        }
    }

    /// <summary>False once the feature has been switched off for this session after a failure.</summary>
    public bool IsSupported { get; private set; } = true;

    /// <summary>True while the window is actually faded.</summary>
    public bool IsFaded => _faded;

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        _isActive = args.WindowActivationState != WindowActivationState.Deactivated;

        if (_isActive)
        {
            _timer.Stop();
            _cursorOverWindow = false;
        }
        else if (_ws.IsPinned)
        {
            _timer.Start();
        }

        Update();
    }

    private void OnPinChanged(object? sender, EventArgs args)
    {
        if (!_ws.IsPinned)
        {
            _timer.Stop();
            _cursorOverWindow = false;
        }
        else if (!_isActive)
        {
            _timer.Start();
        }

        Update();
    }

    private void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        _cursorOverWindow = IsCursorOverWindow();
        Update();
    }

    /// <summary>Applies the current state: fade only when pinned, enabled, unfocused and not hovered.</summary>
    private void Update()
    {
        var shouldFade = _ws.IsPinned && Enabled && !_isActive && !_cursorOverWindow;
        if (shouldFade == _faded)
        {
            return;
        }

        if (shouldFade)
        {
            var alpha = (byte)Math.Round(255.0 * _opacityPercent / 100.0);
            if (ApplyOpacity(alpha))
            {
                _faded = true;
            }
        }
        else
        {
            _faded = false;
            RemoveLayeredStyle();
        }
    }

    private bool ApplyOpacity(byte alpha)
    {
        var hwnd = _ws.Hwnd;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (!_layeredApplied)
        {
            var current = GetWindowLongPtr(hwnd, GwlExStyle);
            if (current == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
            {
                Debug.WriteLine("HCalc: GetWindowLongPtr failed — see-through disabled for this session.");
                Enabled = false;
                IsSupported = false;
                return false;
            }

            var previous = SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(current.ToInt64() | WsExLayered));
            if (previous == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
            {
                Debug.WriteLine("HCalc: SetWindowLongPtr(WS_EX_LAYERED) failed — see-through disabled for this session.");
                Enabled = false;
                IsSupported = false;
                return false;
            }

            _layeredApplied = true;
        }

        if (!SetLayeredWindowAttributes(hwnd, 0, alpha, LwaAlpha))
        {
            Debug.WriteLine("HCalc: SetLayeredWindowAttributes failed — see-through disabled for this session.");
            RemoveLayeredStyle();
            Enabled = false;
            IsSupported = false;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Removes WS_EX_LAYERED again. Only that bit is cleared: the rest of the extended
    /// style belongs to the system and to the presenter (WS_EX_TOPMOST when the window is
    /// pinned), so restoring a snapshot taken when the fade started would silently undo
    /// an unpin.
    /// </summary>
    private void RemoveLayeredStyle()
    {
        if (!_layeredApplied)
        {
            return;
        }

        _layeredApplied = false;

        var current = GetWindowLongPtr(_ws.Hwnd, GwlExStyle);
        if (current == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
        {
            Debug.WriteLine("HCalc: GetWindowLongPtr failed while restoring the extended style.");
            return;
        }

        SetWindowLongPtr(_ws.Hwnd, GwlExStyle, new IntPtr(current.ToInt64() & ~WsExLayered));
    }

    /// <summary>
    /// True when the cursor is over the window. Uses the window rect rather than XAML pointer
    /// events, because the title bar raises none.
    /// </summary>
    private bool IsCursorOverWindow()
    {
        if (!GetCursorPos(out var point))
        {
            return false;
        }

        if (!GetWindowRect(_ws.Hwnd, out var rect))
        {
            return false;
        }

        return point.X >= rect.Left && point.X < rect.Right
            && point.Y >= rect.Top && point.Y < rect.Bottom;
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _ws.Window.Activated -= OnWindowActivated;
        _ws.PinChanged -= OnPinChanged;
        RemoveLayeredStyle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
}
