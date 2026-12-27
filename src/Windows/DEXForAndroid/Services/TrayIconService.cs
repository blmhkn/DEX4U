using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DEXForAndroid.Services;

/// <summary>
/// Lightweight native Win32 system tray icon (Shell_NotifyIconW) requiring no WinForms dependency.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;

    private const int WM_APP = 0x8000;
    private const int TRAY_CALLBACK_MSG = WM_APP + 101;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;

    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x0010;
    private const uint LR_DEFAULTSIZE = 0x0040;

    private const uint MF_STRING = 0x0000;
    private const uint MF_SEPARATOR = 0x0800;
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_NONOTIFY = 0x0080;

    private const int CMD_OPEN = 1001;
    private const int CMD_EXIT = 1002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractIconW(IntPtr hInst, string lpszExeFileName, uint nIconIndex);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool SetMenuDefaultItem(IntPtr hMenu, uint uItem, uint fByPos);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly Action _onOpen;
    private readonly Action _onExit;
    private readonly HwndSource _hwndSource;
    private readonly uint _taskbarCreatedMsg;
    private IntPtr _iconHandle;
    private bool _added;
    private bool _disposed;

    public TrayIconService(Action onOpen, Action onExit)
    {
        _onOpen = onOpen;
        _onExit = onExit;

        var parameters = new HwndSourceParameters("DEX4U_TrayHost")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");
        _iconHandle = LoadTrayIcon();
    }

    public void Show()
    {
        if (_disposed)
            return;

        var data = BuildData();
        if (_added)
        {
            Shell_NotifyIconW(NIM_MODIFY, ref data);
        }
        else
        {
            _added = Shell_NotifyIconW(NIM_ADD, ref data);
        }
    }

    public void Hide()
    {
        if (!_added || _disposed)
            return;

        var data = BuildData();
        Shell_NotifyIconW(NIM_DELETE, ref data);
        _added = false;
    }

    private NOTIFYICONDATAW BuildData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwndSource.Handle,
        uID = 1,
        uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
        uCallbackMessage = TRAY_CALLBACK_MSG,
        hIcon = _iconHandle,
        szTip = "DEX4U – DeX for you"
    };

    private static IntPtr LoadTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/DEX4U;component/Assets/app.ico", UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo?.Stream is not null)
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DEX4U");
                Directory.CreateDirectory(dir);
                var iconPath = Path.Combine(dir, "tray.ico");
                using (streamInfo.Stream)
                using (var fs = File.Create(iconPath))
                    streamInfo.Stream.CopyTo(fs);

                var hIcon = LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, 32, 32, LR_LOADFROMFILE | LR_DEFAULTSIZE);
                if (hIcon != IntPtr.Zero)
                    return hIcon;
            }
        }
        catch
        {
        }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
                return ExtractIconW(IntPtr.Zero, exePath, 0);
        }
        catch
        {
        }

        return IntPtr.Zero;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg && _added)
        {
            _added = false;
            Show();
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == TRAY_CALLBACK_MSG)
        {
            var mouseMsg = lParam.ToInt32();
            if (mouseMsg is WM_LBUTTONUP or WM_LBUTTONDBLCLK)
            {
                _onOpen();
                handled = true;
            }
            else if (mouseMsg == WM_RBUTTONUP)
            {
                ShowContextMenu();
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
            return;

        try
        {
            var openText = LocalizationManager.Text("DEX4U'yu Aç", "Open DEX4U");
            var exitText = LocalizationManager.Text("Çıkış", "Exit");
            AppendMenuW(menu, MF_STRING, CMD_OPEN, openText);
            SetMenuDefaultItem(menu, CMD_OPEN, 0);
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING, CMD_EXIT, exitText);

            GetCursorPos(out var pt);
            SetForegroundWindow(_hwndSource.Handle);
            var cmd = TrackPopupMenu(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY, pt.X, pt.Y, 0, _hwndSource.Handle, IntPtr.Zero);
            if (cmd == CMD_OPEN)
                _onOpen();
            else if (cmd == CMD_EXIT)
                _onExit();
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            if (_added)
            {
                var data = BuildData();
                Shell_NotifyIconW(NIM_DELETE, ref data);
                _added = false;
            }
        }
        catch { }

        if (_iconHandle != IntPtr.Zero)
        {
            try { DestroyIcon(_iconHandle); } catch { }
            _iconHandle = IntPtr.Zero;
        }

        try
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
        }
        catch { }
    }
}
