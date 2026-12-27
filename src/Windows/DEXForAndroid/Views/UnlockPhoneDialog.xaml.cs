using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DEXForAndroid.Services;

namespace DEXForAndroid.Views;

public partial class UnlockPhoneDialog : Window
{
    private readonly Func<string, bool, Task<(bool Unlocked, string? ErrorMessage)>> _unlockAction;
    private bool _isSubmitting;

    public UnlockPhoneDialog(
        Func<string, bool, Task<(bool Unlocked, string? ErrorMessage)>> unlockAction,
        bool defaultTurnOffScreen)
    {
        InitializeComponent();
        _unlockAction = unlockAction;
        TurnOffScreenCheck.IsChecked = defaultTurnOffScreen;

        ApplyLocalization();
        ApplyTheme(ThemeManager.IsDark);

        Loaded += (_, _) =>
        {
            Activate();
            PinBox.Focus();
        };
        Closed += (_, _) => PinBox.Clear();
    }

    private void ApplyLocalization()
    {
        var tr = LocalizationManager.IsTurkish;
        Title = tr ? "DEX4U — Kilit Açma" : "DEX4U — Unlock Phone";
        TitleText.Text = tr ? "Telefon Kilitli" : "Phone Locked";
        SubtitleText.Text = tr
            ? "DEX4U Desktop için PIN veya parolanızı girin"
            : "Enter your PIN or password to continue on DEX4U Desktop";
        HintText.Text = tr
            ? "Parola hiçbir yere kaydedilmez ve günlük dosyalarına yazılmaz. Desen kilidi için kilidi telefondan çizin."
            : "Your password is never saved or logged. For pattern locks, unlock directly on the phone.";
        TurnOffScreenCheck.Content = tr
            ? "Kilidi açtıktan sonra telefon ekranını kapat"
            : "Turn off phone screen after unlocking";
        CancelBtn.Content = tr ? "İptal" : "Cancel";
        UnlockBtn.Content = tr ? "Kilidi Aç" : "Unlock";
    }

    private void ApplyTheme(bool _)
    {
        // Always keep the unlock dialog in crisp light/white mode regardless of app theme.
        CardRoot.Background = Brushes.White;
        CardRoot.BorderBrush = Brushes.Transparent;

        var primary = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B));
        var secondary = new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B));
        var muted = new SolidColorBrush(Color.FromRgb(0x71, 0x71, 0x7A));

        TitleText.Foreground = primary;
        SubtitleText.Foreground = secondary;
        HintText.Foreground = muted;
        TurnOffScreenCheck.Foreground = primary;
        CloseBtn.Foreground = secondary;

        InputWrap.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
        InputWrap.BorderBrush = Brushes.Transparent;
        PinBox.Foreground = primary;
        PinBox.CaretBrush = new SolidColorBrush(Color.FromRgb(0xF9, 0x73, 0x16));

        CancelBtn.Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xE6, 0xEA));
        CancelBtn.BorderBrush = Brushes.Transparent;
        CancelBtn.Foreground = primary;
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource == CardRoot)
        {
            try { DragMove(); } catch { }
        }
    }

    private void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SubmitAsync();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void OnUnlockClick(object sender, RoutedEventArgs e) => _ = SubmitAsync();

    private async Task SubmitAsync()
    {
        if (_isSubmitting)
            return;

        _isSubmitting = true;
        UnlockBtn.IsEnabled = false;
        PinBox.IsEnabled = false;
        StatusText.Visibility = Visibility.Collapsed;
        var tr = LocalizationManager.IsTurkish;
        UnlockBtn.Content = tr ? "Açılıyor..." : "Unlocking...";

        var password = PinBox.Password;
        var turnOff = TurnOffScreenCheck.IsChecked == true;
        PinBox.Clear();

        try
        {
            var (unlocked, error) = await _unlockAction(password, turnOff);
            if (unlocked)
            {
                Close();
                return;
            }

            StatusText.Text = string.IsNullOrWhiteSpace(error)
                ? (tr ? "Kilit açılamadı. Lütfen tekrar deneyin." : "Could not unlock. Please try again.")
                : error;
            StatusText.Visibility = Visibility.Visible;
        }
        finally
        {
            password = string.Empty;
            _isSubmitting = false;
            UnlockBtn.IsEnabled = true;
            PinBox.IsEnabled = true;
            UnlockBtn.Content = tr ? "Kilidi Aç" : "Unlock";
            if (IsLoaded && IsVisible)
                PinBox.Focus();
        }
    }
}
