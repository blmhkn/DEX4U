using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DEXForAndroid.Services;

namespace DEXForAndroid.Views;

public partial class VirtualDisplayBottomBar : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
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
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int VK_LBUTTON = 0x01;

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;

    private readonly ObservableCollection<RecentDisplayApp> _recents = [];
    private readonly Action _onBack;
    private readonly Action _onHome;
    private readonly Action _onRecents;
    private readonly Action<string> _onOpenRecent;
    private readonly Action<string> _onHideRecent;
    private readonly Action<string> _onKillRecent;
    private readonly Action _onKillAll;
    private readonly Action _onScreenshot;
    private readonly Action<IReadOnlyList<string>?>? _onUploadFiles;
    private readonly Action? _onRamBoost;
    private readonly Func<IReadOnlyList<string>>? _getRamExclusions;
    private readonly Action<IReadOnlyList<string>>? _saveRamExclusions;
    private readonly Func<Task<List<string>>>? _getRamCandidates;
    private readonly Action<BridgeLaunchMode> _onSelectLaunchMode;
    private readonly Func<int?>? _getMainScrcpyPid;
    private readonly DispatcherTimer _uploadHideTimer;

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
    private int _lastW = int.MinValue;
    private bool _lastFloating;
    private bool _hasCustomFloatPos;
    private int _customFloatX;
    private int _customFloatY;
    private bool _isPinned;
    private bool _isDragging;
    private BridgeLaunchMode _launchMode;
    private bool _windowModeAllowed = true;
    private bool _userHidden;
    private int _openPopupCount;

    public bool IsUserHidden => _userHidden;

    public VirtualDisplayBottomBar(
        Action onBack,
        Action onHome,
        Action onRecents,
        Action<string> onOpenRecent,
        Action<string> onHideRecent,
        Action<string> onKillRecent,
        Action onKillAll,
        Action onScreenshot,
        Action<BridgeLaunchMode> onSelectLaunchMode,
        BridgeLaunchMode initialMode,
        Func<int?>? getMainScrcpyPid = null,
        bool initialWindowModeAllowed = true,
        Action<IReadOnlyList<string>?>? onUploadFiles = null,
        Action? onRamBoost = null,
        Func<IReadOnlyList<string>>? getRamExclusions = null,
        Action<IReadOnlyList<string>>? saveRamExclusions = null,
        Func<Task<List<string>>>? getRamCandidates = null)
    {
        InitializeComponent();
        _onBack = onBack;
        _onHome = onHome;
        _onRecents = onRecents;
        _onOpenRecent = onOpenRecent;
        _onHideRecent = onHideRecent;
        _onKillRecent = onKillRecent;
        _onKillAll = onKillAll;
        _onScreenshot = onScreenshot;
        _onUploadFiles = onUploadFiles;
        _onRamBoost = onRamBoost;
        _getRamExclusions = getRamExclusions;
        _saveRamExclusions = saveRamExclusions;
        _getRamCandidates = getRamCandidates;
        _onSelectLaunchMode = onSelectLaunchMode;
        _windowModeAllowed = initialWindowModeAllowed;
        _launchMode = initialWindowModeAllowed ? initialMode : BridgeLaunchMode.Fullscreen;
        _getMainScrcpyPid = getMainScrcpyPid;
        _winEventProc = OnScrcpyWinEvent;
        _uploadHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        _uploadHideTimer.Tick += (_, _) =>
        {
            _uploadHideTimer.Stop();
            UploadStatusPill.Visibility = Visibility.Collapsed;
        };

        RecentsItems.ItemsSource = _recents;
        ApplyTheme(ThemeManager.IsDark);
        ApplyLocalization();
        SetWindowModeAllowed(initialWindowModeAllowed);
        UpdateLaunchMode(_launchMode);

        ThemeManager.ThemeChanged += OnThemeChanged;
        LocalizationManager.LanguageChanged += OnLanguageChanged;

        _watchdogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _watchdogTimer.Tick += (_, _) =>
        {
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
            _uploadHideTimer.Stop();
            ThemeManager.ThemeChanged -= OnThemeChanged;
            LocalizationManager.LanguageChanged -= OnLanguageChanged;
            DetachHooks();
        };
    }

    public void SetUserHidden(bool hidden)
    {
        _userHidden = hidden;
        if (_selfHwnd == IntPtr.Zero)
            return;
        if (hidden)
        {
            SetWindowPos(_selfHwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
        }
        else
        {
            SyncPosition(force: true);
        }
    }

    public void UpdateRecents(IReadOnlyList<string> components)
    {
        _recents.Clear();
        foreach (var comp in components.Take(8))
            _recents.Add(new RecentDisplayApp(comp, VirtualDisplayNavBar.FormatFriendlyName(comp)));
        if (_lastFloating)
            SyncPosition(force: true);
    }

    public void SetWindowModeAllowed(bool allowed)
    {
        _windowModeAllowed = allowed;
        var vis = allowed ? Visibility.Visible : Visibility.Collapsed;
        ModeSegmentWrap.Visibility = vis;
        DivRight1.Visibility = vis;
        if (!allowed)
            _launchMode = BridgeLaunchMode.Fullscreen;
        if (_lastFloating)
            SyncPosition(force: true);
    }

    public void UpdateLaunchMode(BridgeLaunchMode mode)
    {
        if (!_windowModeAllowed)
            mode = BridgeLaunchMode.Fullscreen;
        _launchMode = mode;
        var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F97316"));
        var activeFg = Brushes.White;
        var idleBg = Brushes.Transparent;
        var idleFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));

        ApplyModeChip(ModeFullBtn, ModeFullText, mode == BridgeLaunchMode.Fullscreen, activeBg, activeFg, idleBg, idleFg);
        ApplyModeChip(ModeVirtualBtn, ModeVirtualText, mode != BridgeLaunchMode.Fullscreen, activeBg, activeFg, idleBg, idleFg);
    }

    private static void ApplyModeChip(Button btn, TextBlock txt, bool active, Brush activeBg, Brush activeFg, Brush idleBg, Brush idleFg)
    {
        btn.Background = active ? activeBg : idleBg;
        txt.Foreground = active ? activeFg : idleFg;
    }

    private void OnThemeChanged(object? sender, bool isDark)
        => Dispatcher.BeginInvoke(() => ApplyTheme(isDark));

    private void OnLanguageChanged(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(() =>
        {
            ApplyLocalization();
            UpdateLaunchMode(_launchMode);
        });

    private void ApplyTheme(bool _)
    {
        // Keep the DEX4U.exe bottom bar crisp white/light in both Dark and Light app themes.
        var bgHex = _lastFloating ? "#EBF4F6FA" : "#FFF4F6FA";
        BarRoot.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex));
        BarRoot.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#260F172A"));
        ModeSegmentWrap.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#160F172A"));
        Resources["BarHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A0F172A"));
        Resources["BarPressBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#290F172A"));
        ApplyPinUi();
        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B"));
        var divBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#240F172A"));
        DivLeft.Background = divBrush;
        DivRight1.Background = divBrush;
        DragGripIcon.Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));
        UpdateLaunchMode(_launchMode);
    }

    private void ApplyLocalization()
    {
        BackBtn.ToolTip = LocalizationManager.Text("Geri", "Back");
        HomeBtn.ToolTip = LocalizationManager.Text("Ana Ekran", "Home");
        RecentsBtn.ToolTip = LocalizationManager.Text("Etkinlikler", "Activities");
        RamBoostBtn.ToolTip = LocalizationManager.Text("RAM Temizle (Sağ tık: Dışlama listesi)", "Clean RAM (Right-click: Exclusions)");
        UploadBtn.ToolTip = LocalizationManager.Text("Telefona Dosya Gönder (İndirilenler)", "Send File to Phone (Downloads)");
        ScreenshotBtn.ToolTip = LocalizationManager.Text("Ekran Görüntüsü", "Screenshot");
        DragGrip.ToolTip = LocalizationManager.Text("Sürükleyerek taşı", "Drag to move");
        ModeFullText.Text = LocalizationManager.Text("Tam Ekran", "Full");
        ModeVirtualText.Text = LocalizationManager.Text("Pencere", "Window");
        ModeFullBtn.ToolTip = LocalizationManager.Text("Uygulamalar tam ekran açılır", "Open apps fullscreen");
        ModeVirtualBtn.ToolTip = LocalizationManager.Text("Ayrı, başlık çubuklu ve boyutlandırılabilir Windows penceresi", "Separate resizable Windows window with title bar");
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
        _locationHook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _winEventProc, pid, 0, WINEVENT_OUTOFCONTEXT);
        _moveHook = SetWinEventHook(EVENT_SYSTEM_MOVESIZESTART, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _winEventProc, pid, 0, WINEVENT_OUTOFCONTEXT);
        _fgHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    private void DetachHooks()
    {
        if (_locationHook != IntPtr.Zero) { UnhookWinEvent(_locationHook); _locationHook = IntPtr.Zero; }
        if (_moveHook != IntPtr.Zero) { UnhookWinEvent(_moveHook); _moveHook = IntPtr.Zero; }
        if (_fgHook != IntPtr.Zero) { UnhookWinEvent(_fgHook); _fgHook = IntPtr.Zero; }
    }

    private void OnScrcpyWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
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
            if (_selfHwnd != IntPtr.Zero)
                SetWindowPos(_selfHwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
            return;
        }
        if (eventType == EVENT_SYSTEM_MOVESIZEEND)
        {
            _isDragging = false;
            SyncPosition(force: true);
            return;
        }
        if (!_isDragging && eventType == EVENT_OBJECT_LOCATIONCHANGE)
            SyncPosition(force: false);
    }

    private void SyncPosition(bool force)
    {
        if (_selfHwnd == IntPtr.Zero)
            return;

        if (_userHidden || _scrcpyHwnd == IntPtr.Zero || IsIconic(_scrcpyHwnd) || !IsWindowVisible(_scrcpyHwnd))
        {
            SetWindowPos(_selfHwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
            return;
        }
        if (_isDragging)
            return;

        if (!GetClientRect(_scrcpyHwnd, out var client))
            return;
        var origin = new POINT { X = 0, Y = 0 };
        if (!ClientToScreen(_scrcpyHwnd, ref origin))
            return;

        var source = PresentationSource.FromVisual(this);
        var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        var barPxH = Math.Max(36, (int)Math.Round(Height * scaleY));
        var clientW = Math.Max(200, client.Right - client.Left);
        var clientH = client.Bottom - client.Top;
        var screenH = (int)Math.Round(SystemParameters.PrimaryScreenHeight * scaleY);
        var workBottomPx = (int)Math.Round(SystemParameters.WorkArea.Bottom * scaleY);
        var isTrueFullscreen = clientH >= screenH - 8 && origin.Y <= 4;
        var isFullOrTight = isTrueFullscreen || (origin.Y + clientH + barPxH) > workBottomPx;

        int pxX;
        int pxY;
        int targetW;
        if (isFullOrTight)
        {
            // Floating centered pill dock in fullscreen / maximized mode (draggable anywhere unless pinned!)
            var baseDip = _windowModeAllowed ? 484 : 364;
            var maxDockW = Math.Max(baseDip, clientW - (int)Math.Round(24 * scaleX));
            var estimatedDipW = baseDip + Math.Max(0, _recents.Count) * 86;
            targetW = Math.Min(maxDockW, Math.Max((int)Math.Round(baseDip * scaleX), (int)Math.Round(estimatedDipW * scaleX)));
            var bottomEdge = isTrueFullscreen ? origin.Y + clientH : workBottomPx;

            if (_hasCustomFloatPos)
            {
                pxX = Math.Max(origin.X + 4, Math.Min(origin.X + clientW - targetW - 4, _customFloatX));
                pxY = Math.Max(origin.Y + 4, Math.Min(bottomEdge - barPxH - 4, _customFloatY));
            }
            else
            {
                // Default position: bottom-left right above the DEX4U Launcher profile chip (zero overlap with taskbar icons)
                pxX = origin.X + (int)Math.Round(16 * scaleX);
                pxY = Math.Max(0, bottomEdge - barPxH - (int)Math.Round(78 * scaleY));
            }
        }
        else
        {
            // Windowed mode: full-width bar docked flush below the scrcpy frame (zero overlap with Android launcher)
            targetW = clientW;
            pxX = origin.X;
            pxY = origin.Y + clientH;
            if (!_isPinned)
                _hasCustomFloatPos = false;
        }

        if (_lastFloating != isFullOrTight)
        {
            _lastFloating = isFullOrTight;
            PinBtn.Visibility = isFullOrTight ? Visibility.Visible : Visibility.Collapsed;
            BarRoot.CornerRadius = isFullOrTight ? new CornerRadius(18) : new CornerRadius(0, 0, 8, 8);
            ApplyPinUi();
            BarRoot.BorderThickness = isFullOrTight ? new Thickness(1) : new Thickness(0, 1, 0, 0);
            ApplyTheme(ThemeManager.IsDark);
        }

        var fg = GetForegroundWindow();
        var forceTopmost = fg == _scrcpyHwnd || fg == _selfHwnd || _openPopupCount > 0;

        if (!force && pxX == _lastX && pxY == _lastY && targetW == _lastW)
        {
            VirtualDisplayNavBar.ApplyOverlayZOrder(_selfHwnd, _scrcpyHwnd, forceTopmost);
            return;
        }

        _lastX = pxX;
        _lastY = pxY;
        _lastW = targetW;
        SetWindowPos(_selfHwnd, IntPtr.Zero, pxX, pxY, targetW, barPxH, SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        VirtualDisplayNavBar.ApplyOverlayZOrder(_selfHwnd, _scrcpyHwnd, forceTopmost);
    }

    private IntPtr FindScrcpyWindowHandle(out uint pid)
        => VirtualDisplayNavBar.FindMainScrcpyWindow(_getMainScrcpyPid?.Invoke(), out pid);

    private void OnBarDragStart(object sender, MouseButtonEventArgs e)
    {
        if (!_lastFloating || _isPinned || e.ChangedButton != MouseButton.Left)
            return;
        try
        {
            DragMove();
            var source = PresentationSource.FromVisual(this);
            var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
            _customFloatX = (int)Math.Round(Left * scaleX);
            _customFloatY = (int)Math.Round(Top * scaleY);
            _hasCustomFloatPos = true;
            _lastX = _customFloatX;
            _lastY = _customFloatY;
            e.Handled = true;
        }
        catch
        {
        }
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        if (_isPinned && _lastFloating)
        {
            var source = PresentationSource.FromVisual(this);
            var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
            _customFloatX = (int)Math.Round(Left * scaleX);
            _customFloatY = (int)Math.Round(Top * scaleY);
            _hasCustomFloatPos = true;
        }
        ApplyPinUi();
    }

    private void ApplyPinUi()
    {
        DragGrip.Visibility = (_lastFloating && !_isPinned) ? Visibility.Visible : Visibility.Collapsed;
        PinBtn.ToolTip = _isPinned
            ? LocalizationManager.Text("Sabitlemeyi kaldır", "Unpin dock")
            : LocalizationManager.Text("Konumu sabitle", "Pin dock");

        if (_isPinned)
        {
            var orange = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F97316"));
            PinBtn.Background = orange;
            PinIcon.Stroke = Brushes.White;
            PinIcon.Fill = Brushes.White;
        }
        else
        {
            PinBtn.Background = Brushes.Transparent;
            PinIcon.Stroke = Foreground;
            PinIcon.Fill = Brushes.Transparent;
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => _onBack();
    private void OnHomeClick(object sender, RoutedEventArgs e) => _onHome();
    private void OnRecentsClick(object sender, RoutedEventArgs e) => ShowRecentsMenu(RecentsBtn);
    private void OnUploadClick(object sender, RoutedEventArgs e) => _onUploadFiles?.Invoke(null);
    private void OnRamBoostClick(object sender, RoutedEventArgs e) => _onRamBoost?.Invoke();
    private void OnScreenshotClick(object sender, RoutedEventArgs e) => _onScreenshot();

    private async void OnRamBoostRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_getRamExclusions is null || _saveRamExclusions is null)
            return;

        var currentExcl = new HashSet<string>(_getRamExclusions(), StringComparer.OrdinalIgnoreCase);
        List<string> candidates = [];
        try
        {
            if (_getRamCandidates is not null)
                candidates = await _getRamCandidates();
        }
        catch
        {
        }

        var allPkgs = new List<string>(currentExcl);
        foreach (var pkg in candidates)
        {
            if (!allPkgs.Contains(pkg, StringComparer.OrdinalIgnoreCase))
                allPkgs.Add(pkg);
        }

        var (popup, list) = CreateModernPopup(RamBoostBtn, minWidth: 268);

        list.Children.Add(new TextBlock
        {
            Text = LocalizationManager.Text("RAM Temizleme — Dışlamalar", "RAM Clean — Exclusions"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B)),
            Margin = new Thickness(8, 4, 8, 2)
        });
        list.Children.Add(new TextBlock
        {
            Text = LocalizationManager.Text("İşaretli uygulamalar kapatılmaz", "Checked apps are never closed"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
            Margin = new Thickness(8, 0, 8, 6)
        });

        var itemsPanel = new StackPanel();
        var scroll = new ScrollViewer
        {
            MaxHeight = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = itemsPanel
        };

        void Persist() => _saveRamExclusions([.. currentExcl]);

        void RebuildItems()
        {
            itemsPanel.Children.Clear();
            if (allPkgs.Count == 0)
            {
                itemsPanel.Children.Add(new TextBlock
                {
                    Text = LocalizationManager.Text("Listelenecek uygulama yok", "No apps found"),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                    Margin = new Thickness(8, 8, 8, 8)
                });
                return;
            }

            foreach (var pkg in allPkgs)
            {
                var p = pkg;
                var friendly = VirtualDisplayNavBar.FormatFriendlyName(p + "/.Main");
                var rowBtn = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 6, 8, 6),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };
                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lblStack = new StackPanel();
                lblStack.Children.Add(new TextBlock
                {
                    Text = friendly,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B))
                });
                lblStack.Children.Add(new TextBlock
                {
                    Text = p,
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B))
                });
                rowGrid.Children.Add(lblStack);

                var badge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 3, 7, 3),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var badgeText = new TextBlock
                {
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold
                };
                badge.Child = badgeText;
                Grid.SetColumn(badge, 1);
                rowGrid.Children.Add(badge);

                void RefreshBadge()
                {
                    var isExcl = currentExcl.Contains(p);
                    badge.Background = new SolidColorBrush(isExcl ? Color.FromRgb(0xFF, 0xED, 0xD5) : Color.FromRgb(0xF1, 0xF5, 0xF9));
                    badgeText.Text = isExcl
                        ? LocalizationManager.Text("Korunuyor", "Excluded")
                        : LocalizationManager.Text("Kapatılır", "Clean");
                    badgeText.Foreground = new SolidColorBrush(isExcl ? Color.FromRgb(0xC2, 0x41, 0x0C) : Color.FromRgb(0x64, 0x74, 0x8B));
                }

                RefreshBadge();
                rowBtn.Child = rowGrid;
                rowBtn.MouseEnter += (_, _) => rowBtn.Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));
                rowBtn.MouseLeave += (_, _) => rowBtn.Background = Brushes.Transparent;
                rowBtn.MouseLeftButtonUp += (_, _) =>
                {
                    if (!currentExcl.Remove(p))
                        currentExcl.Add(p);
                    Persist();
                    RefreshBadge();
                };
                itemsPanel.Children.Add(rowBtn);
            }
        }

        RebuildItems();
        list.Children.Add(scroll);
        list.Children.Add(CreatePopupDivider());

        var addRow = new Grid { Margin = new Thickness(4, 2, 4, 6) };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var pkgInput = new TextBox
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.5,
            Padding = new Thickness(8, 5, 8, 5),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
            Foreground = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B)),
            ToolTip = "com.example.app"
        };
        addRow.Children.Add(pkgInput);

        var addBtn = CreatePopupButton(LocalizationManager.Text("+ Ekle", "+ Add"), bold: true, isDanger: false, () =>
        {
            var typed = pkgInput.Text.Trim();
            if (!Services.SettingsService.IsValidPackageName(typed))
                return;
            if (!allPkgs.Contains(typed, StringComparer.OrdinalIgnoreCase))
                allPkgs.Insert(0, typed);
            currentExcl.Add(typed);
            Persist();
            pkgInput.Clear();
            RebuildItems();
        });
        addBtn.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(addBtn, 1);
        addRow.Children.Add(addBtn);
        list.Children.Add(addRow);

        var cleanNowBtn = CreatePopupButton(LocalizationManager.Text("Şimdi Temizle", "Clean Now"), bold: true, isDanger: false, () =>
        {
            popup.IsOpen = false;
            _onRamBoost?.Invoke();
        });
        list.Children.Add(cleanNowBtn);

        popup.IsOpen = true;
    }

    private void OnBarDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnBarFileDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            var valid = files.Where(System.IO.File.Exists).ToList();
            if (valid.Count > 0)
                _onUploadFiles?.Invoke(valid);
        }
    }

    public void ShowUploadStatus(string text, bool isError = false, bool autoHide = true)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _uploadHideTimer.Stop();
            UploadStatusText.Text = text;
            UploadStatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isError ? "#EF4444" : "#F97316"));
            UploadStatusPill.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isError ? "#24EF4444" : "#22F97316"));
            UploadStatusPill.Visibility = Visibility.Visible;
            if (autoHide)
                _uploadHideTimer.Start();
        });
    }

    private void OnModeFullClick(object sender, RoutedEventArgs e)
    {
        UpdateLaunchMode(BridgeLaunchMode.Fullscreen);
        _onSelectLaunchMode(BridgeLaunchMode.Fullscreen);
    }

    private void OnModeVirtualClick(object sender, RoutedEventArgs e)
    {
        UpdateLaunchMode(BridgeLaunchMode.Virtual);
        _onSelectLaunchMode(BridgeLaunchMode.Virtual);
    }

    private void OnRecentClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string comp } && !string.IsNullOrWhiteSpace(comp))
            _onOpenRecent(comp);
    }

    private void OnRecentRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button { Tag: string comp } btn || string.IsNullOrWhiteSpace(comp))
            return;

        var (popup, list) = CreateModernPopup(btn, minWidth: 184);
        list.Children.Add(CreatePopupButton(LocalizationManager.Text("Aç", "Open"), bold: true, isDanger: false, () =>
        {
            popup.IsOpen = false;
            _onOpenRecent(comp);
        }));
        list.Children.Add(CreatePopupButton(LocalizationManager.Text("Gizle", "Hide"), bold: false, isDanger: false, () =>
        {
            popup.IsOpen = false;
            _onHideRecent(comp);
        }));
        list.Children.Add(CreatePopupDivider());
        list.Children.Add(CreatePopupButton(LocalizationManager.Text("Görevi Sonlandır", "End Task"), bold: false, isDanger: true, () =>
        {
            popup.IsOpen = false;
            _onKillRecent(comp);
        }));
        popup.IsOpen = true;
        e.Handled = true;
    }

    private (Popup Popup, StackPanel List) CreateModernPopup(UIElement target, double minWidth)
    {
        var list = new StackPanel();
        var card = new Border
        {
            Background = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(6),
            MinWidth = minWidth,
            Child = list
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Top,
            VerticalOffset = -8,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            StaysOpen = false,
            Child = card
        };
        popup.Opened += (_, _) => _openPopupCount++;
        popup.Closed += (_, _) => _openPopupCount = Math.Max(0, _openPopupCount - 1);
        return (popup, list);
    }

    private static Border CreatePopupDivider()
        => new()
        {
            Height = 1,
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0x0F, 0x17, 0x2A)),
            Margin = new Thickness(8, 5, 8, 5)
        };

    private static Button CreatePopupButton(string text, bool bold, bool isDanger, Action onClick)
    {
        var fgColor = isDanger
            ? Color.FromRgb(0xDC, 0x26, 0x26)
            : Color.FromRgb(0x18, 0x18, 0x1B);
        var hoverColor = isDanger
            ? Color.FromRgb(0xFE, 0xE2, 0xE2)
            : Color.FromRgb(0xF1, 0xF5, 0xF9);

        var tb = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = new SolidColorBrush(fgColor),
            VerticalAlignment = VerticalAlignment.Center
        };

        var bdFactory = new FrameworkElementFactory(typeof(Border));
        bdFactory.Name = "Bd";
        bdFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bdFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bdFactory.SetValue(Border.PaddingProperty, new Thickness(12, 8, 14, 8));
        var cpFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        cpFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        cpFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bdFactory.AppendChild(cpFactory);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = bdFactory };
        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(hoverColor), "Bd"));
        template.Triggers.Add(hoverTrigger);

        var btn = new Button
        {
            Content = tb,
            Template = template,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void ShowRecentsMenu(UIElement target)
    {
        var (popup, list) = CreateModernPopup(target, minWidth: 210);
        if (_recents.Count == 0)
        {
            list.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Text("Henüz uygulama açılmadı", "No apps opened yet"),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                Margin = new Thickness(12, 9, 12, 9),
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }
        else
        {
            foreach (var r in _recents)
            {
                var comp = r.Component;
                list.Children.Add(CreatePopupButton(r.Label, bold: false, isDanger: false, () =>
                {
                    popup.IsOpen = false;
                    _onOpenRecent(comp);
                }));
            }
            list.Children.Add(CreatePopupDivider());
            list.Children.Add(CreatePopupButton(LocalizationManager.Text("Tümünü Gizle", "Hide All"), bold: false, isDanger: false, () =>
            {
                popup.IsOpen = false;
                _onHome();
            }));
            list.Children.Add(CreatePopupButton(LocalizationManager.Text("Tümünü Sonlandır", "Close All"), bold: false, isDanger: true, () =>
            {
                popup.IsOpen = false;
                _onKillAll();
            }));
        }
        popup.IsOpen = true;
    }
}
