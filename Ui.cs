// Ortak görünüm: renkler, yazı yardımcıları ve klavye tuşu biçimli düğme.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

// Hacker sesi seçilince bütün pencereler yeşil-mor terminal görünümüne geçer.
static class Theme
{
    public static bool Hacker;

    static Color Pick(int normal, int hacker) { return Ui.Rgb(Hacker ? hacker : normal); }
    public static Color Back { get { return Pick(0x0F1412, 0x08040F); } }
    public static Color CapFace { get { return Pick(0x26302B, 0x180D29); } }
    public static Color CapLine { get { return Pick(0x3A4740, 0x5B2E91); } }
    public static Color Edge { get { return Pick(0x040605, 0x030106); } }
    public static Color Dim { get { return Pick(0x46544C, 0x4A3A66); } }
    public static Color Ink { get { return Pick(0xEAF2EE, 0xDCC8FF); } }
    public static Color DarkInk { get { return Ui.Rgb(0x04170C); } }
    public static Color Label { get { return Pick(0xA3B2AB, 0xB07CFF); } }
    public static Color Line { get { return Pick(0x26302B, 0x7A3FC4); } }
    public static Color Accent { get { return Pick(0x2BFF88, 0x39FF6A); } }
    public static double Radius(double r) { return Hacker ? 2 : r; }
    public static FontFamily Font { get { return new FontFamily(Hacker ? "Cascadia Mono, Consolas" : "Barlow, Segoe UI"); } }
}

static class Ui
{
    public static readonly CultureInfo Turkish = new CultureInfo("tr-TR");
    public static string Number(int n) { return n.ToString("N0", Turkish); }
    public static Color Rgb(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }
    public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static TextBlock Text(string s, double size, FontWeight weight, Color color)
    {
        return new TextBlock { Text = s, FontSize = size, FontWeight = weight, Foreground = Brush(color) };
    }

    public static DropShadowEffect Glow(Color c, double blur, double opacity)
    {
        return new DropShadowEffect { Color = c, BlurRadius = blur, ShadowDepth = 0, Opacity = opacity };
    }

    public static Grid Row(double height, Thickness margin) { return new Grid { Height = height, Margin = margin }; }

    public static void AddCell(Grid row, UIElement cell, int index)
    {
        if (index > 0) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(cell, index * 2);
        row.Children.Add(cell);
    }

    public static Cap TextCap(string s, double size, double height, Action click)
    {
        var text = Text(s, size, FontWeights.SemiBold, Theme.Ink);
        text.TextAlignment = TextAlignment.Center;
        var cap = new Cap(text, height, 8);
        AutomationProperties.SetName(cap, s.Replace("\n", " "));
        cap.Click += delegate { click(); };
        return cap;
    }

    public static Button PlainButton(string s, Action click)
    {
        var rest = Brush(Theme.Hacker ? Theme.Label : Rgb(0xC3CFC9));
        var b = new Button
        {
            Content = new TextBlock { Text = s, FontSize = 14, FontWeight = FontWeights.SemiBold },
            Height = 44, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, -10, 0),
            HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Hand, Template = Cap.PlainTemplate, Foreground = rest
        };
        AutomationProperties.SetName(b, s);
        b.MouseEnter += delegate { b.Foreground = Brushes.White; };
        b.MouseLeave += delegate { b.Foreground = rest; };
        b.Click += delegate { click(); };
        return b;
    }

    // Her 'size' pikselde yinelenen desen.
    public static DrawingBrush Tile(Geometry shape, Color color, double size)
    {
        var cell = new Rect(0, 0, size, size);
        return new DrawingBrush(new GeometryDrawing(Brush(color), null, shape))
        {
            TileMode = TileMode.Tile, Viewport = cell, ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = cell, ViewboxUnits = BrushMappingMode.Absolute
        };
    }

    // Pencere çerçevesi; hacker görünümünde üzerine tarama çizgileri gelir.
    public static Border Frame(UIElement content)
    {
        var grid = new Grid();
        grid.Children.Add(content);
        if (Theme.Hacker)
            grid.Children.Add(new Border
            {
                IsHitTestVisible = false,
                Background = Tile(new RectangleGeometry(new Rect(0, 0, 3, 1)), Color.FromArgb(0x50, 0, 0, 0), 3)
            });
        return new Border
        {
            CornerRadius = new CornerRadius(Theme.Radius(16)), Background = Brush(Theme.Back),
            BorderBrush = Brush(Theme.Line), BorderThickness = new Thickness(1), Child = grid
        };
    }

    public static void Frameless(Window w)
    {
        w.WindowStyle = WindowStyle.None;
        w.AllowsTransparency = true;
        w.Background = Brushes.Transparent;
        w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false;
        w.Topmost = true;
    }
}

// Basılınca çöken, seçiliyken ışıldayan klavye tuşu.
class Cap : Button
{
    const string Xaml = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>";
    public static readonly ControlTemplate PlainTemplate = (ControlTemplate)XamlReader.Parse(
        Xaml + "<Border Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center'/></Border></ControlTemplate>");
    static readonly ControlTemplate CapTemplate = (ControlTemplate)XamlReader.Parse(Xaml + "<ContentPresenter/></ControlTemplate>");

    readonly Border face, halo, haloCore;
    readonly TranslateTransform move = new TranslateTransform();
    readonly TextBlock text;
    bool down;

    public Cap(FrameworkElement legend, double height, double radius)
    {
        text = legend as TextBlock;
        Height = height;
        Template = CapTemplate;
        Cursor = Cursors.Hand;
        if (text != null)
        {
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
        }
        var corner = new CornerRadius(Theme.Radius(radius));
        halo = new Border { CornerRadius = corner, RenderTransform = move };
        haloCore = new Border { CornerRadius = corner, RenderTransform = move };
        var edge = new Border { CornerRadius = corner, Background = Ui.Brush(Theme.Edge), RenderTransform = new TranslateTransform(0, 6) };
        face = new Border
        {
            CornerRadius = corner, BorderThickness = Theme.Hacker ? new Thickness(1) : new Thickness(0, 1, 0, 0),
            RenderTransform = move, Child = legend
        };
        var g = new Grid();
        g.Children.Add(halo); g.Children.Add(haloCore); g.Children.Add(edge); g.Children.Add(face);
        Content = g;
    }

    public string Caption { set { text.Text = value; } }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        Place();
    }

    void Place() { move.Y = IsPressed ? 5 : down ? 4 : 0; }

    public void Look(bool picked, bool on, Color color, double glow, bool litLegend)
    {
        down = picked;
        Place();
        bool lit = picked && on;
        face.Background = Ui.Brush(lit ? color : picked ? Theme.Dim : Theme.CapFace);
        face.BorderBrush = Ui.Brush(lit ? Color.FromArgb(0x99, 255, 255, 255) : Theme.CapLine);
        halo.Background = haloCore.Background = lit ? Ui.Brush(color) : null;
        halo.Effect = lit ? Ui.Glow(color, glow, 0.6) : null;
        haloCore.Effect = lit ? Ui.Glow(color, glow * 0.4, 0.8) : null;
        if (text == null) return;
        text.Foreground = Ui.Brush(lit ? Theme.DarkInk : litLegend ? color : Theme.Ink);
        text.Effect = litLegend ? Ui.Glow(color, 10, 1) : null;
    }
}
