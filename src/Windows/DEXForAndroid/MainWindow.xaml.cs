using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using DEXForAndroid.Services;
using DEXForAndroid.ViewModels;

namespace DEXForAndroid;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly TrayIconService _trayIcon;
    private bool _scrollPending;
    private bool _allowRealExit;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        _trayIcon = new TrayIconService(
            onOpen: () => Dispatcher.BeginInvoke(RestoreFromTray),
            onExit: () => Dispatcher.BeginInvoke(ExitFromTray));

        _viewModel.LogEntries.CollectionChanged += OnLogEntriesChanged;
        ThemeManager.ThemeChanged += OnThemeChanged;
        SourceInitialized += (_, _) => ThemeManager.ApplyWindowTitleBarTheme(this, ThemeManager.IsDark);
        Loaded += async (_, _) =>
        {
            await _viewModel.InitializeAsync();
            if (App.LaunchedMinimized)
                HideToTray();
        };
    }

    private void HideToTray()
    {
        _trayIcon.Show();
        ShowInTaskbar = false;
        Hide();
    }

    private void RestoreFromTray()
    {
        _trayIcon.Hide();
        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitFromTray()
    {
        _allowRealExit = true;
        _trayIcon.Hide();
        Close();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && _viewModel.Settings.MinimizeToTrayOnMinimize)
        {
            HideToTray();
        }
    }

    private void OnThemeChanged(object? sender, bool isDark)
    {
        Dispatcher.BeginInvoke(() => ThemeManager.ApplyWindowTitleBarTheme(this, isDark));
    }

    private void OnLogEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _scrollPending)
            return;

        _scrollPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            _scrollPending = false;
            try
            {
                if (LogListBox.IsVisible && LogListBox.Items.Count > 0)
                    LogListBox.ScrollIntoView(LogListBox.Items[^1]);
            }
            catch
            {
                // Ignore transient layout scroll errors while switching views or shutting down.
            }
        }));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealExit && _viewModel.Settings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        if (_viewModel.IsSessionBusy && _viewModel.Settings.ConfirmBeforeExit)
        {
            var result = MessageBox.Show(
                "Çalışan bir scrcpy oturumu var. Uygulama kapatılırken bu oturum (ve varsa simüle ekran) güvenli şekilde sonlandırılsın mı?",
                "DEX4U",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.No)
            {
                e.Cancel = true;
                return;
            }
        }

        _viewModel.ShutdownOnExit();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
        _viewModel.LogEntries.CollectionChanged -= OnLogEntriesChanged;
        _trayIcon.Dispose();
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
