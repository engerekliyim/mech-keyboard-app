// Masaüstü LCD: çıkan seslerin dalgasını gösteren, hep üstte kalan küçük ekran. Sürükleyerek taşınır.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class Lcd : Window
{
    const int Columns = 84, Rows = 24, Cell = 3;

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);

    readonly Player player;
    readonly Stats stats;
    readonly WriteableBitmap screen = new WriteableBitmap(Columns, Rows, 96, 96, PixelFormats.Bgr32, null);
    readonly int[] pixels = new int[Columns * Rows];
    readonly DispatcherTimer upkeep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
    TextBlock mode, count;
    int drawn;
    bool blank; // ekranda şu an düz çizgi mi var

    public event Action Moved, TurnedOff;

    public Lcd(Player player, Stats stats)
    {
        this.player = player;
        this.stats = stats;
        Title = "Tuş Sesi LCD";
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowActivated = false;
        Ui.Frameless(this);
        var area = SystemParameters.WorkArea;
        Left = area.Right - Columns * Cell - 34;
        Top = area.Top + 12;

        var close = new MenuItem { Header = "LCD'yi kapat" };
        close.Click += delegate { if (TurnedOff != null) TurnedOff(); };
        ContextMenu = new ContextMenu();
        ContextMenu.Items.Add(close);

        SourceInitialized += delegate
        {
            // Odak çalmasın, Alt+Tab listesinde görünmesin: NOACTIVATE | TOOLWINDOW
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80);
        };
        MouseLeftButtonDown += delegate { DragMove(); if (Moved != null) Moved(); };
        frames.Tick += delegate { Draw(); };
        upkeep.Tick += delegate
        {
            // Sonradan açılan "hep üstte" pencerelerin altında kalmasın.
            SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
            UpdateText();
        };
        IsVisibleChanged += delegate
        {
            upkeep.IsEnabled = frames.IsEnabled = IsVisible;
            if (IsVisible) Restyle();
        };
    }

    // Kayıtlı yer artık bir ekranda değilse (monitör çıkarılmışsa) varsayılan köşede kalır.
    public void Place(double x, double y)
    {
        double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop;
        if (x < l - 40 || y < t || x > l + SystemParameters.VirtualScreenWidth - 80 || y > t + SystemParameters.VirtualScreenHeight - 40) return;
        Left = x;
        Top = y;
    }

    public void Restyle()
    {
        FontFamily = Theme.Font;
        var glass = new Grid { Width = Columns * Cell, Height = Rows * Cell };
        var image = new Image { Source = screen, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        glass.Children.Add(image);
        // Hücrelerin arasındaki ince boşluk: gerçek LCD noktaları gibi.
        var lines = new GeometryGroup();
        lines.Children.Add(new RectangleGeometry(new Rect(0, 0, Cell, 0.8)));
        lines.Children.Add(new RectangleGeometry(new Rect(0, 0.8, 0.8, Cell - 0.8)));
        glass.Children.Add(new Border { Background = Ui.Tile(lines, Color.FromArgb(0xB0, 4, 6, 5), Cell) });

        var info = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        mode = Ui.Text("", 11, FontWeights.SemiBold, Theme.Accent);
        count = Ui.Text("", 11, FontWeights.SemiBold, Theme.Label);
        count.HorizontalAlignment = HorizontalAlignment.Right;
        info.Children.Add(mode);
        info.Children.Add(count);

        var stack = new StackPanel { Margin = new Thickness(10, 10, 10, 6) };
        stack.Children.Add(glass);
        stack.Children.Add(info);
        var frame = Ui.Frame(stack);
        frame.CornerRadius = new CornerRadius(Theme.Radius(10));
        Content = frame;
        drawn = -1;
        blank = false;
        UpdateText();
    }

    void UpdateText()
    {
        mode.Text = player.Enabled ? Player.SoundNames[player.Sound] : "Ses kapalı";
        count.Text = "bugün " + Ui.Number(stats.Today);
    }

    void Draw()
    {
        int at = player.WaveCount;
        if (at == drawn) return;
        drawn = at;
        bool silent = true;
        for (int c = 1; c <= Columns && silent; c++)
        {
            int k = (at - c) & 255;
            silent = player.WaveMax[k] - player.WaveMin[k] < 0.002f;
        }
        if (silent && blank) return; // sessizken boşuna çizme
        if (blank) UpdateText();
        blank = silent;

        int off = Theme.Hacker ? 0x120A1F : 0x131B17, lit = Theme.Hacker ? 0x39FF6A : 0x2BFF88, tip = Theme.Hacker ? 0xB56CFF : 0x9CFFC8;
        const int mid = Rows / 2;
        for (int x = 0; x < Columns; x++)
        {
            int k = (at - Columns + x) & 255;
            int top = mid - Reach(player.WaveMax[k]), bottom = mid + Reach(-player.WaveMin[k]);
            for (int y = 0; y < Rows; y++)
                pixels[y * Columns + x] = y < top || y > bottom ? off : Math.Abs(y - mid) > 5 ? tip : lit;
        }
        screen.WritePixels(new Int32Rect(0, 0, Columns, Rows), pixels, Columns * 4, 0);
    }

    // Kısık sesler de görünsün diye karekökle büyütülür.
    static int Reach(float v) { return (int)Math.Min(Rows / 2 - 1, Math.Sqrt(Math.Max(0, v)) * Rows / 2); }
}
