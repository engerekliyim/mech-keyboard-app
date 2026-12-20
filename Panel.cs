// Tepsi simgesine tıklayınca açılan küçük pencere.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

class Panel : Window
{
    static readonly int[] Volumes = { 15, 30, 50, 70, 100 };
    static readonly Color[] SoundColors =
    {
        Ui.Rgb(0xEAF2EE), Ui.Rgb(0x3DA5FF), Ui.Rgb(0xFF5A5F), Ui.Rgb(0x2BFF88), Ui.Rgb(0xFFD9A0), Ui.Rgb(0xFFC72B), Ui.Rgb(0xB56CFF)
    };

    readonly Player player;
    readonly Stats stats;
    readonly Func<bool> lcdOn;
    readonly Action<bool> setLcd;
    readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
    readonly List<Cap> sounds = new List<Cap>(), volumes = new List<Cap>();
    readonly Border[] bars = new Border[7];
    Cap power, effects, lcd, week;
    TextBlock powerText, today;
    Path powerIcon;
    DateTime hiddenAt;

    public event Action Changed, Quit, ShowWeek;

    public Panel(Player player, Stats stats, Func<bool> lcdOn, Action<bool> setLcd)
    {
        this.player = player;
        this.stats = stats;
        this.lcdOn = lcdOn;
        this.setLcd = setLcd;
        Title = "Tuş Sesi";
        Width = 312;
        SizeToContent = SizeToContent.Height;
        Ui.Frameless(this);
        Build();
        tick.Tick += delegate { RefreshStats(); };
        IsVisibleChanged += delegate { tick.IsEnabled = IsVisible; };
        SizeChanged += delegate { Dock(); };
        Deactivated += delegate { HidePanel(); };
        PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) HidePanel(); };
    }

    void Build()
    {
        sounds.Clear(); volumes.Clear();
        FontFamily = Theme.Font;
        var stack = new StackPanel { Margin = new Thickness(19, 15, 19, 7) };
        Content = Ui.Frame(stack);

        var title = new StackPanel { Orientation = Orientation.Horizontal, Height = 24, Margin = new Thickness(0, 0, 0, 12) };
        title.Children.Add(Ui.Text(Theme.Hacker ? "> tuş_sesi" : "Tuş Sesi", 18, FontWeights.Bold, Theme.Hacker ? Theme.Accent : Theme.Ink));
        if (Theme.Hacker)
        {
            var cursor = new Rectangle { Width = 10, Height = 18, Margin = new Thickness(4, 2, 0, 0), Fill = Ui.Brush(Theme.Accent) };
            var blink = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1), RepeatBehavior = RepeatBehavior.Forever };
            blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(0)));
            blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromPercent(0.5)));
            cursor.BeginAnimation(OpacityProperty, blink);
            title.Children.Add(cursor);
        }
        stack.Children.Add(title);

        var face = new Grid { Margin = new Thickness(20, 0, 20, 0) };
        powerText = Ui.Text("", 22, FontWeights.Bold, Theme.Ink);
        powerText.VerticalAlignment = VerticalAlignment.Center;
        powerIcon = new Path
        {
            Width = 32, Height = 32, StrokeThickness = 2.5, HorizontalAlignment = HorizontalAlignment.Right,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
        };
        face.Children.Add(powerText);
        face.Children.Add(powerIcon);
        power = new Cap(face, 60, 12) { Margin = new Thickness(0, 0, 0, 20) };
        power.Click += delegate { player.Enabled = !player.Enabled; Apply(false); };
        stack.Children.Add(power);

        stack.Children.Add(Label("Ses"));
        var first = Ui.Row(40, new Thickness(0, 6, 0, 12));
        var second = Ui.Row(40, new Thickness(0, 0, 0, 18));
        for (int i = 0; i < Player.SoundNames.Length; i++)
        {
            int value = i;
            var cap = Ui.TextCap(Player.SoundNames[i], 14, 40, () => PickSound(value));
            Ui.AddCell(i < 4 ? first : second, cap, i < 4 ? i : i - 4);
            sounds.Add(cap);
        }
        stack.Children.Add(first);
        stack.Children.Add(second);

        var modes = Ui.Row(50, new Thickness(0, 0, 0, 18));
        effects = Ui.TextCap("Masaüstü\nSes Efektleri", 13, 50, () =>
        {
            player.Effects = !player.Effects;
            Apply(false);
            if (player.Effects) player.Play(Fx.Save);
        });
        lcd = Ui.TextCap("Masaüstü\nLCD", 13, 50, () => { setLcd(!lcdOn()); Apply(false); });
        Ui.AddCell(modes, effects, 0);
        Ui.AddCell(modes, lcd, 1);
        stack.Children.Add(modes);

        stack.Children.Add(Label("Ses düzeyi (%)"));
        var row = Ui.Row(58, new Thickness(0, 0, 0, 18));
        for (int i = 0; i < Volumes.Length; i++)
        {
            int value = Volumes[i];
            var cap = Ui.TextCap(value.ToString(), 15, 36 + i * 4, () => { player.Volume = value / 100f; Apply(true); });
            cap.VerticalAlignment = VerticalAlignment.Bottom;
            AutomationProperties.SetName(cap, "Ses düzeyi " + value);
            Ui.AddCell(row, cap, i);
            volumes.Add(cap);
        }
        stack.Children.Add(row);

        // Bugünün sayısı ve haftanın çubukları; tıklayınca haftalık kart açılır.
        var summary = new Grid { Margin = new Thickness(16, 0, 16, 0) };
        var count = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        today = Ui.Text("", 22, FontWeights.Bold, Theme.Ink);
        count.Children.Add(today);
        count.Children.Add(Ui.Text("tuş, bugün", 12, FontWeights.Medium, Theme.Label));
        summary.Children.Add(count);
        var chart = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Height = 34
        };
        for (int i = 0; i < 7; i++)
        {
            bars[i] = new Border
            {
                Width = 9, Margin = new Thickness(5, 0, 0, 0), CornerRadius = new CornerRadius(Theme.Radius(3)),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            chart.Children.Add(bars[i]);
        }
        summary.Children.Add(chart);
        week = new Cap(summary, 60, 8) { Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(week, "Haftalık özeti aç");
        week.Click += delegate { if (ShowWeek != null) ShowWeek(); };
        stack.Children.Add(week);

        var footer = new Grid();
        var tag = Ui.Text("@engerekliyim", 12, FontWeights.Medium, Theme.Dim); // bilerek silik
        tag.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(tag);
        footer.Children.Add(Ui.PlainButton("Programdan çık", () => { if (Quit != null) Quit(); }));
        stack.Children.Add(footer);
        Refresh();
    }

    void PickSound(int value)
    {
        player.Sound = value;
        bool hacker = value == Player.Hacker;
        if (hacker != Theme.Hacker)
        {
            Theme.Hacker = hacker;
            Dispatcher.BeginInvoke(new Action(Build)); // tıklama bitmeden ağacı değiştirme
        }
        Apply(true);
    }

    public void Toggle()
    {
        // Açıkken simgeye tıklamak önce odağı alıp pencereyi gizler; hemen yeniden açma.
        if (IsVisible) HidePanel();
        else if ((DateTime.UtcNow - hiddenAt).TotalMilliseconds > 300) ShowPanel();
    }

    public void ShowPanel()
    {
        Refresh();
        Dock();
        Show();
        Activate();
    }

    void Dock()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 12;
        if (ActualHeight > 0) Top = Math.Max(area.Top, area.Bottom - ActualHeight - 12);
    }

    void HidePanel() { hiddenAt = DateTime.UtcNow; Hide(); }

    void Apply(bool preview)
    {
        Refresh();
        if (Changed != null) Changed();
        if (preview) player.Preview();
    }

    public void Refresh()
    {
        bool on = player.Enabled;
        int volume = (int)Math.Round(player.Volume * 100);
        double glow = 14 + volume * 0.22; // ışıma ses düzeyiyle güçlenir
        Color accent = Theme.Accent;

        powerText.Text = on ? "Açık" : "Kapalı";
        powerText.Foreground = Ui.Brush(on ? Theme.DarkInk : Theme.Ink);
        AutomationProperties.SetName(power, "Tuş sesi: " + powerText.Text);
        powerIcon.Data = Geometry.Parse("M5,12.5v7h5l7,5.5V7l-7,5.5z " +
            (on ? "M21.5,12a6,6 0 0 1 0,8 M25.5,8.5a11,11 0 0 1 0,15" : "M22,13l6,6 M28,13l-6,6"));
        powerIcon.Stroke = powerText.Foreground;
        power.Look(on, on, accent, glow, false);

        for (int i = 0; i < sounds.Count; i++) sounds[i].Look(i == player.Sound, on, SoundColors[i], glow * 0.75, false);
        effects.Look(player.Effects, on, accent, glow * 0.75, false);
        lcd.Look(lcdOn(), true, accent, glow * 0.75, false);
        for (int i = 0; i < volumes.Count; i++)
            volumes[i].Look(Volumes[i] == volume, on, accent, glow * 0.75, on && Volumes[i] < volume);
        week.Look(false, on, accent, 0, false);
        RefreshStats();
    }

    void RefreshStats()
    {
        var w = stats.Current;
        today.Text = Ui.Number(stats.Today);
        int max = 1;
        foreach (int d in w.Days) max = Math.Max(max, d);
        for (int i = 0; i < 7; i++)
        {
            bars[i].Height = w.Days[i] == 0 ? 3 : 5 + 29.0 * w.Days[i] / max;
            bars[i].Background = Ui.Brush(i == stats.TodayIndex ? Theme.Accent : Theme.Dim);
        }
    }

    static TextBlock Label(string s)
    {
        var t = Ui.Text(s, 14, FontWeights.SemiBold, Theme.Label);
        t.Height = 18;
        return t;
    }
}
