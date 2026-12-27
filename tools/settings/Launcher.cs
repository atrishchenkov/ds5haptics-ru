using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

internal static class Launcher
{
    [STAThread]
    private static void Main()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string script = Path.Combine(root, "tools", "settings", "Settings.ps1");
        if (!File.Exists(script))
            script = Path.Combine(root, "ds5haptics-ru", "tools", "settings", "Settings.ps1");
        string ini = Path.Combine(root, "ds5haptics.ini");
        if (!File.Exists(script) || !File.Exists(ini))
        {
            MessageBox.Show("Не найдено окно настроек или файл ds5haptics.ini.", "Настройки DualSense", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        try
        {
            var start = new ProcessStartInfo("powershell.exe");
            start.Arguments = "-NoProfile -ExecutionPolicy Bypass -STA -File \"" + script + "\" -IniPath \"" + ini + "\"";
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            Process.Start(start);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Не удалось открыть настройки", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
