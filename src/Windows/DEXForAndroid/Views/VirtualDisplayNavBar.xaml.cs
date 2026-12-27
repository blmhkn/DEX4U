using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using DEXForAndroid.Services;

namespace DEXForAndroid.Views;

public sealed record RecentDisplayApp(string Component, string Label);

public partial class VirtualDisplayNavBar : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int VK_LBUTTON = 0x01;

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    private const uint GW_HWNDPREV = 3;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOPMOST = 0x00000008;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);

    private const byte VK_MENU = 0x12;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_LWIN = 0x5B;
    private const byte VK_F = 0x46;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private readonly ObservableCollection<RecentDisplayApp> _recents = [];
    private readonly Action _onBack;
    private readonly Action _onHome;
    private readonly Func<bool> _onRecentsFallback;
    private readonly Action<string> _onOpenRecent;
    private readonly Action<string> _onHideRecent;
    private readonly Action _onHideAll;
    private readonly Action<string> _onKillRecent;
    private readonly Action _onKillAll;
    private readonly string _shortcutMod;
    private readonly Func<int?>? _getMainScrcpyPid;
    private Func<bool>? _onToggleBottomBar;
    private readonly DispatcherTimer _watchdogTimer;
    private readonly WinEventDelegate _winEventProc;

    private IntPtr _selfHwnd;
    private IntPtr _scrcpyHwnd;
    private uint _scrcpyPid;
    private IntPtr _locationHook;
    private IntPtr _moveHook;
    private IntPtr _fgHook;
    private int _lastX = int.MinValue;
    private int _lastY = int.MinValue;
    private bool _lastIsFullscreen;
    private bool _fullscreenAllowed = true;
    private bool _isDragging;
    private DateTime _popupOpenedUtc;

    private static readonly System.Windows.Media.Geometry EyeOpenGeometry =
        System.Windows.Media.Geometry.Parse("M2,12 C4.8,7.2 8.1,5 12,5 C15.9,5 19.2,7.2 22,12 C19.2,16.8 15.9,19 12,19 C8.1,19 4.8,16.8 2,12 Z M12,9 A3,3 0 1 0 12,15 A3,3 0 1 0 12,9 Z");
    private static readonly System.Windows.Media.Geometry EyeClosedGeometry =
        System.Windows.Media.Geometry.Parse("M3,3 L21,21 M10.6,10.6 A2.5,2.5 0 0 0 13.4,13.4 M9.4,5.4 A10.5,10.5 0 0 1 12,5 C15.9,5 19.2,7.2 22,12 A15.6,15.6 0 0 1 18.8,15.9 M6.2,6.2 A15.4,15.4 0 0 0 2,12 C4.8,16.8 8.1,19 12,19 A10.4,10.4 0 0 0 16.4,18");
    private static readonly System.Windows.Media.Brush EyeVisibleBrush = CreateFrozenBrush(0xF8, 0xFA, 0xFC);
    private static readonly System.Windows.Media.Brush EyeHiddenBrush = CreateFrozenBrush(0xF9, 0x73, 0x16);

    private static System.Windows.Media.Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public VirtualDisplayNavBar(
        Action onBack,
        Action onHome,
        Action<string> onOpenRecent,
        string shortcutMod = "lalt",
        Func<bool>? onRecentsFallback = null,
        Action<string>? onKillRecent = null,
        Action? onKillAll = null,
        Func<int?>? getMainScrcpyPid = null,
        Action<string>? onHideRecent = null,
        Action? onHideAll = null,
        bool hideNavButtons = false)
    {
        InitializeComponent();
        _onBack = onBack;
        _onHome = onHome;
        _onOpenRecent = onOpenRecent;
        _onHideRecent = onHideRecent ?? (_ => { });
        _onHideAll = onHideAll ?? (() => { });
        _shortcutMod = shortcutMod;
        _onRecentsFallback = onRecentsFallback ?? (() => false);
        _onKillRecent = onKillRecent ?? (_ => { });
        _onKillAll = onKillAll ?? (() => { });
        _getMainScrcpyPid = getMainScrcpyPid;
        _winEventProc = OnScrcpyWinEvent;
        RecentsList.ItemsSource = _recents;
        ApplyLocalization();
        if (hideNavButtons)
        {
            BackBtn.Visibility = Visibility.Collapsed;
            HomeBtn.Visibility = Visibility.Collapsed;
            RecentsBtn.Visibility = Visibility.Collapsed;
            ToggleBottomBarBtn.Visibility = Visibility.Visible;
            UpdateBottomBarToggleGlyph(isHidden: false);
        }

        // Low-frequency watchdog only attaches hook & checks minimize/foreground state
        _watchdogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _watchdogTimer.Tick += (_, _) =>
        {
            // Recover cleanly if SDL/Windows ever skips EVENT_SYSTEM_MOVESIZEEND on fullscreen toggle
            if (_isDragging && (GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0)
                _isDragging = false;
            EnsureHookAttached();
            SyncPosition(force: false);
        };

        Loaded += (_, _) =>
        {
            _selfHwnd = new WindowInteropHelper(this).Handle;
            EnsureHookAttached();
            SyncPosition(force: true);
            _watchdogTimer.Start();
        };

        Closed += (_, _) =>
        {
            _watchdogTimer.Stop();
            DetachHooks();
        };

        Deactivated += (_, _) =>
        {
            if (RecentsPopup.Visibility == Visibility.Visible
                && (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds > 150)
            {
                RecentsPopup.Visibility = Visibility.Collapsed;
                SyncPosition(force: true);
            }
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && RecentsPopup.Visibility == Visibility.Visible)
            {
                RecentsPopup.Visibility = Visibility.Collapsed;
                SyncPosition(force: true);
                e.Handled = true;
            }
        };
    }

    public void SetFullscreenAllowed(bool allowed)
    {
        _fullscreenAllowed = allowed;
        UpdateFullscreenButtonState();
    }

    private void UpdateFullscreenButtonState()
    {
        // Prevent entering fullscreen from the top-left button while in Pencere mode;
        // still allow exiting if already fullscreen so the user is never trapped.
        var show = _fullscreenAllowed || _lastIsFullscreen;
        FullscreenBtn.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetBottomBarToggle(Func<bool>? onToggle, bool isHidden)
    {
        _onToggleBottomBar = onToggle;
        var hasBottomBar = onToggle is not null;
        ToggleBottomBarBtn.Visibility = hasBottomBar ? Visibility.Visible : Visibility.Collapsed;
        // When bottom bar is active (DEX4U Desktop), keep ONLY Fullscreen + Hide/Show on the top bar
        var navVis = hasBottomBar ? Visibility.Collapsed : Visibility.Visible;
        BackBtn.Visibility = navVis;
        HomeBtn.Visibility = navVis;
        RecentsBtn.Visibility = navVis;
        UpdateBottomBarToggleGlyph(isHidden);
        SyncPosition(force: true);
    }

    private void UpdateBottomBarToggleGlyph(bool isHidden)
    {
        ToggleBottomBarIcon.Data = isHidden ? EyeClosedGeometry : EyeOpenGeometry;
        ToggleBottomBarIcon.Stroke = isHidden ? EyeHiddenBrush : EyeVisibleBrush;
        ToggleBottomBarBtn.ToolTip = isHidden
            ? LocalizationManager.Text("Alt çubuğu göster", "Show bottom bar")
            : LocalizationManager.Text("Alt çubuğu gizle", "Hide bottom bar");
    }

    private void OnToggleBottomBarClick(object sender, RoutedEventArgs e)
    {
        if (_onToggleBottomBar is null)
            return;
        var nowHidden = _onToggleBottomBar();
        UpdateBottomBarToggleGlyph(nowHidden);
    }

    public void UpdateRecents(IReadOnlyList<string> components)
    {
        _recents.Clear();
        foreach (var comp in components)
            _recents.Add(new RecentDisplayApp(comp, FormatFriendlyName(comp)));
        var hasItems = _recents.Count > 0;
        EmptyRecentsText.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        RecentsCountBadge.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        RecentsCountText.Text = _recents.Count.ToString();
        RecentsFooterSep.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        RecentsFooter.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyLocalization()
    {
        RecentsTitle.Text = LocalizationManager.Text("Etkinlikler", "Activities");
        EmptyRecentsText.Text = LocalizationManager.Text("Henüz açık uygulama yok", "No open apps yet");
        HideAllLabel.Text = LocalizationManager.Text("Tümünü Gizle", "Hide All");
        CloseAllLabel.Text = LocalizationManager.Text("Tümünü Sonlandır", "Close All");
        BackBtn.ToolTip = LocalizationManager.Text("Geri", "Back");
        HomeBtn.ToolTip = LocalizationManager.Text("Uygulamalar / Ana Ekran", "Apps / Home");
        RecentsBtn.ToolTip = LocalizationManager.Text("Etkinlikler", "Activities");
        FullscreenBtn.ToolTip = LocalizationManager.Text("Tam Ekran", "Fullscreen");
    }

    private void EnsureHookAttached()
    {
        var hwnd = FindScrcpyWindowHandle(out var pid);
        if (hwnd == IntPtr.Zero)
        {
            DetachHooks();
            _scrcpyHwnd = IntPtr.Zero;
            _scrcpyPid = 0;
            return;
        }

        if (hwnd == _scrcpyHwnd && pid == _scrcpyPid && _locationHook != IntPtr.Zero)
            return;

        DetachHooks();
        _scrcpyHwnd = hwnd;
        _scrcpyPid = pid;

        // OS-level instant callback directly tied to scrcpy's window moves (zero polling lag!)
        _locationHook = SetWinEventHook(
            EVENT_OBJECT_LOCATIONCHANGE,
            EVENT_OBJECT_LOCATIONCHANGE,
            IntPtr.Zero,
            _winEventProc,
            pid,
            0,
            WINEVENT_OUTOFCONTEXT);

        _moveHook = SetWinEventHook(
            EVENT_SYSTEM_MOVESIZESTART,
            EVENT_SYSTEM_MOVESIZEEND,
            IntPtr.Zero,
            _winEventProc,
            pid,
            0,
            WINEVENT_OUTOFCONTEXT);

        _fgHook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventProc,
            0,
            0,
            WINEVENT_OUTOFCONTEXT);
    }

    private void DetachHooks()
    {
        if (_locationHook != IntPtr.Zero)
        {
            UnhookWinEvent(_locationHook);
            _locationHook = IntPtr.Zero;
        }
        if (_moveHook != IntPtr.Zero)
        {
            UnhookWinEvent(_moveHook);
            _moveHook = IntPtr.Zero;
        }
        if (_fgHook != IntPtr.Zero)
        {
            UnhookWinEvent(_fgHook);
            _fgHook = IntPtr.Zero;
        }
    }

    private void OnScrcpyWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (eventType == EVENT_SYSTEM_FOREGROUND)
        {
            SyncPosition(force: true);
            return;
        }
        if (hwnd != _scrcpyHwnd || idObject != 0)
            return;

        if (eventType == EVENT_SYSTEM_MOVESIZESTART)
        {
            _isDragging = true;
            // Hide cleanly during active window drag so there is zero frame-tearing/ghosting
            if (_selfHwnd != IntPtr.Zero)
                SetWindowPos(_selfHwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE_FLAG | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
            return;
        }

        if (eventType == EVENT_SYSTEM_MOVESIZEEND)
        {
            _isDragging = false;
            SyncPosition(force: true);
            return;
        }

        if (!_isDragging && eventType == EVENT_OBJECT_LOCATIONCHANGE)
        {
            SyncPosition(force: false);
        }
    }

    private const uint SWP_NOMOVE_FLAG = 0x0002;

    private void SyncPosition(bool force)
    {
        if (_selfHwnd == IntPtr.Zero)
            return;

        if (_scrcpyHwnd == IntPtr.Zero || IsIconic(_scrcpyHwnd) || !IsWindowVisible(_scrcpyHwnd))
        {
            SetWindowPos(_selfHwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE_FLAG | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
            return;
        }

        if (_isDragging)
            return;

        if (!GetWindowRect(_scrcpyHwnd, out var rect))
            return;

        var source = PresentationSource.FromVisual(this);
        var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        var mon = MonitorFromWindow(_scrcpyHwnd, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        bool isFullscreen;
        if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
        {
            isFullscreen = rect.Left <= mi.rcMonitor.Left + 2
                && rect.Top <= mi.rcMonitor.Top + 2
                && rect.Right >= mi.rcMonitor.Right - 2
                && rect.Bottom >= mi.rcMonitor.Bottom - 2;
        }
        else
        {
            isFullscreen = rect.Left <= 2 && rect.Top <= 2
                && (rect.Right - rect.Left) >= (SystemParameters.PrimaryScreenWidth * scaleX - 4)
                && (rect.Bottom - rect.Top) >= (SystemParameters.PrimaryScreenHeight * scaleY - 4);
        }

        if (_lastIsFullscreen != isFullscreen)
        {
            _lastIsFullscreen = isFullscreen;
            // Larger, easier-to-click top-left controls in fullscreen mode
            var btnW = isFullscreen ? 38 : 28;
            var btnH = isFullscreen ? 30 : 22;
            var fsFont = isFullscreen ? 15.0 : 11.5;
            var eyeSize = isFullscreen ? 17.5 : 14.0;
            FullscreenBtn.Width = btnW;
            FullscreenBtn.Height = btnH;
            FullscreenGlyph.FontSize = fsFont;
            ToggleBottomBarBtn.Width = btnW;
            ToggleBottomBarBtn.Height = btnH;
            ToggleBottomBarIcon.Width = eyeSize;
            ToggleBottomBarIcon.Height = eyeSize;
            UpdateFullscreenButtonState();
        }

        var pxX = rect.Left + (int)Math.Round((isFullscreen ? 12 : 122) * scaleX);
        var pxY = Math.Max(0, rect.Top + (int)Math.Round((isFullscreen ? 12 : 5) * scaleY));

        var fg = GetForegroundWindow();
        var forceTopmost = fg == _scrcpyHwnd || fg == _selfHwnd || RecentsPopup.Visibility == Visibility.Visible;

        // Always keep buttons on top in fullscreen while DEX4U/scrcpy is active, re-asserting topmost
        // so clicking the floating bottom bar or SDL redraws can never bury the controls; drop behind
        // foreground Window-mode apps (e.g. Files) and other windows so we never clip their content.
        if (!force && pxX == _lastX && pxY == _lastY)
        {
            ApplyOverlayZOrder(_selfHwnd, _scrcpyHwnd, forceTopmost);
            return;
        }

        _lastX = pxX;
        _lastY = pxY;
        // Single atomic OS call moves X and Y together in one compositor frame (no WPF Left/Top split tearing!)
        SetWindowPos(_selfHwnd, IntPtr.Zero, pxX, pxY, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        ApplyOverlayZOrder(_selfHwnd, _scrcpyHwnd, forceTopmost);
    }

    internal static void ApplyOverlayZOrder(IntPtr overlayHwnd, IntPtr targetScrcpyHwnd, bool forceTopmost)
    {
        if (overlayHwnd == IntPtr.Zero || targetScrcpyHwnd == IntPtr.Zero)
            return;

        if (forceTopmost)
        {
            SetWindowPos(overlayHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE_FLAG | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            return;
        }

        // Demote from topmost when a separate Window-mode app (e.g. Files), DEX4U dashboard,
        // or another Windows window is in the foreground so the overlay never clips its bottom/content.
        var isTopmost = (GetWindowLong(overlayHwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        if (isTopmost)
            SetWindowPos(overlayHwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE_FLAG | SWP_NOACTIVATE);

        // Keep the overlay tucked directly above the main scrcpy window inside the non-topmost band.
        var prev = GetWindow(targetScrcpyHwnd, GW_HWNDPREV);
        var guard = 0;
        while (prev != IntPtr.Zero && prev != overlayHwnd && (GetWindowLong(prev, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0 && guard++ < 64)
            prev = GetWindow(prev, GW_HWNDPREV);

        if (prev == overlayHwnd)
            return;

        SetWindowPos(
            overlayHwnd,
            prev != IntPtr.Zero ? prev : HWND_NOTOPMOST,
            0, 0, 0, 0,
            SWP_NOSIZE | SWP_NOMOVE_FLAG | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    internal static bool IsOwnOrScrcpyWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        try
        {
            GetWindowThreadProcessId(hwnd, out var fgPid);
            if (fgPid == 0)
                return false;
            if (fgPid == (uint)Environment.ProcessId)
                return true;
            using var proc = Process.GetProcessById((int)fgPid);
            return string.Equals(proc.ProcessName, "scrcpy", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private IntPtr FindScrcpyWindowHandle(out uint pid)
        => FindMainScrcpyWindow(_getMainScrcpyPid?.Invoke(), out pid);

    /// <summary>
    /// Finds the real main SDL_app scrcpy window and strictly ignores tiny transient windows
    /// such as Windows titlebar tooltips ("Kapat" tooltips_class32) that otherwise hijack Process.MainWindowHandle.
    /// </summary>
    internal static IntPtr FindMainScrcpyWindow(int? targetPid, out uint pid)
    {
        pid = 0;
        IntPtr bestHwnd = IntPtr.Zero;
        uint bestPid = 0;
        long bestArea = 0;
        var sb = new System.Text.StringBuilder(64);
        var scrcpyPids = new HashSet<uint>();
        if (targetPid is > 0)
        {
            scrcpyPids.Add((uint)targetPid.Value);
        }
        else
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("scrcpy"))
                {
                    try { scrcpyPids.Add((uint)p.Id); }
                    finally { p.Dispose(); }
                }
            }
            catch { }
        }

        if (scrcpyPids.Count == 0)
            return IntPtr.Zero;

        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd) && !IsIconic(hWnd))
                    return true;
                GetWindowThreadProcessId(hWnd, out var wPid);
                if (!scrcpyPids.Contains(wPid))
                    return true;

                sb.Clear();
                if (GetClassNameW(hWnd, sb, sb.Capacity) <= 0)
                    return true;
                // Strictly require SDL_app (never tooltips_class32, IME, console, or tiny popups)
                if (!string.Equals(sb.ToString(), "SDL_app", StringComparison.OrdinalIgnoreCase))
                    return true;

                if (IsIconic(hWnd))
                {
                    if (bestHwnd == IntPtr.Zero)
                    {
                        bestHwnd = hWnd;
                        bestPid = wPid;
                    }
                    return true;
                }

                if (!GetWindowRect(hWnd, out var r))
                    return true;
                var w = r.Right - r.Left;
                var h = r.Bottom - r.Top;
                if (w < 200 || h < 150)
                    return true;

                var area = (long)w * h;
                if (area > bestArea)
                {
                    bestArea = area;
                    bestHwnd = hWnd;
                    bestPid = wPid;
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { }

        pid = bestPid;
        return bestHwnd;
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        RecentsPopup.Visibility = Visibility.Collapsed;
        _onBack();
    }

    private void OnHomeClick(object sender, RoutedEventArgs e)
    {
        RecentsPopup.Visibility = Visibility.Collapsed;
        _onHome();
    }

    private void OnRecentsClick(object sender, RoutedEventArgs e)
    {
        if (_onRecentsFallback())
            return;
        var willShow = RecentsPopup.Visibility != Visibility.Visible;
        RecentsPopup.Visibility = willShow ? Visibility.Visible : Visibility.Collapsed;
        if (willShow)
        {
            _popupOpenedUtc = DateTime.UtcNow;
            Activate();
            if (_selfHwnd != IntPtr.Zero)
                SetForegroundWindow(_selfHwnd);
        }
        SyncPosition(force: true);
    }

    private void OnFullscreenClick(object sender, RoutedEventArgs e)
    {
        if (!_fullscreenAllowed && !_lastIsFullscreen)
            return;
        RecentsPopup.Visibility = Visibility.Collapsed;
        var hwnd = FindScrcpyWindowHandle(out _);
        if (hwnd == IntPtr.Zero)
            return;

        SetForegroundWindow(hwnd);
        var modVk = _shortcutMod.Contains("ctrl", StringComparison.OrdinalIgnoreCase)
            ? VK_CONTROL
            : _shortcutMod.Contains("super", StringComparison.OrdinalIgnoreCase)
                ? VK_LWIN
                : VK_MENU;

        keybd_event(modVk, 0, 0, UIntPtr.Zero);
        keybd_event(VK_F, 0, 0, UIntPtr.Zero);
        keybd_event(VK_F, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(modVk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private void OnRecentAppClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string comp } && !string.IsNullOrWhiteSpace(comp))
        {
            RecentsPopup.Visibility = Visibility.Collapsed;
            _onOpenRecent(comp);
        }
    }

    private void OnHideRecentAppClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string comp } && !string.IsNullOrWhiteSpace(comp))
            _onHideRecent(comp);
    }

    private void OnHideAllClick(object sender, RoutedEventArgs e)
    {
        RecentsPopup.Visibility = Visibility.Collapsed;
        _onHideAll();
    }

    private void OnKillRecentAppClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string comp } && !string.IsNullOrWhiteSpace(comp))
        {
            _onKillRecent(comp);
        }
    }

    private void OnKillAllClick(object sender, RoutedEventArgs e)
    {
        RecentsPopup.Visibility = Visibility.Collapsed;
        _onKillAll();
    }

    public static string FormatFriendlyName(string component)
    {
        var pkg = component.Split('/')[0];
        if (pkg.Contains("whatsapp", StringComparison.OrdinalIgnoreCase)) return "WhatsApp";
        if (pkg.Contains("googlequicksearchbox", StringComparison.OrdinalIgnoreCase)) return "Google";
        if (pkg.Contains("settings", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Ayarlar", "Settings");
        if (pkg.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (pkg.Contains("youtube", StringComparison.OrdinalIgnoreCase)) return "YouTube";
        if (pkg.Contains("spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (pkg.Contains("gallery", StringComparison.OrdinalIgnoreCase) || pkg.Contains("photos", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Galeri", "Gallery");
        if (pkg.Contains("camera", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Kamera", "Camera");
        if (pkg.Contains("calculator", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Hesap Makinesi", "Calculator");
        if (pkg.Contains("deskclock", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Saat", "Clock");
        if (pkg.Contains("vending", StringComparison.OrdinalIgnoreCase)) return "Play Store";
        if (pkg.Contains("myfiles", StringComparison.OrdinalIgnoreCase) || pkg.Contains("fileexplorer", StringComparison.OrdinalIgnoreCase) || pkg.Contains("documentsui", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Dosyalar", "Files");
        if (pkg.Contains("contacts", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Rehber", "Contacts");
        if (pkg.Contains("calendar", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Takvim", "Calendar");
        if (pkg.Contains("dialer", StringComparison.OrdinalIgnoreCase) || pkg.Contains("telecom", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Telefon", "Phone");
        if (pkg.Contains("messaging", StringComparison.OrdinalIgnoreCase) || pkg.Contains("mms", StringComparison.OrdinalIgnoreCase)) return LocalizationManager.Text("Mesajlar", "Messages");

        var last = pkg.Split('.').LastOrDefault();
        return string.IsNullOrWhiteSpace(last) ? pkg : char.ToUpperInvariant(last[0]) + last[1..];
    }
}
