using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

internal static class NativeSettings
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    [STAThread]
    static void Main(string[] args)
    {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ds5haptics.ini");
        if (args.Length == 2 && args[0] == "--selftest") { Environment.Exit(SelfTest(args[1])); return; }
        if (args.Length == 2 && args[0] == "--capture") { Environment.Exit(CaptureScreenshots(ini, args[1])); return; }
        if (args.Length >= 1 && args[0] == "--steam-notice")
        {
            string cap = args.Length == 2 ? args[1] : null;
            try { Application.Run(new SteamNoticeForm(ini, cap)); } catch { }
            return;
        }

        bool createdNew;
        using (var mutex = new Mutex(true, "Local\\ds5haptics-settings-ui", out createdNew))
        {
            if (!createdNew)
            {
                IntPtr existing = FindWindow(null, "Настройки DualSense");
                if (existing != IntPtr.Zero)
                {
                    ShowWindow(existing, 9);
                    SetForegroundWindow(existing);
                }
                return;
            }
            try { Application.Run(new SettingsForm(ini)); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Настройки DualSense", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }

    static int CaptureScreenshots(string ini, string outDir)
    {
        try
        {
            Directory.CreateDirectory(outDir);
            var f = new SettingsForm(ini);
            string[] files = { "01-main.png", "02-games-and-sound.png", "03-profiles.png", "04-advanced.png" };
            int step = 0;
            var timer = new System.Windows.Forms.Timer { Interval = 260 };
            f.Shown += (s, e) => { f.ShowPage(0); timer.Start(); };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                using (var bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(Path.Combine(outDir, files[step]), ImageFormat.Png);
                }
                step++;
                if (step < files.Length) { f.ShowPage(step); timer.Start(); }
                else f.Close();
            };
            Application.Run(f);
            timer.Dispose();
            f.Dispose();
            return 0;
        }
        catch { return 1; }
    }

    static int SelfTest(string ini)
    {
        try
        {
            var f = new SettingsForm(ini);
            int result = 1;
            var verify = new System.Windows.Forms.Timer { Interval = 1800 };
            f.Shown += (sender, e) => { f.TestChange(); verify.Start(); };
            verify.Tick += (sender, e) =>
            {
                verify.Stop();
                try
                {
                    string s = File.ReadAllText(ini, Encoding.UTF8);
                    bool ok = IniHelper.GetGeneralValue(s, "speaker", "") == "1.2"
                           && IniHelper.GetGeneralValue(s, "haptics", "") == "0.85"
                           && IniHelper.GetGeneralValue(s, "light_brightness", "") == "16"
                           && IniHelper.GetGeneralValue(s, "battery_saver", "") == "no"
                           && IniHelper.GetGeneralValue(s, "auto_mode", "") == "ps4"
                           && IniHelper.GetGeneralValue(s, "idle_light_off", "") == "10"
                           && s.Contains("[game]\r\nhaptics = 2");
                    if (ok) result = 0;
                }
                catch { result = 2; }
                f.Close();
            };
            f.ShowInTaskbar = false;
            f.WindowState = FormWindowState.Minimized;
            Application.Run(f);
            verify.Dispose();
            f.Dispose();
            return result;
        }
        catch { return 2; }
    }
}

internal static class IniHelper
{
    static readonly Regex SectionRegex = new Regex(@"(?ims)^[ \t]*\[([^\r\n\]]+)\][^\r\n]*(?:\r?\n|$)(.*?)(?=^[ \t]*\[|\z)", RegexOptions.Compiled);

    public static string GetGeneralValue(string text, string key, string fallback)
    {
        string result = fallback;
        foreach (Match sec in SectionRegex.Matches(text))
        {
            if (!sec.Groups[1].Value.Trim().Equals("general", StringComparison.OrdinalIgnoreCase)) continue;
            var matches = Regex.Matches(sec.Groups[2].Value, @"(?im)^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*([^\r\n#;]*)");
            if (matches.Count > 0) result = matches[matches.Count - 1].Groups[1].Value.Trim();
        }
        return result;
    }

    public static string SetGeneralValues(string text, Dictionary<string, string> updates)
    {
        var matches = SectionRegex.Matches(text);
        var generalMatches = new List<Match>();
        foreach (Match m in matches)
            if (m.Groups[1].Value.Trim().Equals("general", StringComparison.OrdinalIgnoreCase)) generalMatches.Add(m);
        if (generalMatches.Count == 0) throw new InvalidDataException("В файле нет раздела [general].");

        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        string result = text;

        foreach (var kv in updates)
        {
            var curGenerals = new List<Match>();
            foreach (Match m in SectionRegex.Matches(result))
                if (m.Groups[1].Value.Trim().Equals("general", StringComparison.OrdinalIgnoreCase)) curGenerals.Add(m);

            Match targetSec = null;
            Match targetLine = null;
            for (int i = curGenerals.Count - 1; i >= 0; i--)
            {
                var km = Regex.Matches(curGenerals[i].Groups[2].Value, @"(?im)^([ \t]*" + Regex.Escape(kv.Key) + @"[ \t]*=[ \t]*)([^\r\n]*)");
                if (km.Count > 0)
                {
                    targetSec = curGenerals[i];
                    targetLine = km[km.Count - 1];
                    break;
                }
            }

            if (targetSec != null && targetLine != null)
            {
                Group bodyGrp = targetSec.Groups[2];
                string body = bodyGrp.Value;
                var comment = Regex.Match(targetLine.Groups[2].Value, @"(\s+[#;].*)$");
                string line = targetLine.Groups[1].Value + kv.Value + (comment.Success ? comment.Value : "");
                body = body.Remove(targetLine.Index, targetLine.Length).Insert(targetLine.Index, line);
                result = result.Substring(0, bodyGrp.Index) + body + result.Substring(bodyGrp.Index + bodyGrp.Length);
            }
            else
            {
                Match sec = curGenerals[curGenerals.Count - 1];
                Group bodyGrp = sec.Groups[2];
                string body = bodyGrp.Value;
                if (body.Length > 0 && !body.EndsWith("\n")) body += newline;
                body += kv.Key + " = " + kv.Value + newline;
                result = result.Substring(0, bodyGrp.Index) + body + result.Substring(bodyGrp.Index + bodyGrp.Length);
            }
        }
        return result;
    }

    public static List<string> ListGameSections(string text)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match sec in SectionRegex.Matches(text))
        {
            string name = sec.Groups[1].Value.Trim();
            if (name.Equals("general", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(name)) continue;
            if (seen.Add(name)) list.Add(name);
        }
        return list;
    }

    public static string GetSectionValue(string text, string section, string key, string fallback)
    {
        string result = fallback;
        foreach (Match sec in SectionRegex.Matches(text))
        {
            if (!sec.Groups[1].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase)) continue;
            var matches = Regex.Matches(sec.Groups[2].Value, @"(?im)^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*([^\r\n#;]*)");
            if (matches.Count > 0) result = matches[matches.Count - 1].Groups[1].Value.Trim();
        }
        return result;
    }

    public static string UpsertSection(string text, string section, Dictionary<string, string> values)
    {
        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        string result = text;
        Match found = null;
        foreach (Match sec in SectionRegex.Matches(result))
            if (sec.Groups[1].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase)) found = sec;

        if (found == null)
        {
            if (result.Length > 0 && !result.EndsWith("\n")) result += newline;
            result += newline + "[" + section + "]" + newline;
            foreach (var kv in values)
                if (kv.Value != null) result += kv.Key + " = " + kv.Value + newline;
            return result;
        }

        Group bodyGrp = found.Groups[2];
        string body = bodyGrp.Value;
        foreach (var kv in values)
        {
            var km = Regex.Matches(body, @"(?im)^([ \t]*" + Regex.Escape(kv.Key) + @"[ \t]*=[ \t]*)([^\r\n]*)(\r?\n|$)");
            if (kv.Value == null)
            {
                for (int i = km.Count - 1; i >= 0; i--)
                    body = body.Remove(km[i].Index, km[i].Length);
            }
            else if (km.Count > 0)
            {
                Match m = km[km.Count - 1];
                var comment = Regex.Match(m.Groups[2].Value, @"(\s+[#;].*)$");
                string line = m.Groups[1].Value + kv.Value + (comment.Success ? comment.Value : "") + m.Groups[3].Value;
                body = body.Remove(m.Index, m.Length).Insert(m.Index, line);
            }
            else
            {
                if (body.Length > 0 && !body.EndsWith("\n")) body += newline;
                body += kv.Key + " = " + kv.Value + newline;
            }
        }
        return result.Substring(0, bodyGrp.Index) + body + result.Substring(bodyGrp.Index + bodyGrp.Length);
    }

    public static string DeleteSection(string text, string section)
    {
        string result = text;
        var matches = SectionRegex.Matches(result);
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            if (matches[i].Groups[1].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase))
                result = result.Remove(matches[i].Index, matches[i].Length);
        }
        return result;
    }

    public static void WriteAtomic(string path, string content, bool utf8Bom)
    {
        string tmp = path + ".tmp";
        var enc = new UTF8Encoding(utf8Bom);
        File.WriteAllText(tmp, content, enc);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return;
            }
            catch (IOException)
            {
                if (attempt == 4)
                {
                    File.Copy(tmp, path, true);
                    try { File.Delete(tmp); } catch { }
                    return;
                }
                Thread.Sleep(60);
            }
        }
    }
}

internal sealed class ChoiceItem
{
    public readonly string Value;
    public readonly string Label;
    public ChoiceItem(string value, string label) { Value = value; Label = label; }
    public override string ToString() { return Label; }
}

// Современная карточка со скруглённой рамкой
internal sealed class ModernCard : Panel
{
    public Color FillColor = Color.FromArgb(26, 34, 52);
    public Color BorderColor = Color.FromArgb(40, 52, 78);
    public int Radius = 10;

    public ModernCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = RoundPath(rect, Radius))
        using (var br = new SolidBrush(Enabled ? FillColor : Color.FromArgb(20, 26, 40)))
        using (var pen = new Pen(Enabled ? BorderColor : Color.FromArgb(30, 38, 56), 1))
        {
            e.Graphics.FillPath(br, path);
            e.Graphics.DrawPath(pen, path);
        }
    }

    public static GraphicsPath RoundPath(Rectangle r, int rad)
    {
        int d = Math.Max(2, rad * 2);
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }
}

// Современный тумблер в стиле Windows 11 / PS5
internal sealed class ToggleSwitch : Control
{
    bool isChecked;
    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get { return isChecked; }
        set
        {
            if (isChecked == value) return;
            isChecked = value;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int availW = Math.Max(24, Width - 6);
        int availH = Math.Max(14, Height - 6);
        int h = Math.Min(availH, Math.Max(14, (int)Math.Round(availW * 0.56)));
        int w = Math.Min(availW, (int)Math.Round(h * 1.85));
        int tx = (Width - w) / 2;
        int ty = (Height - h) / 2;
        var track = new Rectangle(tx, ty, w, h);
        Color onCol = Enabled ? Color.FromArgb(79, 124, 255) : Color.FromArgb(55, 76, 130);
        Color offCol = Enabled ? Color.FromArgb(56, 70, 98) : Color.FromArgb(36, 44, 62);
        using (var gp = ModernCard.RoundPath(track, h / 2))
        using (var br = new SolidBrush(isChecked ? onCol : offCol))
        {
            e.Graphics.FillPath(br, gp);
        }
        int pad = Math.Max(3, h / 7);
        int knob = h - pad * 2;
        int kx = isChecked ? (track.Right - pad - knob) : (track.Left + pad);
        using (var kbr = new SolidBrush(Enabled ? Color.White : Color.FromArgb(150, 160, 178)))
        {
            e.Graphics.FillEllipse(kbr, kx, track.Top + pad, knob, knob);
        }
    }
}

// Цветная шкала заряда (зелёный / жёлтый / красный)
internal sealed class BatteryBar : Control
{
    public int Percent = -1;
    public bool Charging;

    public BatteryBar()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bg = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var gp = ModernCard.RoundPath(bg, Height / 2))
        using (var br = new SolidBrush(Color.FromArgb(34, 44, 68)))
            e.Graphics.FillPath(br, gp);

        if (Percent >= 0)
        {
            Color col = Percent <= 20 ? Color.FromArgb(239, 68, 68)
                      : Percent <= 50 ? Color.FromArgb(245, 158, 11)
                      : Color.FromArgb(34, 197, 94);
            int fw = Math.Max(Height, (int)Math.Round((Width - 1) * Math.Max(0, Math.Min(100, Percent)) / 100.0));
            var fg = new Rectangle(0, 0, Math.Min(Width - 1, fw), Height - 1);
            using (var gp = ModernCard.RoundPath(fg, Height / 2))
            using (var br = new SolidBrush(col))
                e.Graphics.FillPath(br, gp);
        }
    }
}

internal sealed class SettingsForm : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    readonly string ini;
    readonly string appDir;
    readonly float dpiScale;
    string initialText;
    readonly Dictionary<string, Control> controls = new Dictionary<string, Control>();
    readonly Dictionary<string, Panel> cards = new Dictionary<string, Panel>();
    readonly Dictionary<string, decimal> scales = new Dictionary<string, decimal>();
    readonly Dictionary<string, string> initial = new Dictionary<string, string>();
    readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
    readonly Dictionary<string, Button> nav = new Dictionary<string, Button>();
    readonly Dictionary<string, int> offsets = new Dictionary<string, int>();

    // Палитра: тёмная тема в стиле PS5 / Windows 11
    readonly Color bg = Color.FromArgb(15, 20, 32);
    readonly Color sideBg = Color.FromArgb(20, 26, 41);
    readonly Color cardBg = Color.FromArgb(26, 34, 52);
    readonly Color inputBg = Color.FromArgb(18, 24, 38);
    readonly Color borderCol = Color.FromArgb(40, 52, 78);
    readonly Color ink = Color.FromArgb(241, 245, 249);
    readonly Color muted = Color.FromArgb(148, 163, 184);
    readonly Color accent = Color.FromArgb(79, 124, 255);
    readonly Color okGreen = Color.FromArgb(52, 211, 153);

    readonly System.Windows.Forms.Timer autoSaveTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer liveTimer = new System.Windows.Forms.Timer();
    bool pending;
    bool suppressEvents;
    Label header, subtitle, status;

    // Live status sidebar controls
    Label liveConnLbl, liveBattLbl, liveGameLbl;
    BatteryBar liveBattBar;
    Button liveConfigGameBtn;
    string liveCurrentGame = "";

    // Profiles tab controls
    ListBox profileList;
    Panel profileEditor;
    Label profileTitle;
    ComboBox profMode, profSimHap, profSens, profMaxVol, profTrigL, profTrigR, profGenre;
    ToggleSwitch profHapCustom, profSpkCustom, profAmbCustom;
    NumericUpDown profHapVal, profSpkVal, profAmbVal;
    Button profDeleteBtn, profColorBtn, profColorAutoBtn, profGenreApplyBtn;
    string profColorHex = "";
    string selectedProfile;

    readonly string[] names = { "Основное", "Игры и звук", "Профили игр", "Дополнительно" };
    readonly string[] descriptions = {
        "Режим геймпада, вибрация, подсветка и питание",
        "Авто-пресеты, адаптивные курки, стерео-гаптика и звук",
        "Индивидуальные настройки и пресеты для каждой игры",
        "Язык, горячие клавиши, системные и опытные функции"
    };

    int S(int px) { return (int)Math.Round(px * dpiScale); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
        }
        catch { }
    }

    internal SettingsForm(string path)
    {
        ini = path;
        appDir = Path.GetDirectoryName(ini) ?? AppDomain.CurrentDomain.BaseDirectory;
        if (!File.Exists(ini)) throw new FileNotFoundException("Не найден файл настроек: " + ini);
        initialText = File.ReadAllText(ini, Encoding.UTF8);
        if (!Regex.IsMatch(initialText, @"(?im)^\s*\[general\]\s*$")) throw new InvalidDataException("В файле нет раздела [general].");

        using (var g = CreateGraphics()) { dpiScale = Math.Max(1.0f, g.DpiX / 96.0f); }

        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "Настройки DualSense";
        Icon = CreateGamepadIcon();
        StartPosition = FormStartPosition.CenterScreen;
        Rectangle available = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(
            Math.Min(S(980), Math.Max(S(680), available.Width - S(40))),
            Math.Min(S(740), Math.Max(S(500), available.Height - S(70))));
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(Math.Min(S(720), available.Width), Math.Min(S(520), available.Height));
        MaximizeBox = true;
        Font = new Font("Segoe UI", 9);
        BackColor = bg;
        ForeColor = ink;

        int sideW = S(232);
        int footerH = S(54);

        var side = new Panel { BackColor = sideBg, Bounds = new Rectangle(0, 0, sideW, ClientSize.Height), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom };
        side.Paint += (s, e) =>
        {
            using (var pen = new Pen(borderCol, 1))
                e.Graphics.DrawLine(pen, side.Width - 1, 0, side.Width - 1, side.Height);
        };
        Controls.Add(side);

        AddLabel(side, "DUALSENSE", S(22), S(24), sideW - S(36), S(26), 13, Color.White, true);
        AddLabel(side, "ds5haptics", S(23), S(50), sideW - S(36), S(20), 9.5f, accent, false);
        AddLabel(side, "РАЗДЕЛЫ", S(23), S(88), sideW - S(36), S(16), 8, Color.FromArgb(110, 128, 160), true);

        // Живая карточка статуса геймпада в сайдбаре
        int liveY = ClientSize.Height - S(268);
        var liveCard = new ModernCard
        {
            Bounds = new Rectangle(S(14), liveY, sideW - S(28), S(130)),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            FillColor = Color.FromArgb(24, 32, 50),
            BorderColor = Color.FromArgb(44, 58, 88),
            Radius = S(8)
        };
        side.Controls.Add(liveCard);
        liveConnLbl = AddLabel(liveCard, "●  Поиск геймпада…", S(12), S(10), liveCard.Width - S(24), S(20), 9, muted, true);
        liveBattLbl = AddLabel(liveCard, "Заряд: —", S(12), S(34), liveCard.Width - S(24), S(18), 8.5f, muted, false);
        liveBattBar = new BatteryBar { Bounds = new Rectangle(S(12), S(56), liveCard.Width - S(24), S(8)) };
        liveCard.Controls.Add(liveBattBar);
        liveGameLbl = AddLabel(liveCard, "Игра: рабочий стол", S(12), S(70), liveCard.Width - S(24), S(18), 8.5f, muted, false);
        liveConfigGameBtn = new Button
        {
            Text = "Настроить эту игру",
            Bounds = new Rectangle(S(12), S(94), liveCard.Width - S(24), S(26)),
            FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand, Enabled = false
        };
        liveConfigGameBtn.FlatAppearance.BorderSize = 0;
        liveConfigGameBtn.Click += (s, e) => OpenCurrentGameProfile();
        liveCard.Controls.Add(liveConfigGameBtn);

        AddSideToolButton(side, "Тест вибрации", ClientSize.Height - S(126), sideW, (s, e) => TestVibration());
        AddSideToolButton(side, "Открыть лог", ClientSize.Height - S(86), sideW, (s, e) => OpenLogFile());
        AddSideToolButton(side, "Сбросить общие", ClientSize.Height - S(46), sideW, (s, e) => ResetDefaults());

        header = AddLabel(this, names[0], sideW + S(28), S(20), ClientSize.Width - sideW - S(48), S(36), 19, ink, true);
        header.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        subtitle = AddLabel(this, descriptions[0], sideW + S(30), S(58), ClientSize.Width - sideW - S(48), S(22), 9.5f, muted, false);
        subtitle.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        for (int i = 0; i < names.Length; i++)
        {
            string n = names[i];
            int ix = i;
            var page = new Panel
            {
                Bounds = new Rectangle(sideW + S(18), S(92), Math.Max(S(340), ClientSize.Width - sideW - S(36)), Math.Max(S(180), ClientSize.Height - S(92) - footerH - S(8))),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom,
                AutoScroll = true,
                BackColor = bg,
                Visible = false
            };
            pages[n] = page;
            offsets[n] = S(4);
            Controls.Add(page);

            var b = new Button
            {
                Text = "   " + n,
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(203, 213, 225),
                BackColor = sideBg,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                Bounds = new Rectangle(S(12), S(112) + i * S(42), sideW - S(24), S(36)),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, 42, 66);
            b.Click += (sender, e) => ShowPage(ix);
            side.Controls.Add(b);
            nav[n] = b;
        }

        // --- Основное ---
        AddSectionHeader("Основное", "РЕЖИМ И ВИБРАЦИЯ");
        AddCombo("Основное", "mode", "Режим геймпада по умолчанию",
            "PS5 — полная поддержка DualSense (гаптика, триггеры, динамик). PS4 и Xbox — для совместимости.",
            new[] {
                new ChoiceItem("ps5", "PS5 (полноценный DualSense)"),
                new ChoiceItem("ps4", "PS4 (DualShock 4)"),
                new ChoiceItem("xbox", "Xbox 360")
            }, "ps5");
        AddNumber("Основное", "haptics", "Сила дополнительных эффектов вибрации, %", "100% — обычная сила; 90% — немного слабее; 0% — без эффектов.", 0, 1000, 1, 1, 100);

        AddSectionHeader("Основное", "ПОДСВЕТКА И ПИТАНИЕ");
        AddNumber("Основное", "light_brightness", "Яркость подсветки, %", "0 — выключена; 100 — полная яркость.", 0, 100, 1, 100, 1);
        AddColor("Основное", "light_color", "Свой цвет подсветки", "Заменяет стандартный цвет режима (если не включена подсветка по экрану).");
        AddNumber("Основное", "idle_light_off", "Гасить подсветку при простое, мин.", "Через сколько минут без нажатий выключать световую панель. 0 — не выключать.", 0, 60, 1, 0, 1);
        AddNumber("Основное", "low_battery", "Предупреждать при заряде, %", "Мигает индикатор микрофона и звучит уведомление. 0 — отключить.", 0, 95, 1, 15, 1);
        AddToggle("Основное", "battery_saver", "Экономить заряд во время тишины", "Не отправлять данные звука и вибрации, пока они отсутствуют.", true);

        // --- Игры и звук ---
        AddSectionHeader("Игры и звук", "АВТОНАСТРОЙКА И СОВМЕСТИМОСТЬ");
        AddToggle("Игры и звук", "auto_presets", "Автоподбор настроек под жанр игры", "Для известных игр (шутеры, гонки, RPG, спорт) сам подбирает курки, баланс вибрации и цвет.", true);
        AddToggle("Игры и звук", "auto_xbox", "Автоматически менять режим для игры", "Если игра не использует DualSense, выбирается режим совместимости ниже.", true);
        AddCombo("Игры и звук", "auto_mode", "Режим при автопереключении",
            "В какой режим переводить игры без поддержки DualSense.",
            new[] {
                new ChoiceItem("auto", "Каскад: сначала PS4, затем Xbox (рекомендуется)"),
                new ChoiceItem("xbox", "Сразу Xbox 360 (максимальная совместимость)"),
                new ChoiceItem("ps4", "Только PS4 (DualShock 4)")
            }, "auto");
        AddNumber("Игры и звук", "auto_wait", "Время до автопереключения, сек.", "Засчитывается только время активного использования геймпада.", 5, 600, 5, 50, 1);

        AddSectionHeader("Игры и звук", "АДАПТИВНЫЕ КУРКИ (РЕЖИМ XBOX / PS4)");
        AddTriggersCard("Игры и звук");
        AddNumber("Игры и звук", "trigger_strength", "Сила сопротивления курков, %", "Меньше — мягче и экономичнее для батареи (рекомендуется 30–45%); 100% — максимум.", 10, 100, 5, 40, 1);
        AddToggle("Игры и звук", "trigger_kick", "Динамическая отдача в курках при ударах", "Короткий импульс в R2 при сильных выстрелах и взрывах (только при вибрации от звука).", false);

        AddSectionHeader("Игры и звук", "СТЕРЕО-ВИБРАЦИЯ, ТАЧПАД И ЗВУК");
        AddToggle("Игры и звук", "simulated_haptics", "Добавлять вибрацию от звуков игры", "Если выключено — используется только стандартная вибрация игры (максимум автономности).", false);
        AddNumber("Игры и звук", "sensitivity", "Чувствительность к ударам", "1 — только громкие взрывы; 10 — почти любые звуки.", 1, 10, 1, 5, 1);
        AddNumber("Игры и звук", "haptic_ambient", "Фон вибрации (музыка, шаги, мотор), %", "0% — только удары (максимум автономности); 20–30% — лёгкая текстура; 100% — насыщенный фон.", 0, 100, 5, 20, 1);
        AddToggle("Игры и звук", "touchpad_mouse", "Тачпад как мышь в режиме Xbox", "Свайп — курсор, короткий тап — ЛКМ, двумя пальцами — ПКМ. Нажатие — Back.", true);
        AddNumber("Игры и звук", "speaker", "Громкость звука игры в динамике, %", "100% — громкость игры; 200% — усиление вдвое; 0% — без звука игры.", 0, 1000, 1, 1, 100);
        AddToggle("Игры и звук", "max_controller_volume", "Не снижать громкость по команде игры", "Держать максимальный уровень, даже если игра его уменьшает.", false);
        AddToggle("Игры и звук", "shake", "Менять режим встряхиванием геймпада", "Переключает Xbox → PS4 → PS5 и запоминает выбор для игры.", true);
        AddToggle("Игры и звук", "voice", "Голосовые подсказки геймпада", "Объявлять смену режима и предупреждать о низком заряде.", false);
        AddNumber("Игры и звук", "voice_volume", "Громкость голосовых подсказок", "От 1 (обычная громкость Windows) до 10 (усиление в 10 раз).", 1, 10, 1, 2, 1);

        // --- Профили игр ---
        BuildProfilesPage(pages["Профили игр"]);

        // --- Дополнительно ---
        AddSectionHeader("Дополнительно", "СИСТЕМА И ОВЕРЛЕЙ");
        AddCombo("Дополнительно", "language", "Язык интерфейса и уведомлений",
            "Применяется после перезапуска ds5haptics.",
            new[] {
                new ChoiceItem("auto", "Авто (язык Windows)"),
                new ChoiceItem("ru", "Русский"),
                new ChoiceItem("en", "English"),
                new ChoiceItem("es", "Español"),
                new ChoiceItem("argento", "Español (Argento)")
            }, "auto");
        AddText("Дополнительно", "stats_hotkey", "Горячая клавиша окна статистики", "Например: ctrl+alt+d или alt+f12. Оставьте пустым, чтобы отключить.", "");
        AddToggle("Дополнительно", "restore_audio", "Сохранять выбранные колонки и микрофон", "Возвращать их, если Windows переключилась на геймпад.", true);
        AddToggle("Дополнительно", "mic_button_stats", "Открывать статистику кнопкой микрофона", "Повторное нажатие скрывает окно статистики.", true);
        AddToggle("Дополнительно", "steam_notice", "Подсказка о Steam Input при запуске", "Показывать информационное окно о конфликте со Steam Input при старте программы.", true);

        AddSectionHeader("Дополнительно", "ПОДСВЕТКА ЭКРАНА И ОПЫТНЫЕ ФУНКЦИИ");
        AddToggle("Дополнительно", "screen_light", "Цвет подсветки по изображению экрана", "Подсветка принимает преобладающий цвет на экране игры.", false);
        AddToggle("Дополнительно", "light_rhythm", "Пульсация подсветки в такт игре", "Действует, когда включён цвет подсветки по экрану.", true);
        AddToggle("Дополнительно", "dsx_mods", "Принимать эффекты от модов DSX", "Совместимые моды могут управлять курками и подсветкой. Не запускайте DSX вместе.", true);
        AddToggle("Дополнительно", "simulated_speaker", "Звуки игры из динамика (Xbox / PS4)", "Воспроизводить высокие звуки игры через динамик геймпада.", false);
        AddToggle("Дополнительно", "speaker_voices", "Добавить голоса и фон в динамик", "Работает, если включены звуки игры из динамика выше.", false);
        AddToggle("Дополнительно", "fast_haptics", "Быстрая передача вибрации · опытная", "Только Xbox и PS4; на некоторых геймпадах вибрация может пропадать.", false);

        var footer = new Panel { Bounds = new Rectangle(sideW, ClientSize.Height - footerH, ClientSize.Width - sideW, footerH), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, BackColor = sideBg };
        footer.Paint += (s, e) => { using (var pen = new Pen(borderCol, 1)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        Controls.Add(footer);
        status = AddLabel(footer, "Изменения сохраняются автоматически.", S(26), S(16), Math.Max(S(240), footer.Width - S(52)), S(22), 9, muted, false);
        status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

        autoSaveTimer.Interval = 700;
        autoSaveTimer.Tick += AutoSaveTick;

        foreach (var kv in controls)
        {
            initial[kv.Key] = Current(kv.Key);
            var tog = kv.Value as ToggleSwitch;
            var num = kv.Value as NumericUpDown;
            var cb = kv.Value as ComboBox;
            var tb = kv.Value as TextBox;
            if (tog != null) tog.CheckedChanged += (sender, e) => { UpdateDependencies(); Changed(); };
            else if (num != null) { num.ValueChanged += (sender, e) => Changed(); num.TextChanged += (sender, e) => Changed(); }
            else if (cb != null) cb.SelectedIndexChanged += (sender, e) => Changed();
            else if (tb != null) tb.TextChanged += (sender, e) => Changed();
        }
        UpdateDependencies();
        ShowPage(0);

        liveTimer.Interval = 1200;
        liveTimer.Tick += (s, e) => PollLiveStatus();
        liveTimer.Start();
        PollLiveStatus();
    }

    void PollLiveStatus()
    {
        try
        {
            using (var mmf = MemoryMappedFile.OpenExisting("Local\\ds5haptics-status"))
            using (var acc = mmf.CreateViewAccessor(0, 512, MemoryMappedFileAccess.Read))
            {
                byte[] buf = new byte[512];
                acc.ReadArray(0, buf, 0, 512);
                int len = Array.IndexOf(buf, (byte)0);
                if (len < 0) len = 512;
                string txt = Encoding.UTF8.GetString(buf, 0, len);
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in txt.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                bool bt = map.ContainsKey("bt") && map["bt"] == "1";
                string mode = map.ContainsKey("mode") ? map["mode"].ToUpperInvariant() : "PS5";
                int batt = -1;
                if (map.ContainsKey("battery")) int.TryParse(map["battery"], out batt);
                bool chg = map.ContainsKey("charging") && map["charging"] == "1";
                string game = map.ContainsKey("game") ? map["game"] : "";
                string preset = map.ContainsKey("preset") ? map["preset"] : "";

                liveConnLbl.Text = bt ? ("●  Подключён • " + mode) : "●  Геймпад отключён";
                liveConnLbl.ForeColor = bt ? okGreen : Color.FromArgb(248, 113, 113);
                liveBattLbl.Text = batt >= 0 ? ("Заряд: " + batt + "%" + (chg ? " (заряжается)" : "")) : "Заряд: нет данных";
                liveBattLbl.ForeColor = batt >= 0 && batt <= 20 ? Color.FromArgb(248, 113, 113) : ink;
                liveBattBar.Percent = batt;
                liveBattBar.Charging = chg;
                liveBattBar.Invalidate();

                liveCurrentGame = game;
                if (!string.IsNullOrEmpty(game))
                {
                    string gLabel = game + (string.IsNullOrEmpty(preset) ? "" : " (" + preset + ")");
                    liveGameLbl.Text = "Игра: " + gLabel;
                    liveGameLbl.ForeColor = ink;
                    liveConfigGameBtn.Enabled = true;
                }
                else
                {
                    liveGameLbl.Text = "Игра: рабочий стол";
                    liveGameLbl.ForeColor = muted;
                    liveConfigGameBtn.Enabled = false;
                }
                return;
            }
        }
        catch { }

        liveConnLbl.Text = "●  ds5haptics не запущен";
        liveConnLbl.ForeColor = muted;
        liveBattLbl.Text = "Заряд: —";
        liveBattLbl.ForeColor = muted;
        liveBattBar.Percent = -1;
        liveBattBar.Invalidate();
        liveGameLbl.Text = "Игра: —";
        liveGameLbl.ForeColor = muted;
        liveCurrentGame = "";
        liveConfigGameBtn.Enabled = false;
    }

    void OpenCurrentGameProfile()
    {
        if (string.IsNullOrEmpty(liveCurrentGame)) return;
        string name = liveCurrentGame.Trim().ToLowerInvariant();
        if (name.EndsWith(".exe")) name = name.Substring(0, name.Length - 4);
        if (string.IsNullOrEmpty(name)) return;

        string text = File.ReadAllText(ini, Encoding.UTF8);
        var secs = IniHelper.ListGameSections(text);
        string existing = secs.FirstOrDefault(s => name.Contains(s.ToLowerInvariant()));
        if (existing == null)
        {
            byte[] bytes = File.ReadAllBytes(ini);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
            string updated = IniHelper.UpsertSection(text, name, new Dictionary<string, string> { { "mode", "xbox" } });
            IniHelper.WriteAtomic(ini, updated, bom);
            existing = name;
        }
        ShowPage(2);
        RefreshProfileList(existing);
    }

    static Icon CreateGamepadIcon()
    {
        try
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var body = new SolidBrush(Color.FromArgb(79, 124, 255)))
                using (var dot = new SolidBrush(Color.White))
                {
                    g.FillEllipse(body, 2, 11, 11, 16);
                    g.FillEllipse(body, 19, 11, 11, 16);
                    g.FillRectangle(body, 7, 9, 18, 12);
                    g.FillEllipse(dot, 7, 13, 4, 4);
                    g.FillEllipse(dot, 21, 13, 4, 4);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
        catch { return SystemIcons.Application; }
    }

    void AddSideToolButton(Panel side, string text, int top, int sideW, EventHandler onClick)
    {
        var b = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.FromArgb(203, 213, 225),
            BackColor = Color.FromArgb(30, 39, 60),
            Font = new Font("Segoe UI", 9),
            Bounds = new Rectangle(S(14), top, sideW - S(28), S(32)),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = borderCol;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 54, 84);
        b.Click += onClick;
        side.Controls.Add(b);
    }

    static Label AddLabel(Control p, string text, int x, int y, int w, int h, float size, Color color, bool bold)
    {
        var l = new Label { Text = text, Bounds = new Rectangle(x, y, w, h), ForeColor = color, BackColor = Color.Transparent, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular) };
        p.Controls.Add(l);
        return l;
    }

    void AddSectionHeader(string page, string title)
    {
        int w = Math.Max(S(380), pages[page].ClientSize.Width - S(28));
        if (offsets[page] > S(10)) offsets[page] += S(8);
        var l = AddLabel(pages[page], title, S(8), offsets[page], w, S(20), 8.5f, accent, true);
        l.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        offsets[page] += S(24);
    }

    ModernCard Card(string page, string key, int heightPx)
    {
        int w = Math.Max(S(380), pages[page].ClientSize.Width - S(28));
        int h = S(heightPx);
        var p = new ModernCard
        {
            Bounds = new Rectangle(S(4), offsets[page], w, h),
            FillColor = cardBg, BorderColor = borderCol, Radius = S(8),
            BackColor = bg,
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
        };
        offsets[page] += h + S(8);
        pages[page].Controls.Add(p);
        if (!string.IsNullOrEmpty(key)) cards[key] = p;
        return p;
    }

    void AddNumber(string page, string key, string title, string help, int min, int max, int step, decimal fallback, decimal scale)
    {
        var p = Card(page, key, 114);
        var lt = AddLabel(p, title, S(16), S(10), p.Width - S(32), S(24), 10, ink, true);
        lt.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        var lh = AddLabel(p, help, S(17), S(35), p.Width - S(34), S(28), 8.5f, muted, false);
        lh.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        decimal value;
        if (!decimal.TryParse(IniHelper.GetGeneralValue(initialText, key, fallback.ToString(CultureInfo.InvariantCulture)), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            value = fallback;
        var box = new NumericUpDown
        {
            Minimum = min, Maximum = max, Increment = step,
            Bounds = new Rectangle(p.Width - S(104), S(72), S(86), S(26)),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            BackColor = inputBg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle
        };
        box.Value = Math.Max(min, Math.Min(max, value * scale));
        p.Controls.Add(box);
        controls[key] = box;
        scales[key] = scale;

        var slider = new TrackBar
        {
            Bounds = new Rectangle(S(12), S(68), Math.Max(S(120), p.Width - S(128)), S(34)),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            Minimum = min, Maximum = max, TickStyle = TickStyle.None,
            SmallChange = step, LargeChange = Math.Max(1, step * 10),
            Value = (int)box.Value, BackColor = cardBg
        };
        slider.ValueChanged += (s, e) => { if (box.Value != slider.Value) box.Value = slider.Value; };
        box.ValueChanged += (s, e) => { int v = (int)box.Value; if (slider.Value != v) slider.Value = v; };
        p.Controls.Add(slider);
    }

    void AddToggle(string page, string key, string title, string help, bool fallback)
    {
        var p = Card(page, key, 68);
        string v = IniHelper.GetGeneralValue(initialText, key, fallback ? "yes" : "no").ToLowerInvariant();
        var lt = AddLabel(p, title, S(16), S(10), p.Width - S(92), S(22), 10, ink, true);
        lt.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        var lh = AddLabel(p, help, S(16), S(34), p.Width - S(92), S(26), 8.5f, muted, false);
        lh.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        var tog = new ToggleSwitch
        {
            Bounds = new Rectangle(p.Width - S(64), S(20), S(48), S(28)),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Checked = v == "yes" || v == "true" || v == "1" || v == "si" || v == "sí"
        };
        p.Controls.Add(tog);
        controls[key] = tog;
    }

    void AddCombo(string page, string key, string title, string help, ChoiceItem[] items, string fallback)
    {
        var p = Card(page, key, 108);
        var lt = AddLabel(p, title, S(16), S(10), p.Width - S(32), S(24), 10, ink, true);
        lt.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        var lh = AddLabel(p, help, S(17), S(35), p.Width - S(34), S(28), 8.5f, muted, false);
        lh.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        string cur = IniHelper.GetGeneralValue(initialText, key, fallback).ToLowerInvariant();
        var cb = MakeDarkCombo(items, cur, S(17), S(68), Math.Min(S(400), p.Width - S(34)));
        cb.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        p.Controls.Add(cb);
        controls[key] = cb;
    }

    void AddTriggersCard(string page)
    {
        var p = Card(page, "triggers_group", 142);
        var lt = AddLabel(p, "Эффекты левого (L2) и правого (R2) курков", S(16), S(10), p.Width - S(180), S(24), 10, ink, true);
        lt.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        var lh = AddLabel(p, "Работают в играх без нативной поддержки DualSense (режимы Xbox и PS4).", S(17), S(34), p.Width - S(180), S(22), 8.5f, muted, false);
        lh.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        var testBtn = new Button
        {
            Text = "Проверить курки",
            Bounds = new Rectangle(p.Width - S(156), S(14), S(140), S(32)),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White,
            Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand
        };
        testBtn.FlatAppearance.BorderSize = 0;
        testBtn.Click += (s, e) => TestTriggers();
        p.Controls.Add(testBtn);

        AddLabel(p, "L2:", S(17), S(68), S(32), S(24), 9.5f, muted, true);
        var cbL = MakeDarkCombo(TriggerChoices(false), IniHelper.GetGeneralValue(initialText, "trigger_l", "off"), S(50), S(64), S(260));
        p.Controls.Add(cbL);
        controls["trigger_l"] = cbL;

        AddLabel(p, "R2:", S(17), S(104), S(32), S(24), 9.5f, muted, true);
        var cbR = MakeDarkCombo(TriggerChoices(false), IniHelper.GetGeneralValue(initialText, "trigger_r", "off"), S(50), S(100), S(260));
        p.Controls.Add(cbR);
        controls["trigger_r"] = cbR;
    }

    ComboBox MakeDarkCombo(ChoiceItem[] items, string cur, int x, int y, int w)
    {
        var cb = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            DrawMode = DrawMode.OwnerDrawFixed,
            FlatStyle = FlatStyle.Flat,
            ItemHeight = S(22),
            Bounds = new Rectangle(x, y, w, S(28)),
            Font = new Font("Segoe UI", 9.5f),
            BackColor = inputBg, ForeColor = ink
        };
        cb.DrawItem += (s, e) =>
        {
            if (e.Index < 0) return;
            bool selItem = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bgC = selItem ? accent : inputBg;
            Color fgC = cb.Enabled ? (selItem ? Color.White : ink) : muted;
            using (var br = new SolidBrush(bgC)) e.Graphics.FillRectangle(br, e.Bounds);
            TextRenderer.DrawText(e.Graphics, cb.Items[e.Index].ToString(), cb.Font, e.Bounds, fgC, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        int sel = 0;
        for (int i = 0; i < items.Length; i++)
        {
            cb.Items.Add(items[i]);
            if (items[i].Value.Equals(cur ?? "", StringComparison.OrdinalIgnoreCase)) sel = i;
        }
        cb.SelectedIndex = sel;
        return cb;
    }

    void AddText(string page, string key, string title, string help, string fallback)
    {
        var p = Card(page, key, 108);
        var lt = AddLabel(p, title, S(16), S(10), p.Width - S(32), S(24), 10, ink, true);
        lt.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        var lh = AddLabel(p, help, S(17), S(35), p.Width - S(34), S(28), 8.5f, muted, false);
        lh.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        var tb = new TextBox
        {
            Text = IniHelper.GetGeneralValue(initialText, key, fallback),
            Bounds = new Rectangle(S(17), S(68), Math.Min(S(320), p.Width - S(34)), S(26)),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            Font = new Font("Segoe UI", 9.5f),
            BackColor = inputBg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle
        };
        p.Controls.Add(tb);
        controls[key] = tb;
    }

    static ChoiceItem[] TriggerChoices(bool includeInherit)
    {
        var list = new List<ChoiceItem>();
        if (includeInherit) list.Add(new ChoiceItem("", "Как в общих / авто"));
        list.Add(new ChoiceItem("off", "Выключен (мягкий курок)"));
        list.Add(new ChoiceItem("weapon", "Выстрел (упор и щелчок)"));
        list.Add(new ChoiceItem("resistance", "Педаль (плавное сопротивление)"));
        list.Add(new ChoiceItem("bow", "Тяжёлая натяжка (лук / удар)"));
        list.Add(new ChoiceItem("hair", "Короткий ход (быстрый клик)"));
        list.Add(new ChoiceItem("vibrate", "Вибрация при нажатии"));
        return list.ToArray();
    }

    static Color ParseColorOrDefault(string hex, Color fallback)
    {
        try
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string s = hex.Trim();
            if (!s.StartsWith("#")) s = "#" + s;
            if (s.Length == 7) return ColorTranslator.FromHtml(s);
        }
        catch { }
        return fallback;
    }

    void AddColor(string page, string key, string title, string help)
    {
        var p = Card(page, key, 108);
        var lt = AddLabel(p, title, S(16), S(10), p.Width - S(32), S(24), 10, ink, true);
        lt.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        var lh = AddLabel(p, help, S(17), S(35), p.Width - S(34), S(26), 8.5f, muted, false);
        lh.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        string cur = IniHelper.GetGeneralValue(initialText, key, "");
        var tb = new TextBox
        {
            Text = cur,
            Bounds = new Rectangle(S(17), S(68), S(116), S(26)),
            Font = new Font("Segoe UI", 9.5f),
            BackColor = inputBg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle
        };
        var pick = new Button
        {
            Text = "Выбрать цвет",
            Bounds = new Rectangle(S(142), S(67), S(124), S(28)),
            FlatStyle = FlatStyle.Flat, BackColor = ParseColorOrDefault(cur, accent), ForeColor = Color.White, Cursor = Cursors.Hand
        };
        pick.FlatAppearance.BorderSize = 0;
        var reset = new Button
        {
            Text = "Авто",
            Bounds = new Rectangle(S(274), S(67), S(72), S(28)),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 52, 78), ForeColor = ink, Cursor = Cursors.Hand
        };
        reset.FlatAppearance.BorderSize = 0;
        pick.Click += (s, e) =>
        {
            using (var cd = new ColorDialog { Color = ParseColorOrDefault(tb.Text, accent), FullOpen = true })
            {
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    tb.Text = string.Format("#{0:X2}{1:X2}{2:X2}", cd.Color.R, cd.Color.G, cd.Color.B);
                    pick.BackColor = cd.Color;
                }
            }
        };
        reset.Click += (s, e) => { tb.Text = ""; pick.BackColor = accent; };
        p.Controls.Add(tb);
        p.Controls.Add(pick);
        p.Controls.Add(reset);
        controls[key] = tb;
    }

    void BuildProfilesPage(Panel page)
    {
        int w = Math.Max(S(480), page.ClientSize.Width - S(16));
        int h = Math.Max(S(400), page.ClientSize.Height - S(14));
        int listW = S(198);

        var leftCard = new ModernCard { Bounds = new Rectangle(S(4), S(4), listW, h), FillColor = cardBg, BorderColor = borderCol, Radius = S(8), BackColor = bg, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom };
        page.Controls.Add(leftCard);
        AddLabel(leftCard, "Игры в ini", S(14), S(12), listW - S(28), S(22), 10, ink, true);

        profileList = new ListBox
        {
            Bounds = new Rectangle(S(12), S(40), listW - S(24), h - S(98)),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = inputBg, ForeColor = ink,
            Font = new Font("Segoe UI", 9.5f),
            IntegralHeight = false
        };
        profileList.SelectedIndexChanged += (s, e) => LoadSelectedProfile();
        leftCard.Controls.Add(profileList);

        int btnW = (listW - S(30)) / 2;
        var addBtn = new Button
        {
            Text = "+ Добавить",
            Bounds = new Rectangle(S(12), h - S(46), btnW, S(34)),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White, Cursor = Cursors.Hand
        };
        addBtn.FlatAppearance.BorderSize = 0;
        addBtn.Click += (s, e) => AddProfileDialog();
        leftCard.Controls.Add(addBtn);

        profDeleteBtn = new Button
        {
            Text = "Удалить",
            Bounds = new Rectangle(S(18) + btnW, h - S(46), btnW, S(34)),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 52, 78), ForeColor = ink, Cursor = Cursors.Hand, Enabled = false
        };
        profDeleteBtn.FlatAppearance.BorderSize = 0;
        profDeleteBtn.Click += (s, e) => DeleteSelectedProfile();
        leftCard.Controls.Add(profDeleteBtn);

        profileEditor = new ModernCard
        {
            Bounds = new Rectangle(listW + S(14), S(4), Math.Max(S(280), w - listW - S(14)), h),
            FillColor = cardBg, BorderColor = borderCol, Radius = S(8), BackColor = bg,
            AutoScroll = true,
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom
        };
        page.Controls.Add(profileEditor);

        profileTitle = AddLabel(profileEditor, "Выберите игру слева или добавьте новую", S(18), S(14), profileEditor.Width - S(36), S(28), 11.5f, ink, true);
        profileTitle.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        int y = S(52);
        int colX = S(192);
        int stepY = S(40);

        AddLabel(profileEditor, "Пресет жанра:", S(18), y + S(4), S(170), S(22), 9.5f, accent, true);
        profGenre = MakeDarkCombo(new[] {
            new ChoiceItem("shooter", "Шутер"),
            new ChoiceItem("racing", "Гонки"),
            new ChoiceItem("rpg", "Экшен / RPG"),
            new ChoiceItem("sport", "Спорт / Файтинг")
        }, "shooter", colX, y, S(138));
        profGenreApplyBtn = new Button { Text = "Применить", Bounds = new Rectangle(colX + S(144), y - S(1), S(96), S(30)), FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White, Cursor = Cursors.Hand };
        profGenreApplyBtn.FlatAppearance.BorderSize = 0;
        profGenreApplyBtn.Click += (s, e) => ApplyGenrePresetToProfile();
        profileEditor.Controls.Add(profGenre);
        profileEditor.Controls.Add(profGenreApplyBtn);
        y += stepY + S(6);

        AddLabel(profileEditor, "Режим геймпада:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profMode = MakeProfileCombo(profileEditor, colX, y, new[] {
            new ChoiceItem("", "Как в общих"),
            new ChoiceItem("ps5", "PS5 (DualSense)"),
            new ChoiceItem("ps4", "PS4 (DualShock 4)"),
            new ChoiceItem("xbox", "Xbox 360")
        });
        y += stepY;

        AddLabel(profileEditor, "Курок L2 (Xbox/PS4):", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profTrigL = MakeProfileCombo(profileEditor, colX, y, TriggerChoices(true));
        y += stepY;

        AddLabel(profileEditor, "Курок R2 (Xbox/PS4):", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profTrigR = MakeProfileCombo(profileEditor, colX, y, TriggerChoices(true));
        y += stepY;

        AddLabel(profileEditor, "Сила вибрации, %:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profHapCustom = new ToggleSwitch { Bounds = new Rectangle(colX, y + S(1), S(44), S(26)) };
        profHapVal = new NumericUpDown { Minimum = 0, Maximum = 1000, Value = 100, Bounds = new Rectangle(colX + S(54), y, S(90), S(26)), Enabled = false, BackColor = inputBg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle };
        profHapCustom.CheckedChanged += (s, e) => { profHapVal.Enabled = profHapCustom.Checked; SaveCurrentProfile(); };
        profHapVal.ValueChanged += (s, e) => SaveCurrentProfile();
        profileEditor.Controls.Add(profHapCustom);
        profileEditor.Controls.Add(profHapVal);
        y += stepY;

        AddLabel(profileEditor, "Фон вибрации, %:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profAmbCustom = new ToggleSwitch { Bounds = new Rectangle(colX, y + S(1), S(44), S(26)) };
        profAmbVal = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 55, Bounds = new Rectangle(colX + S(54), y, S(90), S(26)), Enabled = false, BackColor = inputBg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle };
        profAmbCustom.CheckedChanged += (s, e) => { profAmbVal.Enabled = profAmbCustom.Checked; SaveCurrentProfile(); };
        profAmbVal.ValueChanged += (s, e) => SaveCurrentProfile();
        profileEditor.Controls.Add(profAmbCustom);
        profileEditor.Controls.Add(profAmbVal);
        y += stepY;

        AddLabel(profileEditor, "Динамик игры, %:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profSpkCustom = new ToggleSwitch { Bounds = new Rectangle(colX, y + S(1), S(44), S(26)) };
        profSpkVal = new NumericUpDown { Minimum = 0, Maximum = 1000, Value = 100, Bounds = new Rectangle(colX + S(54), y, S(90), S(26)), Enabled = false, BackColor = inputBg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle };
        profSpkCustom.CheckedChanged += (s, e) => { profSpkVal.Enabled = profSpkCustom.Checked; SaveCurrentProfile(); };
        profSpkVal.ValueChanged += (s, e) => SaveCurrentProfile();
        profileEditor.Controls.Add(profSpkCustom);
        profileEditor.Controls.Add(profSpkVal);
        y += stepY;

        AddLabel(profileEditor, "Вибрация от звуков:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profSimHap = MakeProfileCombo(profileEditor, colX, y, new[] {
            new ChoiceItem("", "Как в общих"),
            new ChoiceItem("yes", "Включена"),
            new ChoiceItem("no", "Выключена")
        });
        y += stepY;

        AddLabel(profileEditor, "Чувствительность:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        var sensItems = new List<ChoiceItem> { new ChoiceItem("", "Как в общих") };
        for (int i = 1; i <= 10; i++) sensItems.Add(new ChoiceItem(i.ToString(CultureInfo.InvariantCulture), i.ToString(CultureInfo.InvariantCulture)));
        profSens = MakeProfileCombo(profileEditor, colX, y, sensItems.ToArray());
        y += stepY;

        AddLabel(profileEditor, "Макс. громкость:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profMaxVol = MakeProfileCombo(profileEditor, colX, y, new[] {
            new ChoiceItem("", "Как в общих"),
            new ChoiceItem("yes", "Да (игнорировать игру)"),
            new ChoiceItem("no", "Нет")
        });
        y += stepY;

        AddLabel(profileEditor, "Цвет подсветки:", S(18), y + S(4), S(170), S(22), 9.5f, muted, false);
        profColorBtn = new Button { Text = "Авто", Bounds = new Rectangle(colX, y, S(120), S(28)), FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White, Cursor = Cursors.Hand };
        profColorBtn.FlatAppearance.BorderSize = 0;
        profColorBtn.Click += (s, e) =>
        {
            using (var cd = new ColorDialog { Color = ParseColorOrDefault(profColorHex, accent), FullOpen = true })
            {
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    profColorHex = string.Format("#{0:X2}{1:X2}{2:X2}", cd.Color.R, cd.Color.G, cd.Color.B);
                    profColorBtn.BackColor = cd.Color;
                    profColorBtn.Text = profColorHex;
                    SaveCurrentProfile();
                }
            }
        };
        profColorAutoBtn = new Button { Text = "Сбросить", Bounds = new Rectangle(colX + S(128), y, S(86), S(28)), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 52, 78), ForeColor = ink, Cursor = Cursors.Hand };
        profColorAutoBtn.FlatAppearance.BorderSize = 0;
        profColorAutoBtn.Click += (s, e) => { profColorHex = ""; profColorBtn.BackColor = accent; profColorBtn.Text = "Авто"; SaveCurrentProfile(); };
        profileEditor.Controls.Add(profColorBtn);
        profileEditor.Controls.Add(profColorAutoBtn);

        SetProfileEditorEnabled(false);
        RefreshProfileList(null);
    }

    ComboBox MakeProfileCombo(Panel parent, int x, int y, ChoiceItem[] items)
    {
        var cb = MakeDarkCombo(items, "", x, y, S(214));
        cb.SelectedIndexChanged += (s, e) => SaveCurrentProfile();
        parent.Controls.Add(cb);
        return cb;
    }

    void SetProfileEditorEnabled(bool en)
    {
        profGenre.Enabled = en;
        profGenreApplyBtn.Enabled = en;
        profMode.Enabled = en;
        profTrigL.Enabled = en;
        profTrigR.Enabled = en;
        profHapCustom.Enabled = en;
        profHapVal.Enabled = en && profHapCustom.Checked;
        profAmbCustom.Enabled = en;
        profAmbVal.Enabled = en && profAmbCustom.Checked;
        profSpkCustom.Enabled = en;
        profSpkVal.Enabled = en && profSpkCustom.Checked;
        profSimHap.Enabled = en;
        profSens.Enabled = en;
        profMaxVol.Enabled = en;
        profColorBtn.Enabled = en;
        profColorAutoBtn.Enabled = en;
        profDeleteBtn.Enabled = en;
    }

    void ApplyGenrePresetToProfile()
    {
        if (string.IsNullOrEmpty(selectedProfile)) return;
        string g = ComboVal(profGenre);
        suppressEvents = true;
        if (g == "shooter")
        {
            SelectComboValue(profTrigL, "resistance");
            SelectComboValue(profTrigR, "weapon");
            profAmbCustom.Checked = true; profAmbVal.Value = 20;
            profColorHex = "#E03020";
        }
        else if (g == "racing")
        {
            SelectComboValue(profTrigL, "resistance");
            SelectComboValue(profTrigR, "resistance");
            profAmbCustom.Checked = true; profAmbVal.Value = 45;
            profColorHex = "#1090FF";
        }
        else if (g == "rpg")
        {
            SelectComboValue(profTrigL, "off");
            SelectComboValue(profTrigR, "bow");
            profAmbCustom.Checked = true; profAmbVal.Value = 30;
            profColorHex = "#8A38F5";
        }
        else
        {
            SelectComboValue(profTrigL, "off");
            SelectComboValue(profTrigR, "off");
            profAmbCustom.Checked = true; profAmbVal.Value = 15;
            profColorHex = "#18C860";
        }
        profColorBtn.BackColor = ParseColorOrDefault(profColorHex, accent);
        profColorBtn.Text = profColorHex;
        SetProfileEditorEnabled(true);
        suppressEvents = false;
        SaveCurrentProfile();
    }

    void RefreshProfileList(string selectName)
    {
        string text = File.ReadAllText(ini, Encoding.UTF8);
        var secs = IniHelper.ListGameSections(text);
        suppressEvents = true;
        profileList.Items.Clear();
        foreach (var s in secs) profileList.Items.Add(s);
        if (!string.IsNullOrEmpty(selectName))
        {
            int idx = profileList.FindStringExact(selectName);
            if (idx >= 0) profileList.SelectedIndex = idx;
        }
        else if (profileList.Items.Count > 0)
        {
            profileList.SelectedIndex = 0;
        }
        suppressEvents = false;
        LoadSelectedProfile();
    }

    void LoadSelectedProfile()
    {
        if (suppressEvents) return;
        selectedProfile = profileList.SelectedItem as string;
        if (string.IsNullOrEmpty(selectedProfile))
        {
            profileTitle.Text = "Нет профилей игр. Нажмите «+ Добавить».";
            SetProfileEditorEnabled(false);
            return;
        }
        string text = File.ReadAllText(ini, Encoding.UTF8);
        suppressEvents = true;
        profileTitle.Text = "Профиль [" + selectedProfile + "]";
        SelectComboValue(profMode, IniHelper.GetSectionValue(text, selectedProfile, "mode", ""));
        SelectComboValue(profTrigL, IniHelper.GetSectionValue(text, selectedProfile, "trigger_l", ""));
        SelectComboValue(profTrigR, IniHelper.GetSectionValue(text, selectedProfile, "trigger_r", ""));
        SelectComboValue(profSimHap, NormalizeBoolChoice(IniHelper.GetSectionValue(text, selectedProfile, "simulated_haptics", "")));
        SelectComboValue(profSens, IniHelper.GetSectionValue(text, selectedProfile, "sensitivity", ""));
        SelectComboValue(profMaxVol, NormalizeBoolChoice(IniHelper.GetSectionValue(text, selectedProfile, "max_controller_volume", "")));

        string hapStr = IniHelper.GetSectionValue(text, selectedProfile, "haptics", "");
        decimal hv;
        if (!string.IsNullOrEmpty(hapStr) && decimal.TryParse(hapStr.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out hv))
        {
            profHapCustom.Checked = true;
            profHapVal.Value = Math.Max(0, Math.Min(1000, hv * 100));
        }
        else { profHapCustom.Checked = false; profHapVal.Value = 100; }

        string ambStr = IniHelper.GetSectionValue(text, selectedProfile, "haptic_ambient", "");
        decimal av;
        if (!string.IsNullOrEmpty(ambStr) && decimal.TryParse(ambStr.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out av))
        {
            profAmbCustom.Checked = true;
            profAmbVal.Value = Math.Max(0, Math.Min(100, av));
        }
        else { profAmbCustom.Checked = false; profAmbVal.Value = 55; }

        string spkStr = IniHelper.GetSectionValue(text, selectedProfile, "speaker", "");
        decimal sv;
        if (!string.IsNullOrEmpty(spkStr) && decimal.TryParse(spkStr.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sv))
        {
            profSpkCustom.Checked = true;
            profSpkVal.Value = Math.Max(0, Math.Min(1000, sv * 100));
        }
        else { profSpkCustom.Checked = false; profSpkVal.Value = 100; }

        profColorHex = IniHelper.GetSectionValue(text, selectedProfile, "light_color", "");
        profColorBtn.BackColor = ParseColorOrDefault(profColorHex, accent);
        profColorBtn.Text = string.IsNullOrEmpty(profColorHex) ? "Авто" : profColorHex;

        SetProfileEditorEnabled(true);
        suppressEvents = false;
    }

    static string NormalizeBoolChoice(string v)
    {
        if (string.IsNullOrEmpty(v)) return "";
        string l = v.Trim().ToLowerInvariant();
        if (l == "yes" || l == "si" || l == "sí" || l == "1" || l == "true") return "yes";
        if (l == "no" || l == "0" || l == "false") return "no";
        return "";
    }

    static void SelectComboValue(ComboBox cb, string val)
    {
        for (int i = 0; i < cb.Items.Count; i++)
        {
            var it = cb.Items[i] as ChoiceItem;
            if (it != null && it.Value.Equals(val ?? "", StringComparison.OrdinalIgnoreCase)) { cb.SelectedIndex = i; return; }
        }
        cb.SelectedIndex = 0;
    }

    static string ComboVal(ComboBox cb)
    {
        var it = cb.SelectedItem as ChoiceItem;
        return it == null ? "" : it.Value;
    }

    void SaveCurrentProfile()
    {
        if (suppressEvents || string.IsNullOrEmpty(selectedProfile)) return;
        try
        {
            byte[] bytes = File.ReadAllBytes(ini);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
            string text = File.ReadAllText(ini, Encoding.UTF8);
            var vals = new Dictionary<string, string>();
            string m = ComboVal(profMode); vals["mode"] = string.IsNullOrEmpty(m) ? null : m;
            string tl = ComboVal(profTrigL); vals["trigger_l"] = string.IsNullOrEmpty(tl) ? null : tl;
            string tr = ComboVal(profTrigR); vals["trigger_r"] = string.IsNullOrEmpty(tr) ? null : tr;
            string sh = ComboVal(profSimHap); vals["simulated_haptics"] = string.IsNullOrEmpty(sh) ? null : sh;
            string sn = ComboVal(profSens); vals["sensitivity"] = string.IsNullOrEmpty(sn) ? null : sn;
            string mv = ComboVal(profMaxVol); vals["max_controller_volume"] = string.IsNullOrEmpty(mv) ? null : mv;
            vals["haptics"] = profHapCustom.Checked ? (profHapVal.Value / 100m).ToString(CultureInfo.InvariantCulture) : null;
            vals["haptic_ambient"] = profAmbCustom.Checked ? profAmbVal.Value.ToString(CultureInfo.InvariantCulture) : null;
            vals["speaker"] = profSpkCustom.Checked ? (profSpkVal.Value / 100m).ToString(CultureInfo.InvariantCulture) : null;
            vals["light_color"] = string.IsNullOrEmpty(profColorHex) ? null : profColorHex;
            string updated = IniHelper.UpsertSection(text, selectedProfile, vals);
            IniHelper.WriteAtomic(ini, updated, bom);
            status.Text = "Профиль [" + selectedProfile + "] сохранён.";
            status.ForeColor = okGreen;
        }
        catch (Exception ex)
        {
            status.Text = "Не удалось сохранить профиль: " + ex.Message;
            status.ForeColor = Color.FromArgb(248, 113, 113);
        }
    }

    void AddProfileDialog()
    {
        using (var dlg = new Form
        {
            AutoScaleMode = AutoScaleMode.None,
            Text = "Добавить профиль игры",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(420), S(185)),
            BackColor = bg, ForeColor = ink,
            Font = new Font("Segoe UI", 9.5f)
        })
        {
            dlg.HandleCreated += (s, e) => { try { int d = 1; DwmSetWindowAttribute(dlg.Handle, 20, ref d, sizeof(int)); } catch { } };
            AddLabel(dlg, "Имя .exe игры (или часть имени, например darksouls):", S(16), S(14), S(388), S(24), 9.5f, ink, false);
            var input = new ComboBox { Bounds = new Rectangle(S(16), S(44), S(388), S(30)), BackColor = inputBg, ForeColor = ink, FlatStyle = FlatStyle.Flat };
            try
            {
                var procs = Process.GetProcesses()
                    .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrEmpty(p.ProcessName); } catch { return false; } })
                    .Select(p => p.ProcessName.ToLowerInvariant())
                    .Distinct().OrderBy(x => x).ToArray();
                foreach (var pr in procs) input.Items.Add(pr);
            }
            catch { }
            dlg.Controls.Add(input);
            AddLabel(dlg, "Можно выбрать запущенную программу из списка или ввести вручную.", S(16), S(82), S(388), S(34), 8.5f, muted, false);

            var ok = new Button { Text = "Добавить", DialogResult = DialogResult.OK, Bounds = new Rectangle(S(212), S(132), S(94), S(34)), FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White };
            ok.FlatAppearance.BorderSize = 0;
            var cancel = new Button { Text = "Отмена", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(S(312), S(132), S(92), S(34)), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 52, 78), ForeColor = ink };
            cancel.FlatAppearance.BorderSize = 0;
            dlg.Controls.Add(ok);
            dlg.Controls.Add(cancel);
            dlg.AcceptButton = ok;
            dlg.CancelButton = cancel;

            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                string name = input.Text.Trim().ToLowerInvariant();
                if (name.EndsWith(".exe")) name = name.Substring(0, name.Length - 4);
                name = Regex.Replace(name, @"[\[\]\r\n]", "").Trim();
                if (string.IsNullOrEmpty(name) || name == "general") return;

                byte[] bytes = File.ReadAllBytes(ini);
                bool bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
                string text = File.ReadAllText(ini, Encoding.UTF8);
                var initVals = new Dictionary<string, string> { { "mode", "xbox" } };
                string updated = IniHelper.UpsertSection(text, name, initVals);
                IniHelper.WriteAtomic(ini, updated, bom);
                RefreshProfileList(name);
                status.Text = "Добавлен профиль [" + name + "].";
                status.ForeColor = okGreen;
            }
        }
    }

    void DeleteSelectedProfile()
    {
        if (string.IsNullOrEmpty(selectedProfile)) return;
        if (MessageBox.Show("Удалить профиль [" + selectedProfile + "]?", "Удаление профиля", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        byte[] bytes = File.ReadAllBytes(ini);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
        string text = File.ReadAllText(ini, Encoding.UTF8);
        string updated = IniHelper.DeleteSection(text, selectedProfile);
        IniHelper.WriteAtomic(ini, updated, bom);
        string removed = selectedProfile;
        RefreshProfileList(null);
        status.Text = "Профиль [" + removed + "] удалён.";
        status.ForeColor = muted;
    }

    void UpdateDependencies()
    {
        SetCardEnabled("auto_mode", IsChecked("auto_xbox"));
        SetCardEnabled("auto_wait", IsChecked("auto_xbox"));
        SetCardEnabled("sensitivity", IsChecked("simulated_haptics"));
        SetCardEnabled("haptic_ambient", IsChecked("simulated_haptics"));
        SetCardEnabled("voice_volume", IsChecked("voice"));
        SetCardEnabled("light_rhythm", IsChecked("screen_light"));
        SetCardEnabled("speaker_voices", IsChecked("simulated_speaker"));
    }

    bool IsChecked(string key)
    {
        Control c;
        if (controls.TryGetValue(key, out c) && c is ToggleSwitch) return ((ToggleSwitch)c).Checked;
        return true;
    }

    void SetCardEnabled(string key, bool en)
    {
        Panel p;
        if (cards.TryGetValue(key, out p)) { p.Enabled = en; p.Invalidate(); }
    }

    internal void ShowPage(int index)
    {
        foreach (string n in names)
        {
            pages[n].Visible = false;
            nav[n].BackColor = sideBg;
            nav[n].ForeColor = Color.FromArgb(203, 213, 225);
            nav[n].Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        }
        string selected = names[index];
        pages[selected].Visible = true;
        nav[selected].BackColor = Color.FromArgb(37, 52, 86);
        nav[selected].ForeColor = Color.White;
        nav[selected].Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        header.Text = selected;
        subtitle.Text = descriptions[index];
        if (selected == "Профили игр") RefreshProfileList(selectedProfile);
    }

    void Changed()
    {
        if (suppressEvents) return;
        pending = true;
        status.Text = "Сохраняем изменения…";
        status.ForeColor = muted;
        autoSaveTimer.Stop();
        autoSaveTimer.Start();
    }

    void AutoSaveTick(object sender, EventArgs e)
    {
        autoSaveTimer.Stop();
        if (pending) SaveFromUi();
    }

    string Current(string key)
    {
        Control ctrl = controls[key];
        if (ctrl is ToggleSwitch) return ((ToggleSwitch)ctrl).Checked ? "yes" : "no";
        if (ctrl is NumericUpDown) return ((NumericUpDown)ctrl).Value.ToString(CultureInfo.InvariantCulture);
        if (ctrl is ComboBox) return ComboVal((ComboBox)ctrl);
        if (ctrl is TextBox) return ((TextBox)ctrl).Text.Trim();
        return "";
    }

    void SaveFromUi()
    {
        try { ValidateChildren(); Save(); pending = false; }
        catch (Exception ex)
        {
            status.Text = "Не удалось сохранить изменения.";
            status.ForeColor = Color.FromArgb(248, 113, 113);
            MessageBox.Show(ex.Message, "Не удалось сохранить настройки", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        liveTimer.Stop();
        autoSaveTimer.Stop();
        if (pending)
        {
            SaveFromUi();
            if (pending) { e.Cancel = true; return; }
        }
        base.OnFormClosing(e);
    }

    void Save()
    {
        var updates = new Dictionary<string, string>();
        foreach (string key in controls.Keys)
        {
            string v = Current(key);
            if (v == initial[key]) continue;
            var num = controls[key] as NumericUpDown;
            updates[key] = num == null ? v : (num.Value / scales[key]).ToString(CultureInfo.InvariantCulture);
        }
        if (updates.Count == 0) { status.Text = "Нет изменений для сохранения."; return; }
        byte[] bytes = File.ReadAllBytes(ini);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
        string text = File.ReadAllText(ini, Encoding.UTF8);
        string updated = IniHelper.SetGeneralValues(text, updates);
        IniHelper.WriteAtomic(ini, updated, bom);
        foreach (string key in updates.Keys) initial[key] = Current(key);
        status.Text = "Сохранено. Приложение применит настройки в течение нескольких секунд.";
        status.ForeColor = okGreen;
    }

    void TestVibration()
    {
        string exe = Path.Combine(appDir, "ds5haptics.exe");
        if (!File.Exists(exe))
        {
            MessageBox.Show("Не найден ds5haptics.exe рядом с окном настроек.", "Тест вибрации", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            var psi = new ProcessStartInfo(exe, "test pulses 2") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = appDir };
            Process.Start(psi);
            status.Text = "Запущен короткий тест вибрации (2 сек.)…";
            status.ForeColor = accent;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Тест вибрации", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void TestTriggers()
    {
        string exe = Path.Combine(appDir, "ds5haptics.exe");
        if (!File.Exists(exe))
        {
            MessageBox.Show("Не найден ds5haptics.exe рядом с окном настроек.", "Проверка курков", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string l = ComboVal((ComboBox)controls["trigger_l"]);
        string r = ComboVal((ComboBox)controls["trigger_r"]);
        int str = (int)((NumericUpDown)controls["trigger_strength"]).Value;
        try
        {
            var psi = new ProcessStartInfo(exe, "test-triggers " + l + " " + r + " " + str) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = appDir };
            Process.Start(psi);
            status.Text = "Эффект курков активен на 4 секунды — понажимайте L2 и R2!";
            status.ForeColor = accent;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Проверка курков", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void OpenLogFile()
    {
        string log = Path.Combine(appDir, "ds5haptics.log");
        if (!File.Exists(log))
        {
            MessageBox.Show("Файл ds5haptics.log пока не создан.", "Лог", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try { Process.Start(new ProcessStartInfo(log) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Открыть лог", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void ResetDefaults()
    {
        if (MessageBox.Show("Сбросить общие настройки [general] к значениям по умолчанию?\nПрофили отдельных игр останутся нетронутыми.",
            "Сброс настроек", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        suppressEvents = true;
        SelectComboValue((ComboBox)controls["mode"], "ps5");
        ((NumericUpDown)controls["light_brightness"]).Value = 100;
        ((TextBox)controls["light_color"]).Text = "";
        ((NumericUpDown)controls["idle_light_off"]).Value = 0;
        ((NumericUpDown)controls["haptics"]).Value = 100;
        ((NumericUpDown)controls["low_battery"]).Value = 15;
        ((ToggleSwitch)controls["battery_saver"]).Checked = true;
        ((ToggleSwitch)controls["auto_presets"]).Checked = true;
        ((ToggleSwitch)controls["auto_xbox"]).Checked = true;
        SelectComboValue((ComboBox)controls["auto_mode"], "auto");
        ((NumericUpDown)controls["auto_wait"]).Value = 50;
        ((ToggleSwitch)controls["simulated_haptics"]).Checked = false;
        ((NumericUpDown)controls["sensitivity"]).Value = 5;
        ((NumericUpDown)controls["haptic_ambient"]).Value = 20;
        SelectComboValue((ComboBox)controls["trigger_l"], "off");
        SelectComboValue((ComboBox)controls["trigger_r"], "off");
        ((NumericUpDown)controls["trigger_strength"]).Value = 40;
        ((ToggleSwitch)controls["trigger_kick"]).Checked = false;
        ((ToggleSwitch)controls["touchpad_mouse"]).Checked = true;
        ((NumericUpDown)controls["speaker"]).Value = 100;
        ((ToggleSwitch)controls["max_controller_volume"]).Checked = false;
        ((ToggleSwitch)controls["shake"]).Checked = true;
        ((ToggleSwitch)controls["voice"]).Checked = false;
        ((NumericUpDown)controls["voice_volume"]).Value = 2;
        SelectComboValue((ComboBox)controls["language"], "auto");
        ((TextBox)controls["stats_hotkey"]).Text = "";
        ((ToggleSwitch)controls["restore_audio"]).Checked = true;
        ((ToggleSwitch)controls["mic_button_stats"]).Checked = true;
        ((ToggleSwitch)controls["steam_notice"]).Checked = true;
        ((ToggleSwitch)controls["screen_light"]).Checked = false;
        ((ToggleSwitch)controls["light_rhythm"]).Checked = true;
        ((ToggleSwitch)controls["dsx_mods"]).Checked = true;
        ((ToggleSwitch)controls["simulated_speaker"]).Checked = false;
        ((ToggleSwitch)controls["speaker_voices"]).Checked = false;
        ((ToggleSwitch)controls["fast_haptics"]).Checked = false;
        UpdateDependencies();
        suppressEvents = false;
        Changed();
    }

    internal void TestChange()
    {
        ((NumericUpDown)controls["light_brightness"]).Value = 16;
        ((NumericUpDown)controls["idle_light_off"]).Value = 10;
        ((NumericUpDown)controls["haptics"]).Text = "85";
        ((NumericUpDown)controls["speaker"]).Value = 120;
        ((ToggleSwitch)controls["battery_saver"]).Checked = false;
        SelectComboValue((ComboBox)controls["auto_mode"], "ps4");
    }
}

internal sealed class SteamNoticeForm : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    readonly string ini;
    readonly float dpiScale;
    readonly ToggleSwitch dontShowAgain;
    readonly Button closeSteamBtn;
    readonly Label steamStateLbl;

    int S(int px) { return (int)Math.Round(px * dpiScale); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); } catch { }
    }

    internal SteamNoticeForm(string iniPath, string capturePath)
    {
        ini = iniPath;
        using (var g = CreateGraphics()) { dpiScale = Math.Max(1.0f, g.DpiX / 96.0f); }

        Color bg = Color.FromArgb(15, 20, 32);
        Color cardBg = Color.FromArgb(26, 34, 52);
        Color borderCol = Color.FromArgb(40, 52, 78);
        Color ink = Color.FromArgb(241, 245, 249);
        Color muted = Color.FromArgb(148, 163, 184);
        Color accent = Color.FromArgb(79, 124, 255);
        Color warnCol = Color.FromArgb(245, 158, 11);
        Color okCol = Color.FromArgb(52, 211, 153);

        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "ds5haptics — Steam Input";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        ClientSize = new Size(S(540), S(412));
        BackColor = bg;
        ForeColor = ink;
        Font = new Font("Segoe UI", 9.5f);

        var title = new Label
        {
            Text = "Важно: Steam Input может перехватывать геймпад",
            Bounds = new Rectangle(S(24), S(20), S(492), S(30)),
            ForeColor = ink, Font = new Font("Segoe UI", 13, FontStyle.Bold)
        };
        Controls.Add(title);

        bool steamRunning = IsSteamRunning();
        steamStateLbl = new Label
        {
            Text = steamRunning ? "●  Steam сейчас запущен в фоне" : "●  Steam сейчас не запущен",
            Bounds = new Rectangle(S(24), S(54), S(320), S(22)),
            ForeColor = steamRunning ? warnCol : okCol,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        Controls.Add(steamStateLbl);

        closeSteamBtn = new Button
        {
            Text = "Закрыть Steam",
            Bounds = new Rectangle(S(386), S(50), S(130), S(28)),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 52, 78), ForeColor = ink,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand,
            Visible = steamRunning
        };
        closeSteamBtn.FlatAppearance.BorderSize = 0;
        closeSteamBtn.Click += (s, e) => ShutdownSteam();
        Controls.Add(closeSteamBtn);

        var card = new ModernCard
        {
            Bounds = new Rectangle(S(24), S(88), S(492), S(214)),
            FillColor = cardBg, BorderColor = borderCol, Radius = S(10), BackColor = bg
        };
        Controls.Add(card);

        var info = new Label
        {
            Text = "Если включена система ввода Steam, она перехватывает виртуальный DualSense, сбрасывает динамик и отключает родную гаптику и курки.\n\n" +
                   "Как отключить в Steam (Настройки → Контроллер):\n" +
                   "  1. Поддержка контроллеров PlayStation — Отключено\n" +
                   "  2. Поддержка контроллеров Xbox — Выкл\n" +
                   "  3. Раскладка для рабочего стола — Отключить Steam Input\n\n" +
                   "Для игр с нативным DualSense (например, Helldivers 2) это также рекомендуется разработчиками.",
            Bounds = new Rectangle(S(16), S(14), S(460), S(190)),
            ForeColor = Color.FromArgb(215, 224, 238),
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.2f)
        };
        card.Controls.Add(info);

        dontShowAgain = new ToggleSwitch { Bounds = new Rectangle(S(24), S(316), S(48), S(28)) };
        Controls.Add(dontShowAgain);
        var dontLbl = new Label
        {
            Text = "Больше не показывать это окно при запуске",
            Bounds = new Rectangle(S(80), S(320), S(320), S(22)),
            ForeColor = muted, Font = new Font("Segoe UI", 9.2f), Cursor = Cursors.Hand
        };
        dontLbl.Click += (s, e) => dontShowAgain.Checked = !dontShowAgain.Checked;
        Controls.Add(dontLbl);

        var closeBtn = new Button
        {
            Text = "Понятно, закрыть",
            Bounds = new Rectangle(S(360), S(356), S(156), S(36)),
            FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Cursor = Cursors.Hand
        };
        closeBtn.FlatAppearance.BorderSize = 0;
        closeBtn.Click += (s, e) => Close();
        Controls.Add(closeBtn);
        AcceptButton = closeBtn;
        CancelButton = closeBtn;

        if (!string.IsNullOrEmpty(capturePath))
        {
            var t = new System.Windows.Forms.Timer { Interval = 250 };
            Shown += (s, e) => t.Start();
            t.Tick += (s, e) =>
            {
                t.Stop();
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(capturePath, ImageFormat.Png);
                }
                Close();
            };
        }
    }

    static bool IsSteamRunning()
    {
        try { return Process.GetProcessesByName("steam").Length > 0; }
        catch { return false; }
    }

    void ShutdownSteam()
    {
        try
        {
            var procs = Process.GetProcessesByName("steam");
            if (procs.Length > 0)
            {
                string exe = null;
                try { exe = procs[0].MainModule.FileName; } catch { }
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                    Process.Start(new ProcessStartInfo(exe, "-shutdown") { UseShellExecute = false, CreateNoWindow = true });
                else
                    foreach (var p in procs) try { p.CloseMainWindow(); } catch { }
            }
            steamStateLbl.Text = "●  Команда закрытия Steam отправлена";
            steamStateLbl.ForeColor = Color.FromArgb(52, 211, 153);
            closeSteamBtn.Enabled = false;
        }
        catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (dontShowAgain.Checked && File.Exists(ini))
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(ini);
                bool bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
                string text = File.ReadAllText(ini, Encoding.UTF8);
                string updated = IniHelper.SetGeneralValues(text, new Dictionary<string, string> { { "steam_notice", "no" } });
                IniHelper.WriteAtomic(ini, updated, bom);
            }
            catch { }
        }
        base.OnFormClosing(e);
    }
}
