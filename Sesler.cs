// Kodla üretilen sesler: daktilo, melodik teller, hacker ve kısayol efektleri. Kayıt kullanılmaz.
using System;

enum Fx { None, Copy, Paste, Undo, Save, Erase, Shred, Door }

// Üzerine gürültü, ton ve çınlama eklenen boş bir ses parçası (stereo, 48 kHz).
class Clip
{
    public const int Rate = 48000;
    readonly float[] data;
    readonly Random rnd;

    public Clip(double seconds, int seed) { data = new float[(int)(seconds * Rate) * 2]; rnd = new Random(seed); }

    // Zarflar: u, sesin başından sonuna 0..1.
    public static double Hit(double u) { return Math.Exp(-6 * u); }
    public static double Swell(double u) { return Math.Sin(Math.PI * u); }
    public static double Hold(double u) { return Math.Min(1, Math.Min(u, 1 - u) * 12); }

    void Add(int i, double v, double pan)
    {
        if (i < 0 || 2 * i + 1 >= data.Length) return;
        data[2 * i] += (float)(v * (1 - Math.Max(0, pan)));
        data[2 * i + 1] += (float)(v * (1 + Math.Min(0, pan)));
    }

    // Bant geçiren süzgeçten geçen gürültü; merkez frekansı hz0'dan hz1'e kayar.
    public Clip Noise(double at, double dur, double hz0, double hz1, double q, double amp, Func<double, double> env, double pan = 0)
    {
        double s1 = 0, s2 = 0, k = 1 / q;
        int n = (int)(dur * Rate), start = (int)(at * Rate);
        for (int i = 0; i < n; i++)
        {
            double u = i / (double)n, g = Math.Tan(Math.PI * Math.Min(hz0 * Math.Pow(hz1 / hz0, u), 18000) / Rate);
            double x = rnd.NextDouble() * 2 - 1;
            double a = 1 / (1 + g * (g + k)), band = a * (s1 + g * (x - s2)), low = s2 + g * band;
            s1 = 2 * band - s1;
            s2 = 2 * low - s2;
            Add(start + i, band * k * amp * Math.Sqrt(q) * 3 * env(u), pan);
        }
        return this;
    }

    // Sönen sinüs: metal, tahta ve zil çınlaması.
    public Clip Ring(double at, double hz, double decay, double amp, double pan = 0)
    {
        int n = (int)(decay * 7 * Rate), start = (int)(at * Rate);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            Add(start + i, amp * Math.Min(1, t / 0.0004) * Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-t / decay), pan);
        }
        return this;
    }

    // Frekansı kayan ton; harmonics 1 ise sinüs, fazlası testere dişine yaklaşır (odd: kare dalga).
    public Clip Tone(double at, double dur, double hz0, double hz1, double amp, int harmonics, bool odd, Func<double, double> env, double pan = 0)
    {
        int n = (int)(dur * Rate), start = (int)(at * Rate);
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double u = i / (double)n, hz = hz0 * Math.Pow(hz1 / hz0, u), v = 0;
            phase += 2 * Math.PI * hz / Rate;
            for (int h = 1; h <= harmonics; h += odd ? 2 : 1) if (hz * h < 16000) v += Math.Sin(phase * h) / h;
            Add(start + i, amp * v * env(u), pan);
        }
        return this;
    }

    // Çekilmiş tel (Karplus-Strong).
    public Clip Pluck(double at, double hz, double seconds, double amp, double pan)
    {
        const double blend = 0.35;
        double period = Rate / hz - blend;
        int n = (int)(period - 0.1), start = (int)(at * Rate), count = (int)(seconds * Rate);
        double frac = period - n, c = (1 - frac) / (1 + frac), loss = Math.Pow(10, -3 / (hz * seconds));
        var raw = new double[n];
        double lp = 0, mean = 0;
        for (int i = 0; i < n; i++) { lp += 0.55 * (rnd.NextDouble() * 2 - 1 - lp); raw[i] = lp; mean += lp / n; }
        var line = new double[n];
        int pluck = Math.Max(1, (int)(n * 0.14)); // telin ucuna yakın çekiş: kanun parlaklığı
        for (int i = 0; i < n; i++) line[i] = raw[i] - raw[(i + n - pluck) % n];
        double prev = 0, apIn = 0, apOut = 0;
        for (int i = 0; i < count; i++)
        {
            double x = line[i % n];
            Add(start + i, x * amp * Math.Min(1, (count - i) / 2400.0), pan);
            double f = loss * ((1 - blend) * x + blend * prev);
            prev = x;
            apOut = c * f + apIn - c * apOut;
            apIn = f;
            line[i % n] = apOut;
        }
        return this;
    }

    public float[] Done(double level)
    {
        float peak = 0;
        foreach (float v in data) peak = Math.Max(peak, Math.Abs(v));
        int n = data.Length / 2;
        for (int i = 0; i < data.Length; i++)
            data[i] *= (float)(level / Math.Max(peak, 1e-6) * Math.Min(1, (n - 1 - i / 2) / 240.0));
        return data;
    }
}

static class Sounds
{
    static double Spread(int key, double ratio) { return key * ratio % 1.0; }

    // ---- Daktilo ----

    public static float[] Typewriter(int vk)
    {
        double p = 0.94 + 0.12 * Spread(vk, 0.6180339887), pan = (Spread(vk, 0.7548776662) - 0.5) * 0.3;
        switch (vk)
        {
            case 0x0D: return Carriage();
            case 0x20: // boşluk: şaryo bir diş ilerler
                return new Clip(0.2, 1).Ring(0, 150, 0.03, 1).Noise(0, 0.03, 900, 500, 1, 0.8, Clip.Hit)
                    .Noise(0.035, 0.012, 3500, 2500, 2, 0.7, Clip.Hit).Ring(0.035, 2300, 0.008, 0.3).Done(0.65);
            case 0x08:
                return new Clip(0.2, 2).Ring(0, 210, 0.025, 0.7).Noise(0, 0.02, 2200, 1200, 1.2, 0.8, Clip.Hit)
                    .Noise(0.05, 0.014, 3000, 2000, 2, 0.9, Clip.Hit).Ring(0.05, 1500, 0.012, 0.4).Done(0.7);
            case 0x10: case 0x14: // shift: sepet kalkar
                return new Clip(0.22, 3).Ring(0, 110, 0.04, 1).Ring(0.004, 620, 0.02, 0.4)
                    .Noise(0, 0.05, 700, 400, 0.8, 0.9, Clip.Hit).Ring(0.01, 1750, 0.03, 0.15).Done(0.6);
        }
        // Kol hareketi, ardından harfin silindire çarpması, sonra kolun geri düşmesi.
        return new Clip(0.22, vk)
            .Noise(0, 0.008, 2500, 3500, 1, 0.25, Clip.Hit, pan)
            .Noise(0.009, 0.022, 4200 * p, 1800 * p, 0.8, 1.5, Clip.Hit, pan)
            .Ring(0.009, 185 * p, 0.022, 0.9, pan)
            .Ring(0.009, 1240 * p, 0.012, 0.5, pan).Ring(0.009, 2870 * p, 0.016, 0.35, pan).Ring(0.009, 4630 * p, 0.010, 0.25, pan)
            .Noise(0.07, 0.012, 2600 * p, 1600 * p, 1.5, 0.3, Clip.Hit, pan).Ring(0.07, 830 * p, 0.012, 0.12, pan)
            .Done(0.85);
    }

    // "Ding", şaryonun mandalları sayarak geri kayması ve sonda durması.
    static float[] Carriage()
    {
        var c = new Clip(2.0, 13);
        c.Ring(0, 2093, 0.42, 0.9).Ring(0, 2101, 0.36, 0.4).Ring(0, 5650, 0.14, 0.3).Ring(0, 8900, 0.05, 0.15)
            .Noise(0, 0.004, 5000, 5000, 1, 0.5, Clip.Hit);
        c.Noise(0.24, 0.5, 1100, 1900, 0.9, 0.22, Clip.Swell);
        double t = 0.24;
        for (int i = 0; t < 0.73; i++)
        {
            double pan = -0.35 + 0.7 * (t - 0.24) / 0.5;
            c.Noise(t, 0.006, 3600 + i % 3 * 300, 2600, 2, 0.5, Clip.Hit, pan).Ring(t, 1900 + i % 2 * 160, 0.005, 0.2, pan);
            t += 0.024 - 0.010 * Math.Sin(Math.PI * Math.Min(1, (t - 0.24) / 0.5));
        }
        c.Ring(0.75, 120, 0.05, 1, 0.3).Ring(0.75, 540, 0.025, 0.5, 0.3).Noise(0.75, 0.035, 2400, 900, 0.8, 1.2, Clip.Hit, 0.3);
        return c.Done(0.85);
    }

    // ---- Melodik: kanun benzeri tel; dizi (Hicaz) 53 komaya göre yazılıdır ----

    static readonly int[] Scale = { 0, 5, 17, 22, 31, 39, 44 };
    public const int Chord = 100;

    // Tuşun klavyedeki yeri → dizinin kaçıncı perdesi. Sağa ve yukarı gittikçe tizleşir.
    public static int Degree(int vk, int scan)
    {
        switch (vk)
        {
            case 0x0D: return Chord;                        // enter: cümle karara bağlanır
            case 0x20: return -7;                           // boşluk: pes karar sesi
            case 0x08: return -1;                           // silme: yeden
            case 0x10: case 0x11: case 0x12: return -3;     // shift, ctrl, alt: pes güçlü
        }
        if (scan >= 0x02 && scan <= 0x0D) return 7 + scan - 0x02;
        if (scan >= 0x10 && scan <= 0x1B) return 4 + scan - 0x10;
        if (scan >= 0x1E && scan <= 0x28) return 2 + scan - 0x1E;
        if (scan >= 0x2C && scan <= 0x35) return scan - 0x2C;
        return scan * 5 % 7;
    }

    public static double Frequency(int degree)
    {
        int octave = (int)Math.Floor(degree / 7.0);
        return 220 * Math.Pow(2, octave + Scale[degree - 7 * octave] / 53.0);
    }

    public static float[] Note(int degree)
    {
        var c = new Clip(1.9, degree + 50);
        if (degree == Chord)
        {
            int i = 0;
            foreach (int d in new[] { -7, 0, 4, 7 }) String(c, 0.045 * i++, Frequency(d), 0.8);
            return c.Done(0.75);
        }
        String(c, 0, Frequency(degree), 1);
        return c.Done(degree < 0 ? 0.6 : 0.55);
    }

    // Kanunda her perde üç telle çalınır; teller kıl payı farklı akortludur.
    static void String(Clip c, double at, double hz, double amp)
    {
        double len = Math.Min(1.8, 1.9 - at) * Math.Min(1, Math.Pow(440 / hz, 0.35));
        c.Pluck(at, hz, len, amp, 0).Pluck(at + 0.001, hz * 1.0009, len, amp * 0.7, -0.5).Pluck(at + 0.002, hz * 0.9992, len, amp * 0.7, 0.5);
        c.Noise(at, 0.006, 3500, 2500, 1, amp * 0.12, Clip.Hit);
    }

    // ---- Hacker ----

    public static float[] Hacker(int vk)
    {
        switch (vk)
        {
            case 0x0D: // komut kabul edildi
                return new Clip(0.5, 4).Tone(0, 0.06, 660, 660, 0.5, 5, true, Clip.Hold).Tone(0.065, 0.06, 990, 990, 0.5, 5, true, Clip.Hold)
                    .Tone(0.13, 0.2, 1320, 1320, 0.5, 5, true, Clip.Hit).Tone(0.13, 0.35, 110, 45, 1, 1, false, Clip.Hit).Done(0.6);
            case 0x08: // veri silindi
                return new Clip(0.14, 5).Tone(0, 0.1, 1500, 280, 0.6, 7, true, Clip.Hold).Noise(0, 0.1, 5000, 1200, 2, 0.3, Clip.Hit).Done(0.45);
            case 0x20:
                return new Clip(0.16, 6).Tone(0, 0.12, 160, 70, 1, 3, false, Clip.Hit).Noise(0, 0.005, 6000, 6000, 1, 0.5, Clip.Hit).Done(0.6);
            case 0x1B: // erişim reddedildi
                return new Clip(0.34, 7).Tone(0, 0.12, 196, 196, 0.7, 11, true, Clip.Hold).Tone(0.15, 0.17, 147, 147, 0.7, 11, true, Clip.Hold).Done(0.5);
        }
        double[] scale = { 1, 1.189207, 1.334840, 1.498307, 1.781797 };
        int step = (int)(Spread(vk, 0.6180339887) * 10);
        double hz = 784 * scale[step % 5] * (step >= 5 ? 2 : 1), pan = (Spread(vk, 0.5698402910) - 0.5) * 0.5;
        var c = new Clip(0.13, vk).Noise(0, 0.003, 7500, 7500, 1, 0.7, Clip.Hit, pan).Tone(0, 0.03, 190, 80, 0.5, 1, false, Clip.Hit, pan);
        switch (vk % 3)
        {
            case 0: c.Tone(0.003, 0.05, hz, hz, 0.45, 5, true, Clip.Hit, pan); break;
            case 1: c.Tone(0.003, 0.022, hz, hz, 0.4, 5, true, Clip.Hold, pan).Tone(0.036, 0.03, hz * 1.5, hz * 1.5, 0.35, 3, true, Clip.Hit, pan); break;
            default: c.Tone(0.003, 0.055, hz * 1.6, hz * 0.8, 0.45, 3, true, Clip.Hit, pan); break;
        }
        return c.Done(0.45);
    }

    // ---- Masaüstü Ses Efektleri ----

    public static float[] Render(Fx e)
    {
        Clip c;
        switch (e)
        {
            case Fx.Copy: // tarayıcı ışığı gidip gelir
                c = new Clip(1.15, 21);
                c.Noise(0, 0.01, 2500, 1800, 1, 0.8, Clip.Hit).Ring(0, 300, 0.015, 0.5);
                c.Tone(0.05, 1.0, 100, 100, 0.09, 8, false, Clip.Hold);
                c.Tone(0.08, 0.6, 420, 760, 0.2, 4, false, Clip.Hold, -0.2).Noise(0.08, 0.6, 1300, 2600, 1.2, 0.35, Clip.Swell, -0.2);
                c.Noise(0.69, 0.02, 900, 600, 1, 0.5, Clip.Hit);
                c.Tone(0.71, 0.33, 980, 620, 0.18, 4, false, Clip.Hold, 0.2).Noise(0.71, 0.33, 2800, 1500, 1.2, 0.28, Clip.Swell, 0.2);
                c.Ring(1.05, 170, 0.02, 0.5).Noise(1.05, 0.02, 1500, 900, 1, 0.4, Clip.Hit);
                return c.Done(0.65);
            case Fx.Paste: // kâğıt merdanelerden çıkıp tepsiye düşer
                c = new Clip(0.95, 22);
                c.Tone(0, 0.6, 130, 130, 0.09, 8, false, Clip.Hold).Noise(0, 0.02, 1200, 800, 1, 0.8, Clip.Hit);
                for (double t = 0.04; t < 0.55; t += 0.03) c.Noise(t, 0.012, 2300, 1700, 1.5, 0.3, Clip.Hit, 0.15);
                c.Noise(0.06, 0.5, 2600, 5200, 0.8, 0.55, Clip.Swell);
                c.Noise(0.6, 0.12, 3200, 900, 0.7, 0.9, Clip.Hit, 0.2).Ring(0.61, 130, 0.03, 0.5).Noise(0.7, 0.1, 4500, 2500, 1, 0.18, Clip.Hit, 0.2);
                return c.Done(0.65);
            case Fx.Undo: // kaset geri sarar: tuş, hızlanan cıvıltı, duruş
                c = new Clip(0.95, 23);
                c.Ring(0, 240, 0.02, 0.9).Noise(0, 0.015, 2600, 1400, 1, 1, Clip.Hit);
                c.Noise(0.05, 0.72, 2200, 4200, 2, 0.16, Clip.Hold).Tone(0.05, 0.72, 160, 310, 0.12, 6, false, Clip.Hold);
                var r = new Random(5);
                for (double t = 0.06; t < 0.75;)
                {
                    double d = 0.018 + r.NextDouble() * 0.03, u = (t - 0.06) / 0.7, hz = (900 + 1500 * u) * (0.7 + 0.8 * r.NextDouble());
                    c.Tone(t, d, hz, hz * (0.7 + 0.8 * r.NextDouble()), 0.32, 3, false, Clip.Swell, r.NextDouble() * 0.6 - 0.3);
                    t += d * (0.8 + 0.5 * r.NextDouble());
                }
                c.Ring(0.79, 170, 0.03, 1).Ring(0.79, 900, 0.012, 0.4).Noise(0.79, 0.02, 2200, 900, 1, 1, Clip.Hit);
                return c.Done(0.65);
            case Fx.Save: // ıstampaya hafif, kâğıda sert vuruş
                return new Clip(0.6, 24)
                    .Ring(0, 190, 0.018, 0.3).Noise(0, 0.03, 900, 500, 0.8, 0.3, Clip.Hit)
                    .Ring(0.17, 78, 0.07, 1.3).Ring(0.17, 165, 0.04, 0.8).Ring(0.17, 410, 0.018, 0.5).Ring(0.17, 930, 0.010, 0.3)
                    .Noise(0.17, 0.05, 1900, 500, 0.7, 1.4, Clip.Hit).Noise(0.36, 0.05, 2600, 3600, 1.5, 0.08, Clip.Swell).Done(0.95);
            case Fx.Erase: // üç kısa silgi sürtmesi
                c = new Clip(0.3, 25);
                for (int i = 0; i < 3; i++)
                    c.Noise(i * 0.085, 0.085, i % 2 == 0 ? 1500 : 2500, i % 2 == 0 ? 2500 : 1500, 1.4, 1 - i * 0.2, Clip.Swell, i % 2 == 0 ? -0.2 : 0.2)
                        .Noise(i * 0.085, 0.085, 420, 420, 1.2, 0.35, Clip.Swell);
                return c.Done(0.4);
            case Fx.Shred: // motor, bıçak dişleri ve çıtırtı
                c = new Clip(1.8, 26);
                c.Tone(0, 0.25, 40, 92, 0.2, 10, false, u => u).Tone(0.25, 1.15, 92, 88, 0.2, 10, false, u => 1).Tone(1.4, 0.35, 88, 30, 0.2, 10, false, u => 1 - u);
                c.Noise(0.2, 1.15, 2400, 3000, 0.7, 0.55, u => Clip.Hold(u) * (0.55 + 0.45 * Math.Sin(2 * Math.PI * 46 * 1.15 * u)));
                var g = new Random(6);
                for (double t = 0.22; t < 1.33; t += 0.004 + g.NextDouble() * 0.014)
                    c.Noise(t, 0.005, 2500 + 4000 * g.NextDouble(), 2500, 2, 0.5 + 0.6 * g.NextDouble(), Clip.Hit, g.NextDouble() - 0.5);
                return c.Done(0.7);
            default: // kapı: gövde, pervaz, kilit dili ve odanın yankısı
                return new Clip(1.3, 27)
                    .Noise(0, 0.07, 500, 900, 0.8, 0.12, Clip.Swell)
                    .Ring(0.07, 62, 0.13, 1.5).Ring(0.07, 104, 0.08, 1).Ring(0.07, 235, 0.04, 0.6).Ring(0.07, 520, 0.02, 0.35)
                    .Noise(0.07, 0.09, 1400, 250, 0.6, 2.2, Clip.Hit)
                    .Noise(0.115, 0.012, 3200, 2200, 2, 0.7, Clip.Hit, 0.2).Ring(0.115, 1850, 0.015, 0.25, 0.2)
                    .Noise(0.15, 0.03, 700, 500, 1.5, 0.4, Clip.Hit, 0.1)
                    .Noise(0.08, 1.1, 650, 180, 0.6, 0.45, Clip.Hit, -0.3).Noise(0.09, 1.1, 500, 150, 0.6, 0.45, Clip.Hit, 0.3).Done(0.95);
        }
    }
}
