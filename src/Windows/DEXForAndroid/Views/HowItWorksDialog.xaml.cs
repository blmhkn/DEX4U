using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DEXForAndroid.Services;

namespace DEXForAndroid.Views;

public partial class HowItWorksDialog : Window
{
    private bool _showTurkish;

    public HowItWorksDialog()
    {
        InitializeComponent();
        _showTurkish = LocalizationManager.IsTurkish;
        RenderContent();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is Border b && b == CardRoot)
        {
            try { DragMove(); } catch { }
        }
    }

    private void OnLangTrClick(object sender, RoutedEventArgs e)
    {
        _showTurkish = true;
        RenderContent();
    }

    private void OnLangEnClick(object sender, RoutedEventArgs e)
    {
        _showTurkish = false;
        RenderContent();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void RenderContent()
    {
        var tr = _showTurkish;
        Title = tr ? "DEX4U — Nasıl Çalışır?" : "DEX4U — How It Works";
        TitleText.Text = tr ? "Nasıl Çalışır?" : "How It Works";
        SubtitleText.Text = tr
            ? "Tüm modların çalışma mantığı, gereksinimleri ve lisans bilgisi"
            : "How every mode works, required settings, and licensing details";
        CloseBtn.Content = tr ? "Kapat" : "Close";

        var accentBg = (Brush)FindResource("AccentBrush");
        var textPrimary = (Brush)FindResource("TextPrimaryBrush");
        var textSecondary = (Brush)FindResource("TextSecondaryBrush");

        LangTrBtn.Background = tr ? accentBg : Brushes.Transparent;
        LangTrBtn.Foreground = tr ? Brushes.White : textSecondary;
        LangEnBtn.Background = !tr ? accentBg : Brushes.Transparent;
        LangEnBtn.Foreground = !tr ? Brushes.White : textSecondary;

        ContentStack.Children.Clear();

        if (tr)
        {
            AddSectionHeader("Çalışma Modları");
            AddInfoCard("DeX Mode (Samsung)",
                "Samsung cihazlarda İkinci Ekranı Simüle Et (overlay_display_devices) özelliği otomatik açılarak gerçek yerel Samsung DeX deneyimi elde edilir. Sistem bu ekranı telefon üzerinde oluşturduğu için telefon ekranında da küçük bir önizleme görürsünüz. Telefon ekranında önizleme görmek istemiyorsanız Sanal Ekran, Desktop Mode veya DEX4U Desktop modlarını deneyebilirsiniz.",
                "Gerçek DeX");
            AddInfoCard("Normal Yansıtma",
                "Telefon ekranını doğrudan bilgisayara yansıtır. UHID fare/klavye (mouse bind) bağlantısını kullanır ve düşük gecikmeli ses tamponlama etkindir.",
                "UHID Fare");
            AddInfoCard("Hızlı Yansıtma",
                "En düşük sistem yüküyle hızlı ekran yansıtma sağlar. Normal Yansıtma'dan farklı olarak UHID fare/klavye bağlama (mouse bind) kullanılmaz.",
                "Hafif");
            AddInfoCard("Sanal Ekran & Desktop Mode",
                "Telefon ekranında önizleme olmadan bağımsız bir sanal ekran oluşturur. Android Desktop Launcher desteği bulunan Samsung, Google Pixel gibi cihazlarda — veya başka marka bir telefona PixelOS / benzeri AOSP özel ROM kurduysanız — büyük olasılıkla doğrudan masaüstü deneyimine erişebilirsiniz. Bilinen hatalar: Son uygulamalar (Recent Apps) temizleme sorunu ve duvar kağıdı ekleyememe / değiştirememe. Bu iki sorun yalnızca Samsung cihazlarda gözlemlenmiştir; diğer marka cihazlarda henüz test edilmemiştir ve sorunsuz çalışacağı öngörülmektedir.",
                "Deneysel");
            AddInfoCard("DEX4U Desktop (DEX4U Launcher)",
                "Kendi geliştirdiğimiz özel Android başlatıcısıyla, test edilen Samsung cihazlar başta olmak üzere Android 10 ve üzeri tüm cihazlara DeX benzeri bir masaüstü deneyimi sunmayı amaçlar. İki çalışma modu içerir:\n• Tam Ekran: Uygulamalar ana sanal ekranda tam ekran açılır.\n• Pencere Modu (Android 15+): Uygulamalar ayrı, boyutlandırılabilir Windows pencerelerinde açılır (Android 14 ve altında gizlenir).\nBaşlat menüsü (Kategori / Izgara), masaüstü klasörleri, RAM temizleme & dışlama listesi, İndirilenler'e sürükle-bırak dosya gönderme ve arka planda kilit açma desteklenir.",
                "Önerilen");

            AddSectionHeader("Geliştirici Seçeneklerinde Açılması Gereken Ayarlar");
            AddBulletCard(
            [
                ("Otomatik Yönetim", "Bazı modlar (ör. DeX Mode ve ilgili sanal ekran ayarları) ihtiyaç duyduğu Geliştirici Seçenekleri ayarlarını başlatırken otomatik olarak açar ve işiniz bitince geri kapatır."),
                ("USB Hata Ayıklama (Zorunlu)", "Bilgisayar bağlantısı, ekran yansıtma ve tüm ADB komutları için gereklidir."),
                ("USB Hata Ayıklama — Güvenlik Ayarları (Xiaomi / POCO / Redmi)", "Dokunmatik/fare girişi, uygulama başlatma, RAM temizleme ve APK kurulumu için açılmalıdır."),
                ("Etkinliklerin yeniden boyutlandırılmasını zorla", "Tam Ekran ve Pencere modlarında uygulamaların düzgün boyutlanıp ölçeklenmesi için önerilir."),
                ("Serbest biçimli pencereleri etkinleştir (Enable freeform windows)", "Android 15+ Pencere modu ve çoklu pencere uyumluluğu için gereklidir."),
                ("Masaüstü modunu zorla (Force desktop mode)", "Sanal Ekran / Desktop Mode denerken bazı cihaz ve ROM'larda gerekli olabilir."),
                ("İkinci ekranı simüle et", "DeX Mode bunu otomatik açıp kapatır; elle açmanıza gerek yoktur."),
                ("Uyanık kal (İsteğe bağlı)", "USB bağlıyken ekranın kapanmasını önlemek isterseniz açabilirsiniz.")
            ]);

            AddSectionHeader("Geliştirici Notu, Lisans ve İmza");
            AddSignatureCard(
                "Bu uygulama yapay zeka yardımı ile geliştirilmiştir; eksikleri veya deneysel bölümleri olabilir. Karşılaştığınız durumları ve önerilerinizi paylaşmanız projenin gelişimine katkı sağlar.",
                "• Bu sürümdeki DEX4U Launcher tamamen ücretsiz kalacaktır ve ileride de ara ara ücretsiz sürüm güncellemeleri paylaşılmaya devam edecektir.\n• Bu sürümden sonraki isteğe bağlı yeni launcher sürümleri, Google Play Store üzerinden anahtar ile etkinleştirilecek şekilde planlanmaktadır. Yeni sürümlerin günlük 1 saat ücretsiz kullanım hakkıyla gelmesi planlanır; böylece arayüzü deneyip beğenirseniz destek olmak için satın alabilirsiniz.\n• Buradaki temel amaç satın alımdan önce gönüllü bağış ve destek kazanmaktır.\n• Launcher dışındaki tüm DEX4U masaüstü özellikleri, betikleri ve araçları açık kaynak olarak geliştirilmeye, katkıya ve dağıtıma izinlidir.",
                "Geliştirici: Hakan Bilim (@blmhkn)  ·  hknblm.works@gmail.com");
        }
        else
        {
            AddSectionHeader("Modes & How They Work");
            AddInfoCard("DeX Mode (Samsung)",
                "Automatically enables Simulate Secondary Displays (overlay_display_devices) on Samsung devices to deliver the authentic native Samsung DeX experience. Because Android renders this display at the system level, you will also see a preview on the phone screen. If you prefer not to see a preview on your phone, try Virtual Display, Desktop Mode, or DEX4U Desktop.",
                "Native DeX");
            AddInfoCard("Normal Mirror",
                "Mirrors your phone screen directly to Windows with UHID mouse/keyboard binding (mouse bind) and anti-crackle low-latency audio buffering enabled.",
                "UHID Mouse");
            AddInfoCard("Fast Mirror",
                "Lightweight, low-overhead screen mirroring. Unlike Normal Mirror, it does not use UHID mouse/keyboard binding (mouse bind).",
                "Lightweight");
            AddInfoCard("Virtual Display & Desktop Mode",
                "Creates an independent virtual display with no preview on the phone screen. Devices with Android Desktop Launcher support — such as Google Pixel, Samsung, or other brands running custom ROMs like PixelOS — will likely have direct access to desktop mode. Known bugs: Recent Apps clearing issues and inability to set or change wallpapers. These issues have only been observed on Samsung devices so far; they have not been tested on other brands yet and are expected to work smoothly there.",
                "Experimental");
            AddInfoCard("DEX4U Desktop (DEX4U Launcher)",
                "Built to bring a DeX-like desktop experience primarily tested on Samsung devices and available to all Android 10+ devices. Includes two modes:\n• Fullscreen: Apps open fullscreen on the main virtual display.\n• Window Mode (Android 15+): Apps open in separate resizable Windows windows (hidden on Android 14 and below).\nAlso includes Windows 11-style Start Menu (Category / Grid), folders, RAM cleaner with exclusions, drag-and-drop file upload to Downloads, and secure unlock dialog.",
                "Recommended");

            AddSectionHeader("Required Developer Options");
            AddBulletCard(
            [
                ("Automatic Management", "Some modes (e.g., DeX Mode and related virtual display flags) automatically enable the Developer Options they need at launch and restore/turn them back off when you finish."),
                ("USB Debugging (Required)", "Needed for PC connection, mirroring, and all ADB bridge commands."),
                ("USB Debugging (Security Settings) — Xiaomi / POCO / Redmi", "Required for pointer input, launching apps, RAM cleaning, and APK installation."),
                ("Force activities to be resizable", "Recommended so apps resize and scale properly in both Fullscreen and Window modes."),
                ("Enable freeform windows", "Required for Android 15+ Window mode and multi-window compatibility."),
                ("Force desktop mode", "May be needed on some devices/ROMs when experimenting with Virtual Display or Desktop Mode."),
                ("Simulate secondary displays", "DeX Mode toggles this automatically; no manual change needed."),
                ("Stay awake (Optional)", "Prevents the phone screen from turning off while plugged in.")
            ]);

            AddSectionHeader("Developer Note, License & Signature");
            AddSignatureCard(
                "This application was developed with the assistance of artificial intelligence and may have imperfections or experimental parts. Your feedback helps improve it.",
                "• The DEX4U Launcher included in this release will remain completely free, and free updates like this will continue to be shared from time to time.\n• Optional newer launcher editions developed after this release are planned to be activated via a Google Play Store license key, with 1 hour of free daily use so you can try the interface and purchase only if you like it and wish to support the project.\n• The primary goal ahead of purchases is voluntary support and donations from the community.\n• All other DEX4U desktop features, scripts, and tools are open source, open for development, and permitted for redistribution.",
                "Developer: Hakan Bilim (@blmhkn)  ·  hknblm.works@gmail.com");
        }
    }

    private void AddSectionHeader(string title)
    {
        ContentStack.Children.Add(new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("AccentBrush"),
            Margin = new Thickness(2, ContentStack.Children.Count == 0 ? 2 : 14, 0, 7)
        });
    }

    private void AddInfoCard(string title, string body, string badge)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("BgCardSoftBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var badgeBorder = new Border
        {
            Background = (Brush)FindResource("AccentSoftBrush"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 2),
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = badge,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("AccentTextBrush")
            }
        };
        DockPanel.SetDock(badgeBorder, Dock.Right);
        header.Children.Add(badgeBorder);
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);
        stack.Children.Add(new TextBlock
        {
            Text = body,
            FontSize = 11.8,
            LineHeight = 17.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("TextSecondaryBrush")
        });
        card.Child = stack;
        ContentStack.Children.Add(card);
    }

    private void AddBulletCard(IReadOnlyList<(string Title, string Desc)> items)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("BgCardSoftBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 6)
        };
        var stack = new StackPanel();
        for (var i = 0; i < items.Count; i++)
        {
            var (t, d) = items[i];
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, i == items.Count - 1 ? 0 : 7) };
            row.Children.Add(new TextBlock
            {
                Text = "•  " + t,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextPrimaryBrush")
            });
            row.Children.Add(new TextBlock
            {
                Text = d,
                FontSize = 11.3,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                Margin = new Thickness(13, 1, 0, 0)
            });
            stack.Children.Add(row);
        }
        card.Child = stack;
        ContentStack.Children.Add(card);
    }

    private void AddSignatureCard(string note, string license, string sign)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("BgCardSoftBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 4)
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = note,
            FontSize = 11.8,
            LineHeight = 17.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            Margin = new Thickness(0, 0, 0, 8)
        });
        stack.Children.Add(new TextBlock
        {
            Text = license,
            FontSize = 11.5,
            LineHeight = 17.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(0, 0, 0, 10)
        });
        stack.Children.Add(new TextBlock
        {
            Text = sign,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("AccentBrush")
        });
        card.Child = stack;
        ContentStack.Children.Add(card);
    }
}
