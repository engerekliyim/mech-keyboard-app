// Tuş Sesi: her tuş basışında gömülü sesi çalan sistem tepsisi programı.
// Ne yazıldığı kaydedilmez ve hiçbir yere gönderilmez; yalnızca kaç kez basıldığı sayılır (bkz. Istatistik.cs).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;

[assembly: AssemblyTitle("Tuş Sesi")]

static class Program
{
    [STAThread]
    static void Main()
    {
        bool first;
        using (new Mutex(true, "TusSesi_TekKopya", out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            using (var player = new Player(LoadSample()))
            using (var tray = new Tray(player))
            {
                var typist = new Typist(player, tray.Stats);
                using (new KeyListener(typist.Press, typist.Release, typist.AppClosed))
                {
                    app.Startup += delegate { tray.Start(); };
                    app.Run();
                }
            }
        }
    }

    static float[] LoadSample()
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("click.f32"))
        {
            var bytes = new byte[s.Length];
            int got = 0;
            while (got < bytes.Length) got += s.Read(bytes, got, bytes.Length - got);
            var samples = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
            return samples;
        }
    }
}

class Tray : IDisposable
{
    static readonly string Folder = Path.GetDirectoryName(Application.ExecutablePath);
    readonly string settingsPath = Path.Combine(Folder, "TusSesi.ayar.txt");
    readonly NotifyIcon icon;
    readonly Player player;
    readonly Lcd lcd;
    readonly Panel panel;
    readonly WeekCard card;
    readonly DispatcherTimer autosave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
    bool lcdOn, summaryReady;

    public readonly Stats Stats = Stats.Open(Path.Combine(Folder, "TusSesi.istatistik.txt"));

    public Tray(Player player)
    {
        this.player = player;
        lcd = new Lcd(player, Stats);
        // Pencereler açılırken sayaca bakar ve haftayı kapatabilir; bu yüzden önce abone ol.
        Stats.WeekEnded += delegate { summaryReady = true; if (autosave.IsEnabled) Announce(); };
        Load();
        Theme.Hacker = player.Sound == Player.Hacker;
        panel = new Panel(player, Stats, () => lcdOn, SetLcd);
        card = new WeekCard(Stats);
        panel.Changed += delegate { Save(); lcd.Restyle(); };
        panel.Quit += Quit;
        panel.ShowWeek += delegate { card.Open(false); };
        lcd.Moved += Save;
        lcd.TurnedOff += delegate { SetLcd(false); panel.Refresh(); };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Pencereyi aç", null, delegate { panel.ShowPanel(); });
        menu.Items.Add("Haftalık özet", null, delegate { card.Open(false); });
        var on = new ToolStripMenuItem("Ses açık");
        on.Click += delegate { player.Enabled = !player.Enabled; panel.Refresh(); };
        menu.Items.Add(on);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, delegate { Quit(); });
        menu.Opening += delegate { on.Checked = player.Enabled; };

        icon = new NotifyIcon { Text = "Tuş Sesi", Icon = LoadIcon(), ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) panel.Toggle(); };
        icon.BalloonTipClicked += delegate { card.Open(true); };
        autosave.Tick += delegate { Stats.Save(); };
    }

    public void Start()
    {
        panel.ShowPanel();
        if (lcdOn) lcd.Show();
        autosave.Start();
        if (summaryReady) Announce(); // hafta, program kapalıyken bitmiş
    }

    void Announce()
    {
        summaryReady = false;
        icon.ShowBalloonTip(10000, "Haftanın özeti hazır", "Geçen hafta " + Ui.Number(Stats.Last.Total) + " tuşa bastın. Kartını görmek için tıkla.", ToolTipIcon.None);
    }

    void SetLcd(bool on)
    {
        lcdOn = on;
        if (on) lcd.Show(); else lcd.Hide();
        Save();
    }

    static void Quit() { System.Windows.Application.Current.Shutdown(); }

    void Load()
    {
        var map = new Dictionary<string, string>();
        try
        {
            var lines = File.ReadAllLines(settingsPath);
            if (lines.Length > 1 && !lines[0].Contains("=")) // eski biçim: 1. satır ses düzeyi, 2. satır switch
            {
                map["duzey"] = lines[0].Trim();
                map["ses"] = lines[1].Trim();
            }
            foreach (var line in lines)
            {
                int i = line.IndexOf('=');
                if (i > 0) map[line.Substring(0, i)] = line.Substring(i + 1).Trim();
            }
        }
        catch { }
        string v;
        int n;
        if (map.TryGetValue("duzey", out v) && int.TryParse(v, out n)) player.Volume = Math.Max(0, Math.Min(100, n)) / 100f;
        if (map.TryGetValue("ses", out v)) player.Sound = v == "Müzik" ? Player.Melodic : Math.Max(0, Array.IndexOf(Player.SoundNames, v)); // Müzik: eski ad
        player.Effects = map.TryGetValue("efekt", out v) && v == "1";
        lcdOn = map.TryGetValue("lcd", out v) && v == "1";
        int x, y;
        if (map.TryGetValue("lcdyer", out v) && v.Contains(",") && int.TryParse(v.Split(',')[0], out x) && int.TryParse(v.Split(',')[1], out y))
            lcd.Place(x, y);
    }

    void Save()
    {
        try
        {
            File.WriteAllLines(settingsPath, new[]
            {
                "duzey=" + Math.Round(player.Volume * 100), "ses=" + Player.SoundNames[player.Sound],
                "efekt=" + (player.Effects ? 1 : 0), "lcd=" + (lcdOn ? 1 : 0), "lcdyer=" + (int)lcd.Left + "," + (int)lcd.Top
            });
        }
        catch { }
    }

    static Icon LoadIcon()
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
            return new Icon(s, SystemInformation.SmallIconSize);
    }

    public void Dispose() { Stats.Save(); icon.Visible = false; icon.Dispose(); }
}

// Gelen tuşu sayar ve hangi sesin çalınacağına karar verir.
class Typist
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vk);
    static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }

    const int Back = 0x08, Delete = 0x2E, Ctrl = 0x11, Alt = 0x12;
    readonly Player player;
    readonly Stats stats;
    DateTime selectedAll, closedAt;
    int effectKey;

    public Typist(Player player, Stats stats) { this.player = player; this.stats = stats; }

    public void Press(int vk, int scan)
    {
        bool ctrl = Down(Ctrl) && !Down(Alt); // AltGr, Ctrl+Alt olarak gelir; kısayol sayılmaz
        stats.Press(vk, ctrl);
        var effect = Detect(vk, ctrl);
        if (!player.Effects || effect == Fx.None) { player.Press(vk, scan); return; }
        effectKey = vk;
        player.Play(effect);
    }

    public void Release(int vk)
    {
        if (vk == effectKey) effectKey = 0; else player.Release(vk);
    }

    // Pencere X ile, Alt+F4 ile ya da menüden kapansa da gelir.
    public void AppClosed()
    {
        if (!player.Effects || (DateTime.UtcNow - closedAt).TotalMilliseconds < 400) return;
        closedAt = DateTime.UtcNow;
        player.Play(Fx.Door);
    }

    Fx Detect(int vk, bool ctrl)
    {
        if (vk == 0x10 || vk == Ctrl || vk == Alt) return Fx.None;
        // Ctrl+A'dan hemen sonra silmek "her şeyi silmek" sayılır.
        bool all = (DateTime.UtcNow - selectedAll).TotalSeconds < 8;
        if (ctrl && vk == 'A') { selectedAll = DateTime.UtcNow; return Fx.None; }
        if (ctrl && vk == 'C') return Fx.Copy; // kopyalamak seçimi bozmaz
        selectedAll = DateTime.MinValue;
        if (all && (vk == Back || vk == Delete || ctrl && vk == 'X')) return Fx.Shred;
        if (vk == Back) return Fx.Erase;
        if (ctrl && vk == 'V') return Fx.Paste;
        if (ctrl && vk == 'Z') return Fx.Undo;
        if (ctrl && vk == 'S') return Fx.Save;
        return Fx.None;
    }
}

// Raw Input kullanır: yazmayı yavaşlatamaz, tuşları engellemez.
class KeyListener : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct RawDevice { public ushort Page, Usage; public uint Flags; public IntPtr Target; }

    [StructLayout(LayoutKind.Sequential)]
    struct RawKeyboard
    {
        public uint Type, Size; public IntPtr Device, WParam;
        public ushort MakeCode, Flags, Reserved, VKey;
        public uint Message, Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(RawDevice[] d, uint count, uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr h, uint cmd, out RawKeyboard data, ref uint size, uint headerSize);

    [DllImport("user32.dll")]
    static extern bool RegisterShellHookWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int RegisterWindowMessage(string name);

    const int WM_INPUT = 0xFF, HSHELL_WINDOWDESTROYED = 2;
    readonly int shellHook = RegisterWindowMessage("SHELLHOOK");
    readonly Action<int, int> onPress;
    readonly Action<int> onRelease;
    readonly Action onAppClosed;
    readonly Dictionary<int, int> held = new Dictionary<int, int>();

    public KeyListener(Action<int, int> onPress, Action<int> onRelease, Action onAppClosed)
    {
        this.onAppClosed = onAppClosed;
        this.onPress = onPress;
        this.onRelease = onRelease;
        CreateHandle(new CreateParams { Caption = "TusSesi" });
        var d = new[] { new RawDevice { Page = 1, Usage = 6, Flags = 0x100 /* INPUTSINK */, Target = Handle } };
        if (!RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RawDevice))))
            throw new System.ComponentModel.Win32Exception();
        RegisterShellHookWindow(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT)
        {
            RawKeyboard k;
            uint size = (uint)Marshal.SizeOf(typeof(RawKeyboard));
            uint got = GetRawInputData(m.LParam, 0x10000003, out k, ref size, (uint)(8 + 2 * IntPtr.Size));
            if (got != uint.MaxValue && k.Type == 1 && k.VKey != 0xFF) Handle_(k);
        }
        else if (m.Msg == shellHook && (int)m.WParam == HSHELL_WINDOWDESTROYED) onAppClosed();
        base.WndProc(ref m);
    }

    void Handle_(RawKeyboard k)
    {
        int key = k.VKey | ((k.Flags & 6) << 8);
        if ((k.Flags & 1) != 0) { if (held.Remove(key)) onRelease(k.VKey); return; }
        // Basılı tutunca oluşan tekrarlar ses çıkarmaz. Süre sınırı, bırakma olayı
        // kaçırılırsa (ör. Win+L) tuşun sessiz kalmasını önler.
        int now = Environment.TickCount, last;
        bool repeat = held.TryGetValue(key, out last) && unchecked(now - last) < 1200;
        held[key] = now;
        if (!repeat) onPress(k.VKey, k.MakeCode | ((k.Flags & 6) << 7));
    }

    public void Dispose() { DestroyHandle(); }
}

// WASAPI ile düşük gecikmeli, üst üste binebilen çalma.
class Player : IDisposable
{
    const int Rate = 48000, IdleMs = 30000, MaxVoices = 32;

    class Voice { public float[] Data; public double Pos, Step; public float Gain; public bool Long, Cut; }

    readonly float[] sample; // stereo, 48 kHz
    readonly Dictionary<int, float[]> keySounds = new Dictionary<int, float[]>(), effects = new Dictionary<int, float[]>();
    readonly List<Voice> voices = new List<Voice>();
    readonly AutoResetEvent wake = new AutoResetEvent(false), bufferReady = new AutoResetEvent(false);
    readonly Random random = new Random();
    readonly Thread thread;
    volatile bool quit;
    volatile int lastPlay;
    public static readonly string[] SoundNames = { "Punch", "Blue", "Red", "Green", "Daktilo", "Melodik", "Hacker" };
    public const int Punch = 0, Blue = 1, Red = 2, Green = 3, Typewriter = 4, Melodic = 5, Hacker = 6;
    volatile int sound = Punch;
    volatile bool effectsOn;

    // LCD için son sesin dalga biçimi: her sütun 10 ms, ses düzeyinden bağımsız.
    public const int WaveStep = 480;
    public readonly float[] WaveMin = new float[256], WaveMax = new float[256];
    public volatile int WaveCount;
    float waveLo, waveHi;
    int waveFrames;

    public volatile bool Enabled = true;
    public volatile float Volume = 0.7f;

    public Player(float[] sample)
    {
        this.sample = sample;
        lastPlay = Environment.TickCount;
        thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public int Sound { get { return sound; } set { sound = value; Prepare(); } }
    public bool Effects { get { return effectsOn; } set { effectsOn = value; Prepare(); } }

    // Uzun sesleri önceden üretir ki ilk basışta gecikmesin.
    void Prepare()
    {
        lock (keySounds) keySounds.Clear();
        int s = sound;
        bool fx = effectsOn;
        ThreadPool.QueueUserWorkItem(delegate
        {
            if (s >= Typewriter) foreach (int vk in new[] { 0x0D, 0x20, 0x08, 0x46 }) KeySound(s, vk, 0x21, false);
            if (fx) foreach (Fx e in Enum.GetValues(typeof(Fx))) if (e != Fx.None) EffectSound(e);
        });
    }

    float[] KeySound(int s, int vk, int scan, bool release)
    {
        int degree = s == Melodic ? Sounds.Degree(vk, scan) : 0;
        int id = (s == Melodic ? degree + 64 : vk) | s << 16 | (release ? 1 << 24 : 0);
        return Cached(keySounds, id, () =>
            s == Typewriter ? Sounds.Typewriter(vk) : s == Melodic ? Sounds.Note(degree) : s == Hacker ? Sounds.Hacker(vk) : Render(sample, vk, s, release));
    }

    float[] EffectSound(Fx e) { return Cached(effects, (int)e, () => Sounds.Render(e)); }

    static float[] Cached(Dictionary<int, float[]> cache, int id, Func<float[]> make)
    {
        float[] data;
        lock (cache) if (cache.TryGetValue(id, out data)) return data;
        data = make();
        lock (cache) cache[id] = data;
        return data;
    }

    public void Press(int vk, int scan)
    {
        if (!Enabled) return;
        // Notanın perdesi bozulmasın diye melodikte hız oynatılmaz.
        Start(KeySound(sound, vk, scan, false), sound == Melodic ? 0 : 0.02, sound == Typewriter && vk == 0x0D);
    }

    // Yalnızca klikli switch'ler tuş bırakılırken de ses çıkarır.
    public void Release(int vk) { if (Enabled && (sound == Blue || sound == Green)) Start(KeySound(sound, vk, 0, true), 0.02, false); }

    public void Play(Fx e) { if (Enabled) Start(EffectSound(e), 0.02, true); }

    // Seçilen sesi kısaca dinletir.
    public void Preview()
    {
        switch (sound)
        {
            case Typewriter: Sequence(110, Key(0x46, 0x21), Key(0x4A, 0x24), Key(0x4B, 0x25), Key(0x0D, 0x1C)); break;
            case Melodic: Sequence(150, Key(0x5A, 0x2C), Key(0x58, 0x2D), Key(0x43, 0x2E), Key(0x56, 0x2F), Key(0x42, 0x30), Key(0x0D, 0x1C)); break;
            case Hacker: Sequence(90, Key(0x46, 0x21), Key(0x4A, 0x24), Key(0x4B, 0x25), Key(0x0D, 0x1C)); break;
            default: Sequence(90, Key(0x46, 0x21), () => Release(0x46)); break;
        }
    }

    Action Key(int vk, int scan) { return () => Press(vk, scan); }

    static void Sequence(int ms, params Action[] steps)
    {
        int next = 1;
        steps[0]();
        var t = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += delegate { if (next < steps.Length) steps[next++](); else t.Stop(); };
        t.Start();
    }

    // exclusive: uzun efektler üst üste binmez, yenisi öncekini keser.
    void Start(float[] data, double vary, bool exclusive)
    {
        lock (voices)
        {
            if (exclusive) foreach (var v in voices) if (v.Long) v.Cut = true;
            if (voices.Count >= MaxVoices) voices.RemoveAt(0);
            voices.Add(new Voice
            {
                // Aynı tuşun her basışı da çok hafif farklı.
                Data = data, Step = 1 + (random.NextDouble() - 0.5) * vary,
                Gain = (float)(0.9 + random.NextDouble() * 0.1), Long = exclusive
            });
        }
        lastPlay = Environment.TickCount;
        wake.Set();
    }

    static double Spread(int key, double ratio) { return key * ratio % 1.0; }

    // Tuşa özel ses: ton, parlaklık ve sönme süresi tuş koduna göre değişir, hep aynı kalır.
    static float[] Render(float[] src, int key, int sw, bool release)
    {
        double pitch = 0.85 + 0.55 * Spread(key, 0.6180339887);
        double bright = 0.4 + 1.4 * Spread(key, 0.7548776662);
        double decay = 0.025 + 0.055 * Spread(key, 0.5698402910);
        switch (key) // büyük tuşlar: kalın, boğuk ve uzun
        {
            case 0x20: pitch = 0.50; bright = 0.30; decay = 0.110; break; // boşluk
            case 0x0D: pitch = 0.60; bright = 0.65; decay = 0.095; break; // enter
            case 0x08: pitch = 0.68; bright = 1.10; decay = 0.080; break; // silme
            case 0x10: pitch = 0.64; bright = 0.35; decay = 0.070; break; // shift
            case 0x14: pitch = 0.74; bright = 0.50; decay = 0.065; break; // caps lock
            case 0x09: pitch = 0.78; bright = 0.90; decay = 0.060; break; // tab
        }
        // Switch karakteri: vuruşun rengi, klik (gecikmeli vuruşun önünde) ve genel güç.
        double clickHz = 0, clickDecay = 0, body = 1, level = 0.9, cutoff = 1800;
        switch (sw)
        {
            case Blue: clickHz = 4300 * Math.Sqrt(pitch); clickDecay = 0.0035; body = 0.55; level = 0.85; pitch *= 1.12; decay *= 0.55; break;
            case Green: clickHz = 2700 * Math.Sqrt(pitch); clickDecay = 0.006; body = 0.8; level = 0.95; pitch *= 0.8; decay *= 0.8; break;
            case Red: level = 0.6; pitch *= 0.75; bright *= 0.08; decay *= 0.6; cutoff = 800; break;
        }
        int delay = clickHz > 0 ? (int)(0.007 * Rate) : 0;
        if (release) { body = 0; level *= 0.4; clickHz *= 1.15; }
        int last = src.Length / 2 - 1, n = (int)(last / pitch) + delay;
        var o = new float[n * 2];
        double a = 1 - Math.Exp(-2 * Math.PI * cutoff / Rate);
        float peak = 0;
        for (int c = 0; c < 2; c++)
        {
            double low = 0;
            for (int i = 0; i < n; i++)
            {
                double pos = Math.Max(0, i - delay) * pitch;
                int p = Math.Min((int)pos, last - 1);
                double f = pos - p, x = i < delay ? 0 : src[2 * p + c] * (1 - f) + src[2 * p + 2 + c] * f;
                low += a * (x - low);
                double fade = Math.Min(1, (n - 1 - i) / 480.0);
                float y = (float)((low + bright * (x - low)) * Math.Exp(-Math.Max(0, i - delay) / (decay * Rate)) * fade);
                o[2 * i + c] = y;
                peak = Math.Max(peak, Math.Abs(y));
            }
        }
        if (clickHz > 0) peak = AddClick(o, peak, (float)body, clickHz, clickDecay);
        if (peak > 0) for (int i = 0; i < o.Length; i++) o[i] *= (float)level / peak;
        return o;
    }

    // Vuruşu "body" oranına indirip önüne kısa, sönen bir metal klik ekler; yeni tepe değerini döndürür.
    static float AddClick(float[] o, float peak, float body, double hz, double decay)
    {
        float max = 0;
        for (int i = 0; i < o.Length / 2; i++)
        {
            double t = i / (double)Rate, w = 2 * Math.PI * hz * t;
            double click = (0.6 * Math.Sin(w) + 0.35 * Math.Sin(w * 1.63) + 0.2 * Math.Sin(w * 2.41)) * Math.Exp(-t / decay);
            for (int c = 0; c < 2; c++)
            {
                float y = o[2 * i + c] / peak * body + (float)click;
                o[2 * i + c] = y;
                max = Math.Max(max, Math.Abs(y));
            }
        }
        return max;
    }

    void Run()
    {
        uint task = 0;
        AvSetMmThreadCharacteristics("Pro Audio", ref task);
        while (!quit)
        {
            try { Session(); }
            catch (Exception)
            {
                // Aygıt çıkarıldı ya da yok: eski sesleri at, kısa süre sonra yeniden dene.
                lock (voices) voices.Clear();
                Thread.Sleep(500);
            }
        }
    }

    static string DefaultId(IMMDeviceEnumerator en, out IMMDevice dev)
    {
        string id;
        en.GetDefaultAudioEndpoint(0, 0, out dev);
        dev.GetId(out id);
        return id;
    }

    void Session()
    {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice dev, probe;
        string id = DefaultId(en, out dev);
        Guid iid = typeof(IAudioClient).GUID;
        object o;
        dev.Activate(ref iid, 23, IntPtr.Zero, out o);
        var client = (IAudioClient)o;
        try
        {
            var fmt = new WaveFormat { Tag = 3, Channels = 2, Rate = Rate, BytesPerSec = Rate * 8, Align = 8, Bits = 32 };
            // EVENTCALLBACK | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY
            client.Initialize(0, 0x40000 | unchecked((int)0x80000000) | 0x8000000, 0, 0, ref fmt, IntPtr.Zero);
            client.SetEventHandle(bufferReady.SafeWaitHandle.DangerousGetHandle());
            int size; long period, min;
            client.GetBufferSize(out size);
            client.GetDevicePeriod(out period, out min);
            int target = Math.Min(size, (int)(period * Rate / 10000000) * 2);
            iid = typeof(IAudioRenderClient).GUID;
            client.GetService(ref iid, out o);
            var render = (IAudioRenderClient)o;
            var mix = new float[size * 2];

            while (!quit)
            {
                Fill(client, render, mix, target);
                client.Start();
                int checkedAt = Environment.TickCount;
                while (!quit && unchecked(Environment.TickCount - lastPlay) < IdleMs)
                {
                    if (!bufferReady.WaitOne(2000)) throw new TimeoutException();
                    Fill(client, render, mix, target);
                    if (unchecked(Environment.TickCount - checkedAt) > 2000)
                    {
                        checkedAt = Environment.TickCount;
                        if (DefaultId(en, out probe) != id) return;
                    }
                }
                // Uzun süre yazılmazsa akışı durdur; yoksa bilgisayarın uykuya geçmesini engeller.
                client.Stop();
                client.Reset();
                if (quit) return;
                wake.WaitOne();
                if (DefaultId(en, out probe) != id) return;
            }
        }
        finally
        {
            try { client.Stop(); } catch { }
            Marshal.ReleaseComObject(client);
        }
    }

    void Fill(IAudioClient client, IAudioRenderClient render, float[] mix, int target)
    {
        int padding;
        client.GetCurrentPadding(out padding);
        int frames = target - padding;
        if (frames <= 0) return;
        Array.Clear(mix, 0, frames * 2);
        lock (voices)
        {
            foreach (var v in voices)
            {
                float[] sample = v.Data;
                int last = sample.Length / 2 - 1;
                for (int i = 0; i < frames && v.Pos < last; i++, v.Pos += v.Step)
                {
                    int p = (int)v.Pos;
                    if (v.Cut && (v.Gain *= 0.995f) < 0.001f) { v.Pos = last; break; }
                    float f = (float)(v.Pos - p), g = v.Gain;
                    mix[2 * i] += g * (sample[2 * p] * (1 - f) + sample[2 * p + 2] * f);
                    mix[2 * i + 1] += g * (sample[2 * p + 1] * (1 - f) + sample[2 * p + 3] * f);
                }
            }
            voices.RemoveAll(v => v.Pos >= v.Data.Length / 2 - 1);
        }
        float volume = Volume;
        for (int i = 0; i < frames; i++)
        {
            float l = Soft(mix[2 * i]), r = Soft(mix[2 * i + 1]), mono = (l + r) / 2;
            waveLo = Math.Min(waveLo, mono);
            waveHi = Math.Max(waveHi, mono);
            if (++waveFrames == WaveStep)
            {
                WaveMin[WaveCount & 255] = waveLo;
                WaveMax[WaveCount & 255] = waveHi;
                WaveCount++;
                waveFrames = 0;
                waveLo = waveHi = 0;
            }
            mix[2 * i] = l * volume;
            mix[2 * i + 1] = r * volume;
        }
        IntPtr buf;
        render.GetBuffer(frames, out buf);
        Marshal.Copy(mix, 0, buf, frames * 2);
        render.ReleaseBuffer(frames, 0);
    }

    // Üst üste binen sesler cızırdamasın diye tepeleri yumuşatır.
    static float Soft(float x)
    {
        float a = Math.Abs(x);
        return a < 0.7f ? x : Math.Sign(x) * (0.7f + 0.3f * (float)Math.Tanh((a - 0.7f) / 0.3f));
    }

    public void Dispose()
    {
        quit = true;
        wake.Set();
        thread.Join(1500);
    }

    [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr AvSetMmThreadCharacteristics(string name, ref uint index);
}

[StructLayout(LayoutKind.Sequential, Pack = 2)]
struct WaveFormat { public short Tag, Channels; public int Rate, BytesPerSec; public short Align, Bits, Extra; }

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
class MMDeviceEnumerator { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
    void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    void OpenPropertyStore(int access, out IntPtr store);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}

[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    void Initialize(int mode, int flags, long duration, long period, ref WaveFormat fmt, IntPtr session);
    void GetBufferSize(out int frames);
    void GetStreamLatency(out long latency);
    void GetCurrentPadding(out int frames);
    [PreserveSig] int IsFormatSupported(int mode, IntPtr fmt, out IntPtr closest);
    void GetMixFormat(out IntPtr fmt);
    void GetDevicePeriod(out long def, out long min);
    void Start();
    void Stop();
    void Reset();
    void SetEventHandle(IntPtr h);
    void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}

[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioRenderClient
{
    void GetBuffer(int frames, out IntPtr data);
    void ReleaseBuffer(int frames, int flags);
}
