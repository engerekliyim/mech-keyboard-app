// Haftalık özet kartı: haftanın toplamı, günleri ve birkaç eğlenceli sayı. Görsel olarak kopyalanabilir.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class WeekCard : Window
{
    static readonly string[] ShortDays = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
    const double KeyTravel = 0.004; // metre: bir tuşun yaklaşık yolu

    readonly Stats stats;
    readonly BitmapImage art = LoadArt();
    bool last;

    public WeekCard(Stats stats)
    {
        this.stats = stats;
        Title = "Haftalık özet";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        Ui.Frameless(this);
        MouseLeftButtonDown += delegate { DragMove(); };
        PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };
        // Alt+F4 pencereyi yok etmesin, yalnızca gizlesin.
        Closing += (s, e) => { e.Cancel = true; Hide(); };
    }

    static BitmapImage LoadArt()
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.StreamSource = Assembly.GetExecutingAssembly().GetManifestResourceStream("kart.jpg");
        b.EndInit();
        b.Freeze();
        return b;
    }

    public void Open(bool lastWeek)
    {
        last = lastWeek && stats.Last != null;
        Build();
        Show();
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = Math.Max(area.Top, area.Top + (area.Height - ActualHeight) / 2);
        Activate();
    }

    void Build()
    {
        FontFamily = Theme.Font;
        var w = last ? stats.Last : stats.Current;
        var outer = new StackPanel();

        var card = new Grid { Background = Ui.Brush(Theme.Back) };
        card.Children.Add(new Image
        {
            Source = art, Stretch = Stretch.UniformToFill, Height = 250, VerticalAlignment = VerticalAlignment.Top,
            OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent, new Point(0, 0.6), new Point(0, 1))
        });
        var body = new StackPanel { Margin = new Thickness(24, 226, 24, 14) };
        card.Children.Add(body);

        var end = w.Start.AddDays(6);
        string range = (w.Start.Month == end.Month ? w.Start.Day + "–" : w.Start.ToString("d MMMM", Ui.Turkish) + " – ") + end.ToString("d MMMM", Ui.Turkish);
        body.Children.Add(Ui.Text((last ? "Geçen hafta, " : "Bu hafta, ") + range, 14, FontWeights.SemiBold, Theme.Label));
        var total = Ui.Text(Ui.Number(w.Total), 54, FontWeights.Bold, Theme.Accent);
        total.LineHeight = 60;
        total.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        total.Effect = Ui.Glow(Theme.Accent, 22, 0.45);
        body.Children.Add(total);
        body.Children.Add(Ui.Text(w.Total == 0 ? "Henüz tuşa basmadın" : "kez tuşa bastın", 18, FontWeights.SemiBold, Theme.Ink));

        body.Children.Add(Chart(w));
        foreach (var fact in Facts(w))
        {
            var t = Ui.Text(fact, 14, FontWeights.Medium, Theme.Ink);
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 0, 0, 7);
            body.Children.Add(t);
        }
        var tag = Ui.Text("Tuş Sesi  @engerekliyim", 12, FontWeights.Medium, Theme.Label);
        tag.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(tag);
        outer.Children.Add(card);

        var buttons = new StackPanel { Margin = new Thickness(23, 6, 23, 6) };
        var row = Ui.Row(40, new Thickness(0, 0, 0, 8));
        Cap copy = null;
        copy = Ui.TextCap("Kartı kopyala", 13, 40, () => { if (Copy(card)) copy.Caption = "Kopyalandı"; });
        copy.Look(true, true, Theme.Accent, 16, false);
        Ui.AddCell(row, copy, 0);
        if (stats.Last != null)
        {
            var other = Ui.TextCap(last ? "Bu hafta" : "Geçen hafta", 13, 40,
                () => Dispatcher.BeginInvoke(new Action(() => { last = !last; Build(); })));
            other.Look(false, true, Theme.Accent, 0, false);
            Ui.AddCell(row, other, 1);
        }
        buttons.Children.Add(row);
        buttons.Children.Add(Ui.PlainButton("Kapat", Hide));
        outer.Children.Add(buttons);

        // Kart görseli yuvarlak köşelerden taşmasın.
        outer.SizeChanged += delegate
        {
            double r = Theme.Radius(15);
            outer.Clip = new RectangleGeometry(new Rect(0, 0, outer.ActualWidth, outer.ActualHeight), r, r);
        };
        Content = Ui.Frame(outer);
    }

    static UIElement Chart(Week w)
    {
        var grid = new Grid { Height = 104, Margin = new Thickness(0, 16, 0, 16) };
        int max = Math.Max(1, w.Days.Max());
        for (int i = 0; i < 7; i++)
        {
            int n = w.Days[i];
            bool best = n == max;
            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            var count = Ui.Text(n == 0 ? "" : n < 100000 ? Ui.Number(n) : n / 1000 + " bin", 11, FontWeights.SemiBold, best ? Theme.Accent : Theme.Label);
            count.HorizontalAlignment = HorizontalAlignment.Center;
            col.Children.Add(count);
            col.Children.Add(new Border
            {
                Height = n == 0 ? 3 : 5 + 59.0 * n / max, Margin = new Thickness(7, 3, 7, 5),
                CornerRadius = new CornerRadius(Theme.Radius(4)), Background = Ui.Brush(best ? Theme.Accent : Theme.Dim)
            });
            var day = Ui.Text(ShortDays[i], 12, FontWeights.Medium, best ? Theme.Ink : Theme.Label);
            day.HorizontalAlignment = HorizontalAlignment.Center;
            col.Children.Add(day);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(col, i);
            grid.Children.Add(col);
        }
        return grid;
    }

    static IEnumerable<string> Facts(Week w)
    {
        if (w.Total == 0) yield break;
        int day = Array.IndexOf(w.Days, w.Days.Max()), hour = Array.IndexOf(w.Hours, w.Hours.Max());
        yield return "En yoğun gün " + w.Start.AddDays(day).ToString("dddd", Ui.Turkish) + ", en yoğun saat " +
            hour.ToString("00") + ".00–" + ((hour + 1) % 24).ToString("00") + ".00";
        double metres = w.Total * KeyTravel;
        yield return "Tuşları toplam yaklaşık " + (metres < 10 ? metres.ToString("0.0", Ui.Turkish) : Ui.Number((int)metres)) + " metre aşağı ittin";
        var parts = new List<string>();
        if (w.Deletes > 0) parts.Add(Ui.Number(w.Deletes) + " kez sildin");
        if (w.Undos > 0) parts.Add(Ui.Number(w.Undos) + " kez geri aldın");
        if (w.Copies > 0) parts.Add(Ui.Number(w.Copies) + " kez kopyaladın");
        if (w.Saves > 0) parts.Add(Ui.Number(w.Saves) + " kez kaydettin");
        if (parts.Count > 0) yield return string.Join(", ", parts);
    }

    static bool Copy(FrameworkElement card)
    {
        const double scale = 2;
        var image = new RenderTargetBitmap((int)(card.ActualWidth * scale), (int)(card.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(card);
        try { Clipboard.SetImage(image); return true; }
        catch (ExternalException) { return false; } // pano başka programda açık
    }
}
