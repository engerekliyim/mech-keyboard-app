// Haftalık sayaçlar. Yalnızca adet tutulur; hangi harfe basıldığı ya da ne yazıldığı asla kaydedilmez.
// Hafta pazartesi başlar. Yeni haftada sayaçlar sıfırlanır; özeti gösterebilmek için yalnızca bir önceki hafta saklanır.
using System;
using System.IO;
using System.Linq;

class Week
{
    public DateTime Start;
    public int[] Days = new int[7], Hours = new int[24];
    public int Deletes, Copies, Undos, Saves;

    public int Total { get { return Days.Sum(); } }

    public string Write()
    {
        return Start.ToString("yyyy-MM-dd") + "|" + string.Join(",", Days) + "|" + string.Join(",", Hours) + "|" +
            string.Join(",", new[] { Deletes, Copies, Undos, Saves });
    }

    public static Week Read(string line)
    {
        var p = line.Split('|');
        var extra = p[3].Split(',').Select(int.Parse).ToArray();
        var w = new Week
        {
            Start = DateTime.ParseExact(p[0], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            Days = p[1].Split(',').Select(int.Parse).ToArray(), Hours = p[2].Split(',').Select(int.Parse).ToArray(),
            Deletes = extra[0], Copies = extra[1], Undos = extra[2], Saves = extra[3]
        };
        if (w.Days.Length != 7 || w.Hours.Length != 24) throw new FormatException();
        return w;
    }
}

class Stats
{
    readonly string path;
    readonly Func<DateTime> clock;
    Week current, last;
    bool dirty;

    public event Action WeekEnded;

    public Stats(string path, Func<DateTime> clock)
    {
        this.path = path;
        this.clock = clock;
        try
        {
            var lines = File.ReadAllLines(path);
            current = Week.Read(lines[0]);
            if (lines.Length > 1 && lines[1] != "") last = Week.Read(lines[1]);
        }
        catch { if (current == null) current = new Week { Start = Monday(clock()) }; }
    }

    public static Stats Open(string path) { return new Stats(path, () => DateTime.Now); }

    static DateTime Monday(DateTime d) { return d.Date.AddDays(-DayIndex(d)); }
    static int DayIndex(DateTime d) { return ((int)d.DayOfWeek + 6) % 7; }

    public Week Current { get { Roll(); return current; } }
    public Week Last { get { Roll(); return last; } }
    public int TodayIndex { get { return DayIndex(clock()); } }
    public int Today { get { return Current.Days[TodayIndex]; } }

    void Roll()
    {
        var monday = Monday(clock());
        if (current.Start == monday) return;
        bool worthShowing = current.Total > 0;
        if (worthShowing) last = current;
        current = new Week { Start = monday };
        dirty = true;
        Save();
        if (worthShowing && WeekEnded != null) WeekEnded();
    }

    public void Press(int vk, bool ctrl)
    {
        var w = Current;
        var now = clock();
        w.Days[DayIndex(now)]++;
        w.Hours[now.Hour]++;
        if (vk == 0x08 || vk == 0x2E) w.Deletes++;
        else if (ctrl && vk == 'C') w.Copies++;
        else if (ctrl && vk == 'Z') w.Undos++;
        else if (ctrl && vk == 'S') w.Saves++;
        dirty = true;
    }

    public void Save()
    {
        if (!dirty) return;
        try
        {
            // Önce yan dosyaya yaz: elektrik kesilse bile eski kayıt bozulmaz.
            File.WriteAllLines(path + ".yeni", new[] { current.Write(), last == null ? "" : last.Write() });
            if (File.Exists(path)) File.Replace(path + ".yeni", path, null); else File.Move(path + ".yeni", path);
            dirty = false;
        }
        catch { }
    }
}
