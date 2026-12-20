// Pupsomat – das Soundboard für peinliche Momente. Jeder Ton wird live berechnet, keine Sounddateien.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        UI.Init();
        string[] args = Environment.GetCommandLineArgs();
        int ex = Array.IndexOf(args, "--export");
        if (ex > 0)
        {
            // Alle Töne als WAV speichern, z. B. als Klingelton.
            Board b = new Board();
            System.IO.Directory.CreateDirectory(args[ex + 1]);
            foreach (Tile t in b.Tiles)
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(args[ex + 1], t.Title + ".wav"), Synth.Wav(t.Make()).ToArray());
            return;
        }
        Application.Run(new Board());
    }
}

static class Sounds
{
    static readonly Random R = new Random();
    const int Rate = Synth.Rate;

    // Ein-Pol-Tiefpass
    class LP { float y; public float K; public LP(float k) { K = k; } public float Run(float x) { y += (x - y) * K; return y; } }

    // Bandpass (Biquad), für Stimmen und Klatschen
    class BP
    {
        double a0, a1, a2, b1, b2, x1, x2, y1, y2;
        public BP(double f, double q)
        {
            double w = 2 * Math.PI * f / Rate, al = Math.Sin(w) / (2 * q), n = 1 + al;
            a0 = al / n; a1 = 0; a2 = -al / n; b1 = -2 * Math.Cos(w) / n; b2 = (1 - al) / n;
        }
        public float Run(float x)
        {
            double y = a0 * x + a1 * x1 + a2 * x2 - b1 * y1 - b2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return (float)y;
        }
    }

    static float[] Join(params float[][] parts)
    {
        List<float> all = new List<float>();
        foreach (float[] p in parts) all.AddRange(p);
        return all.ToArray();
    }

    static float[] Silence(double s) { return Synth.Buf(s); }

    static void Mix(float[] into, float[] what, double at, float gain)
    {
        int o = (int)(at * Rate);
        for (int i = 0; i < what.Length && o + i < into.Length; i++) into[o + i] += what[i] * gain;
    }

    public static float[] Fart(double len, double baseF, double wobble, bool sputter)
    {
        float[] s = Synth.Buf(len);
        LP lp = new LP(0.18f);
        double ph = 0, seed = R.NextDouble() * 10, gate = 1;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate, k = t / len;
            double f = baseF * (1 + wobble * Math.Sin(t * 2 * Math.PI * 4.3 + seed) + 0.12 * Math.Sin(t * 2 * Math.PI * 17 + seed * 2)) * (1 - 0.35 * k);
            f *= 1 + (R.NextDouble() - 0.5) * 0.25;
            ph += f / Rate;
            double frac = ph - Math.Floor(ph);
            double pulse = frac < 0.16 ? 1 : -0.18;
            if (sputter && i % 900 == 0) gate = R.NextDouble() < 0.22 ? 0.1 : 1;
            double amp = (0.75 + 0.25 * Math.Sin(t * 2 * Math.PI * 9 + seed)) * gate;
            s[i] = lp.Run((float)(pulse * amp + Synth.Noise() * 0.18)) * Synth.Env(i, s.Length, 0.02, Math.Min(0.25, len * 0.4));
        }
        return s;
    }

    public static float[] Burp()
    {
        double len = 0.9;
        float[] s = Synth.Buf(len);
        BP f1 = new BP(520, 4), f2 = new BP(1100, 6);
        double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate, k = t / len;
            double f = 78 + 18 * Math.Sin(t * 2 * Math.PI * 3) - 20 * k + (R.NextDouble() - 0.5) * 30;
            ph += f / Rate;
            double frac = ph - Math.Floor(ph);
            float src = (float)((frac < 0.1 ? 1 : -0.1) + Synth.Noise() * 0.35);
            s[i] = (f1.Run(src) * 1.4f + f2.Run(src) * 0.6f) * Synth.Env(i, s.Length, 0.06, 0.3);
        }
        return s;
    }

    static float[] Drum(double f0, double len, double drop)
    {
        float[] s = Synth.Buf(len);
        double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            ph += f0 * (1 + drop * Math.Exp(-t * 30)) / Rate;
            s[i] = (float)((Math.Sin(ph * 2 * Math.PI) + Synth.Noise() * 0.15 * Math.Exp(-t * 60)) * Math.Exp(-t * 14));
        }
        return s;
    }

    static float[] Cymbal(double len)
    {
        float[] s = Synth.Buf(len);
        float prev = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            float n = Synth.Noise(), hp = n - prev; prev = n;
            s[i] = (float)(hp * 0.55 * Math.Exp(-t * 3.5));
        }
        return s;
    }

    public static float[] Rimshot()
    {
        float[] s = Synth.Buf(1.6);
        Mix(s, Drum(190, 0.25, 0.6), 0.0, 1f);
        Mix(s, Drum(150, 0.25, 0.6), 0.17, 1f);
        Mix(s, Drum(60, 0.4, 1.2), 0.42, 1f);
        Mix(s, Cymbal(1.2), 0.42, 0.9f);
        return s;
    }

    static float[] Brass(double f, double len, double vibrato, double cutoff)
    {
        float[] s = Synth.Buf(len);
        LP lp = new LP((float)cutoff);
        double ph1 = 0, ph2 = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            double ff = f * (1 + vibrato * Math.Sin(t * 2 * Math.PI * 5.5) * Math.Min(1, t * 3));
            ph1 += ff / Rate; ph2 += ff * 1.004 / Rate;
            double saw = 2 * (ph1 - Math.Floor(ph1 + 0.5)) + 2 * (ph2 - Math.Floor(ph2 + 0.5));
            s[i] = lp.Run((float)saw * 0.5f) * Synth.Env(i, s.Length, 0.05, Math.Min(0.3, len * 0.35));
        }
        return s;
    }

    public static float[] SadTrombone()
    {
        return Join(Brass(196, 0.42, 0.01, 0.12), Brass(185, 0.42, 0.01, 0.12), Brass(175, 0.42, 0.01, 0.12), Brass(165, 1.3, 0.035, 0.1));
    }

    public static float[] DunDunDun()
    {
        return Join(Brass(147, 0.28, 0, 0.2), Silence(0.08), Brass(147, 0.28, 0, 0.2), Silence(0.08), Brass(123, 1.6, 0.02, 0.16));
    }

    public static float[] Fanfare()
    {
        float[] s = Synth.Buf(1.9);
        double[] notes = { 523, 523, 523, 659 };
        double[] at = { 0, 0.16, 0.32, 0.5 };
        double[] len = { 0.13, 0.13, 0.15, 1.3 };
        for (int i = 0; i < 4; i++) Mix(s, Brass(notes[i], len[i], i == 3 ? 0.012 : 0, 0.3), at[i], 1f);
        Mix(s, Brass(784, 1.3, 0.012, 0.3), 0.5, 0.7f);
        Mix(s, Brass(392, 1.3, 0.012, 0.3), 0.5, 0.6f);
        return s;
    }

    public static float[] AirHorn()
    {
        float[] s = Synth.Buf(2.0);
        float[] one = Synth.Buf(0.5);
        LP lp = new LP(0.35f);
        double[] ph = new double[4];
        double[] fr = { 349, 352, 440, 443 };
        for (int i = 0; i < one.Length; i++)
        {
            double sum = 0;
            for (int k = 0; k < 4; k++) { ph[k] += fr[k] / Rate; sum += 2 * (ph[k] - Math.Floor(ph[k] + 0.5)); }
            one[i] = lp.Run((float)Math.Tanh(sum * 0.9)) * Synth.Env(i, one.Length, 0.01, 0.04);
        }
        Mix(s, one, 0, 1); Mix(s, one, 0.55, 1); Mix(s, one, 1.1, 1);
        return s;
    }

    public static float[] Applause()
    {
        float[] s = Synth.Buf(3.0);
        for (int c = 0; c < 170; c++)
        {
            double at = R.NextDouble() * 2.6;
            double env = at < 0.4 ? at / 0.4 : at > 2.0 ? Math.Max(0, (2.6 - at) / 0.6) : 1;
            BP bp = new BP(900 + R.NextDouble() * 2200, 1.5);
            float[] clap = Synth.Buf(0.03);
            for (int i = 0; i < clap.Length; i++) clap[i] = bp.Run(Synth.Noise()) * (float)Math.Exp(-i / (Rate * 0.006));
            Mix(s, clap, at, (float)(env * (0.5 + R.NextDouble() * 0.5)));
        }
        return s;
    }

    public static float[] Crickets()
    {
        float[] s = Synth.Buf(3.2);
        for (double t = 0.2; t < 3.0; t += 0.62)
            for (int p = 0; p < 3; p++)
            {
                float[] chirp = Synth.Buf(0.018);
                for (int i = 0; i < chirp.Length; i++) chirp[i] = (float)(Math.Sin(2 * Math.PI * 4600 * i / Rate) * Math.Sin(Math.PI * i / chirp.Length));
                Mix(s, chirp, t + p * 0.035, 0.6f);
            }
        return s;
    }

    public static float[] Laser()
    {
        float[] one = Synth.Buf(0.22);
        double ph = 0;
        for (int i = 0; i < one.Length; i++)
        {
            double k = (double)i / one.Length;
            ph += (1800 * Math.Pow(0.1, k)) / Rate;
            one[i] = (float)((ph % 1 < 0.5 ? 0.6 : -0.6) * (1 - k));
        }
        return Join(one, Silence(0.08), one, Silence(0.08), one);
    }

    public static float[] Boing()
    {
        float[] s = Synth.Buf(0.6);
        double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / s.Length;
            double f = 120 + 300 * Math.Abs(Math.Sin(t * 16)) * (1 - t);
            ph += f / Rate;
            s[i] = (float)(Math.Sin(ph * 2 * Math.PI) * Synth.Env(i, s.Length, 0.005, 0.3));
        }
        return s;
    }

    public static float[] Cuckoo()
    {
        Func<double, double, float[]> note = (f, len) =>
        {
            float[] n = Synth.Buf(len);
            for (int i = 0; i < n.Length; i++)
            {
                double t = (double)i / Rate;
                n[i] = (float)((Math.Sin(2 * Math.PI * f * t) + 0.2 * Math.Sin(4 * Math.PI * f * t)) * Synth.Env(i, n.Length, 0.03, len * 0.6));
            }
            return n;
        };
        return Join(note(784, 0.3), note(622, 0.45), Silence(0.25), note(784, 0.3), note(622, 0.45));
    }

    public static float[] Alarm()
    {
        List<float> all = new List<float>();
        for (int r = 0; r < 3; r++)
        {
            for (int b = 0; b < 4; b++)
            {
                float[] beep = Synth.Buf(0.07);
                for (int i = 0; i < beep.Length; i++) beep[i] = (Math.Sin(2 * Math.PI * 2100 * i / Rate) > 0 ? 0.5f : -0.5f);
                all.AddRange(beep); all.AddRange(Silence(0.05));
            }
            all.AddRange(Silence(0.35));
        }
        return all.ToArray();
    }

    public static float[] DrumRoll()
    {
        float[] s = Synth.Buf(3.2);
        for (double t = 0; t < 2.2; t += 0.045)
        {
            float[] hit = Synth.Buf(0.06);
            BP bp = new BP(1800, 0.8);
            for (int i = 0; i < hit.Length; i++) hit[i] = (bp.Run(Synth.Noise()) * 1.5f + (float)Math.Sin(2 * Math.PI * 200 * i / Rate) * 0.3f) * (float)Math.Exp(-i / (Rate * 0.015));
            Mix(s, hit, t + (R.NextDouble() - 0.5) * 0.01, (float)(0.25 + 0.75 * t / 2.2));
        }
        Mix(s, Drum(55, 0.5, 1.4), 2.25, 1.3f);
        Mix(s, Cymbal(1.0), 2.25, 1.2f);
        return s;
    }
}

class Tile : Control
{
    public Color Color1, Color2;
    public string Title, Sub;
    public char Key;
    public Func<float[]> Make;
    float pulse;
    bool hover;
    readonly Timer anim = new Timer { Interval = 16 };

    public Tile()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        anim.Tick += delegate { pulse = Math.Max(0, pulse - 0.04f); if (pulse == 0) anim.Stop(); Invalidate(); };
    }

    public void Fire()
    {
        Synth.Play(Make());
        pulse = 1f;
        anim.Start();
    }

    protected override void OnClick(EventArgs e) { Fire(); base.OnClick(e); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S, shrink = pulse * 4 * u;
        RectangleF r = new RectangleF(shrink + 1, shrink + 1, Width - 2 * shrink - 3, Height - 2 * shrink - 3);
        Color a = hover ? UI.Mix(Color1, Color.White, 0.12f) : Color1, b = hover ? UI.Mix(Color2, Color.White, 0.12f) : Color2;
        using (GraphicsPath p = UI.Round(r, 16 * u))
        {
            using (LinearGradientBrush lb = new LinearGradientBrush(r, a, b, 60f)) g.FillPath(lb, p);
            if (pulse > 0) using (SolidBrush glow = new SolidBrush(Color.FromArgb((int)(pulse * 120), 255, 255, 255))) g.FillPath(glow, p);
        }
        using (Font ft = UI.F(12.5f, true)) using (SolidBrush w = new SolidBrush(Color.White))
            g.DrawString(Title, ft, w, r.X + 12 * u, r.Y + 12 * u);
        using (Font fs = UI.F(8.5f, false)) using (SolidBrush w = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
            g.DrawString(Sub, fs, w, new RectangleF(r.X + 13 * u, r.Y + 40 * u, r.Width - 24 * u, r.Height - 44 * u));
        RectangleF k = new RectangleF(r.Right - 30 * u, r.Bottom - 30 * u, 20 * u, 20 * u);
        using (GraphicsPath kp = UI.Round(k, 5 * u)) using (SolidBrush kb = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillPath(kb, kp);
        using (Font fk = UI.F(8.5f, true)) UI.Centered(g, Key.ToString(), fk, Color.White, k);
    }
}

class Board : Form
{
    readonly List<Tile> tiles = new List<Tile>();
    public List<Tile> Tiles { get { return tiles; } }
    readonly Random R = new Random();
    readonly Btn random = new Btn("Zufall"), secret = new Btn("Heimlich-Modus");
    readonly Timer secretTimer = new Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    const string Keys1 = "1234567890QWERTZ";

    public Board()
    {
        Text = "Pupsomat";
        Icon = UI.AppIcon();
        BackColor = UI.Bg;
        ClientSize = new Size(UI.P(760), UI.P(640));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true;

        Add("Pups", "Der Klassiker. Kurz und ehrlich.", 0xFF8A65, 0xE64A19, () => Sounds.Fart(0.6, 95, 0.18, false));
        Add("Langer Pups", "Für besondere Anlässe.", 0xA1887F, 0x6D4C41, () => Sounds.Fart(2.2, 80, 0.25, true));
        Add("Quietsch-Pups", "Leise, aber verräterisch.", 0xFFB74D, 0xF57C00, () => Sounds.Fart(0.45, 260, 0.3, false));
        Add("Rülpser", "Nach dem dritten Glas Cola.", 0xAED581, 0x689F38, Sounds.Burp);
        Add("Ba-dum-tss", "Nach jedem schlechten Witz.", 0x64B5F6, 0x1976D2, Sounds.Rimshot);
        Add("Wah wah wah", "Wenn etwas schiefgeht.", 0x9575CD, 0x512DA8, Sounds.SadTrombone);
        Add("Dun dun duuun", "Dramatische Enthüllung.", 0xE57373, 0xB71C1C, Sounds.DunDunDun);
        Add("Tusch", "Applaus für dich selbst.", 0xFFD54F, 0xFFA000, Sounds.Fanfare);
        Add("Druckluft-Hupe", "Laut. Sehr laut.", 0xF06292, 0xC2185B, Sounds.AirHorn);
        Add("Applaus", "Standing Ovations.", 0x4DB6AC, 0x00796B, Sounds.Applause);
        Add("Grillen", "Peinliche Stille, vertont.", 0x81C784, 0x2E7D32, Sounds.Crickets);
        Add("Laser", "Piu piu piu.", 0x4FC3F7, 0x0288D1, Sounds.Laser);
        Add("Boing", "Für Slapstick-Momente.", 0xBA68C8, 0x7B1FA2, Sounds.Boing);
        Add("Kuckuck", "Bei dir piept's wohl.", 0x90A4AE, 0x455A64, Sounds.Cuckoo);
        Add("Wecker", "Aufwachen, es ist Montag.", 0xFF8A80, 0xD50000, Sounds.Alarm);
        Add("Trommelwirbel", "Und der Gewinner ist ...", 0x7986CB, 0x303F9F, Sounds.DrumRoll);

        random.Accent = Color.FromArgb(255, 112, 67);
        secret.Accent = Color.FromArgb(108, 92, 231);
        random.Size = secret.Size = new Size(UI.P(200), UI.P(46));
        random.Location = new Point(UI.P(24), UI.P(574));
        secret.Location = new Point(UI.P(236), UI.P(574));
        random.Click += delegate { tiles[R.Next(tiles.Count)].Fire(); };
        secret.Click += delegate { GoSecret(); };
        Controls.Add(random); Controls.Add(secret);

        tray.Icon = Icon; tray.Text = "Pupsomat";
        tray.DoubleClick += delegate { StopSecret(); };
        ContextMenuStrip m = new ContextMenuStrip { Font = UI.F(10, false), ShowImageMargin = false };
        m.Items.Add("Heimlich-Modus beenden", null, delegate { StopSecret(); });
        m.Items.Add("Pupsomat beenden", null, delegate { tray.Visible = false; Application.Exit(); });
        tray.ContextMenuStrip = m;
        secretTimer.Tick += delegate
        {
            int[] farts = { 0, 1, 2, 3 };
            tiles[farts[R.Next(farts.Length)]].Fire();
            secretTimer.Interval = 1000 * (60 + R.Next(180));
        };
    }

    void Add(string title, string sub, int c1, int c2, Func<float[]> make)
    {
        int i = tiles.Count;
        Tile t = new Tile
        {
            Title = title, Sub = sub, Key = Keys1[i], Make = make,
            Color1 = Color.FromArgb(c1 | unchecked((int)0xFF000000)), Color2 = Color.FromArgb(c2 | unchecked((int)0xFF000000)),
            Size = new Size(UI.P(172), UI.P(104)),
            Location = new Point(UI.P(24) + (i % 4) * UI.P(180), UI.P(100) + (i / 4) * UI.P(114))
        };
        tiles.Add(t);
        Controls.Add(t);
    }

    void GoSecret()
    {
        DialogResult ok = MessageBox.Show(this,
            "Der Pupsomat verschwindet jetzt nach unten rechts in die Taskleiste und spielt alle 1 bis 4 Minuten heimlich einen Pups ab.\n\nZurückholen: Doppelklick auf das Symbol in der Taskleiste.",
            "Heimlich-Modus", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (ok != DialogResult.OK) return;
        Hide();
        tray.Visible = !UI.Test;
        secretTimer.Interval = 1000 * (60 + R.Next(180));
        secretTimer.Start();
    }

    void StopSecret()
    {
        secretTimer.Stop();
        tray.Visible = false;
        Show(); Activate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.Dark(this); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); return; }
        string k = e.KeyCode.ToString();
        if (k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1])) k = k.Substring(1);
        if (k.StartsWith("NumPad")) k = k.Substring(6);
        int idx = k.Length == 1 ? Keys1.IndexOf(k[0]) : -1;
        if (idx >= 0) { tiles[idx].Fire(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { tray.Visible = false; base.OnFormClosed(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        using (LinearGradientBrush bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(36, 28, 24), UI.Bg, 90f)) g.FillRectangle(bg, ClientRectangle);
        using (Font f = UI.F(21, true)) using (SolidBrush b = new SolidBrush(UI.Text)) g.DrawString("Pupsomat", f, b, 20 * u, 18 * u);
        using (Font f = UI.F(10.5f, false)) using (SolidBrush b = new SolidBrush(UI.Dim))
            g.DrawString("Klick auf eine Kachel oder drück die Taste unten rechts darauf.", f, b, 23 * u, 60 * u);
        using (Font f = UI.F(9, false)) using (SolidBrush b = new SolidBrush(Color.FromArgb(110, 110, 135)))
            g.DrawString("Alle Töne werden live\nberechnet. Esc beendet.", f, b, 456 * u, 578 * u);
    }
}
