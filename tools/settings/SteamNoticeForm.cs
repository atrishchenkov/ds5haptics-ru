using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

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
