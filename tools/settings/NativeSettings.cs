using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal static class NativeSettings
{
    [STAThread] static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ds5haptics.ini");
        if (args.Length == 2 && args[0] == "--selftest") { Environment.Exit(SelfTest(args[1])); return; }
        try { Application.Run(new SettingsForm(ini)); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Настройки DualSense", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    static int SelfTest(string ini)
    {
        try {
            var f = new SettingsForm(ini);
            int result = 1;
            var verify = new Timer { Interval = 1800 };
            f.Shown += (sender,e) => { f.TestChange(); verify.Start(); };
            verify.Tick += (sender,e) => {
                verify.Stop();
                try {
                    string s = File.ReadAllText(ini, Encoding.UTF8);
                    if (SettingsForm.GetValue(s, "speaker", "") == "1.2" && SettingsForm.GetValue(s, "haptics", "") == "0.85" && SettingsForm.GetValue(s, "light_brightness", "") == "16" && SettingsForm.GetValue(s, "battery_saver", "") == "no" && s.Contains("[game]\r\nhaptics = 2")) result = 0;
                } catch { result = 2; }
                f.Close();
            };
            f.ShowInTaskbar = false; f.WindowState = FormWindowState.Minimized;
            Application.Run(f); verify.Dispose(); f.Dispose(); return result;
        } catch { return 2; }
    }
}

internal sealed class SettingsForm : Form
{
    readonly string ini;
    readonly string initialText;
    readonly Dictionary<string, Control> controls = new Dictionary<string, Control>();
    readonly Dictionary<string, decimal> scales = new Dictionary<string, decimal>();
    readonly Dictionary<string, string> initial = new Dictionary<string, string>();
    readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
    readonly Dictionary<string, Button> nav = new Dictionary<string, Button>();
    readonly Dictionary<string, int> offsets = new Dictionary<string, int>();
    readonly Color ink = Color.FromArgb(28,38,57), muted = Color.FromArgb(105,118,139), bg = Color.FromArgb(245,247,251), accent = Color.FromArgb(71,100,220);
    readonly Timer autoSaveTimer = new Timer();
    bool pending;
    Label header, subtitle, status;
    readonly string[] names = { "Основное", "Игры и звук", "Дополнительно" };
    readonly string[] descriptions = { "Вибрация, подсветка и заряд", "Совместимость и звук геймпада", "Системные и экспериментальные функции" };
    internal SettingsForm(string path)
    {
        ini = path;
        if (!File.Exists(ini)) throw new FileNotFoundException("Не найден файл настроек: " + ini);
        initialText = File.ReadAllText(ini, Encoding.UTF8);
        if (!Regex.IsMatch(initialText, @"(?im)^\s*\[general\]\s*$")) throw new InvalidDataException("В файле нет раздела [general].");
        Text = "Настройки DualSense"; StartPosition = FormStartPosition.CenterScreen;
        Rectangle available = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(920, Math.Max(500, available.Width-40)), Math.Min(700, Math.Max(360, available.Height-70)));
        FormBorderStyle = FormBorderStyle.Sizable; MinimumSize = new Size(Math.Min(600, available.Width), Math.Min(450, available.Height)); MaximizeBox = true;
        Font = new Font("Segoe UI",9); BackColor = bg;
        var side = new Panel { BackColor = Color.FromArgb(27,38,66), Bounds = new Rectangle(0,0,205,ClientSize.Height), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom }; Controls.Add(side);
        AddLabel(side,"DUALSENSE",22,30,165,27,13,Color.White,true);
        AddLabel(side,"Настройки",23,62,165,26,10,Color.FromArgb(167,182,214),false);
        AddLabel(side,"ПРИЛОЖЕНИЕ",23,125,165,20,8,Color.FromArgb(138,155,190),true);
        var sideInfo = AddLabel(side,"Общие настройки\nдля всех игр",23,Math.Max(330,ClientSize.Height-88),160,55,9,Color.FromArgb(167,182,214),false);
        sideInfo.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        header=AddLabel(this,"Основное",239,27,650,38,20,ink,true);
        subtitle=AddLabel(this,descriptions[0],241,71,640,25,10,muted,false);
        for(int i=0;i<names.Length;i++) {
            string n=names[i]; int ix=i;
            var page=new Panel { Bounds=new Rectangle(228,111,Math.Max(240,ClientSize.Width-253),Math.Max(100,ClientSize.Height-200)), Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom, AutoScroll=true, BackColor=bg, Visible=false }; pages[n]=page; offsets[n]=4; Controls.Add(page);
            var b=new Button { Text="   "+n, TextAlign=ContentAlignment.MiddleLeft, FlatStyle=FlatStyle.Flat, ForeColor=Color.FromArgb(210,221,242), BackColor=side.BackColor, Font=new Font("Segoe UI",10), Bounds=new Rectangle(12,155+i*47,181,41) };
            b.FlatAppearance.BorderSize=0; b.Click+=(sender,e)=>ShowPage(ix); side.Controls.Add(b); nav[n]=b;
        }
        AddNumber("Основное","light_brightness","Яркость подсветки, %","0 — выключена; 100 — полная яркость.",0,100,1,100,1);
        AddNumber("Основное","haptics","Сила дополнительных эффектов вибрации, %","100% — обычная сила; 90% — немного слабее; 0% — без эффектов.\nОбычная вибрация в режиме Xbox или PS4 может остаться.",0,1000,1,1,100);
        AddNumber("Основное","low_battery","Предупреждать при заряде, %","Например, 15 — предупреждать при 15% и ниже. 0 — отключить.",0,95,1,15,1);
        AddCheck("Основное","battery_saver","Экономить заряд во время тишины","Не отправлять данные звука и вибрации, пока они отсутствуют.",true);
        AddCheck("Игры и звук","auto_xbox","Автоматически менять режим для игры","Если игра поддерживает геймпады, но не использует DualSense,\nвыбирается Xbox или PS4. Иногда игру нужно перезапустить.",true);
        AddNumber("Игры и звук","auto_wait","Время до автоматической смены режима, сек.","Засчитывается только время использования геймпада в игре.",5,600,5,50,1);
        AddCheck("Игры и звук","simulated_haptics","Добавлять вибрацию от звуков игры","В режимах Xbox и PS4 дополняет обычную вибрацию игры.",true);
        AddNumber("Игры и звук","sensitivity","Как часто звук вызывает сильную вибрацию","Только в режиме Xbox или PS4 при включённой вибрации от звука.\n1 — только громкие звуки; 10 — почти любые звуки.",1,10,1,5,1);
        AddNumber("Игры и звук","speaker","Громкость звука игры в динамике, %","100% — громкость игры; 200% — усиление вдвое; 0% — без звука игры.\nГолосовые подсказки настраиваются отдельно ниже.",0,1000,1,1,100);
        AddCheck("Игры и звук","max_controller_volume","Не снижать громкость по команде игры","Использовать максимальный уровень, даже если игра его уменьшает.",false);
        AddCheck("Игры и звук","shake","Менять режим, встряхнув геймпад","Переключает Xbox → PS4 → PS5 и запоминает выбор для игры.",true);
        AddCheck("Игры и звук","voice","Голосовые подсказки геймпада","Объявлять смену режима и предупреждать о низком заряде.",true);
        AddNumber("Игры и звук","voice_volume","Громкость голосовых подсказок","От 1 — обычная громкость голоса Windows до 10 — усиление в 10 раз.",1,10,1,2,1);
        AddCheck("Дополнительно","restore_audio","Сохранять выбранные колонки и микрофон","Возвращать их, если Windows переключилась на геймпад.",true);
        AddCheck("Дополнительно","mic_button_stats","Открывать статистику кнопкой микрофона","Повторное нажатие скрывает окно статистики.",true);
        AddCheck("Дополнительно","screen_light","Менять цвет подсветки по изображению","Подсветка принимает цвет, преобладающий на экране игры.",false);
        AddCheck("Дополнительно","light_rhythm","Пульсация подсветки в такт игре","Действует, только когда включён цвет подсветки по изображению.",true);
        AddCheck("Дополнительно","dsx_mods","Принимать эффекты от модов DSX · опытная функция","Позволяет совместимым модам управлять курками и подсветкой.\nНе запускайте приложение DSX одновременно.",true);
        AddCheck("Дополнительно","simulated_speaker","Звуки игры из динамика · опытная функция","В режимах Xbox и PS4 воспроизводить высокие звуки игры.",false);
        AddCheck("Дополнительно","speaker_voices","Добавить голоса и фон в динамик","Работает, только если включены звуки игры из динамика выше.",false);
        AddCheck("Дополнительно","fast_haptics","Быстрая передача вибрации · опытная функция","Только Xbox и PS4; на некоторых геймпадах вибрация пропадает.",false);
        var footer=new Panel { Bounds=new Rectangle(205,ClientSize.Height-80,ClientSize.Width-205,80), Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom, BackColor=Color.White }; Controls.Add(footer);
        status=AddLabel(footer,"Изменения сохраняются автоматически. В отдельных играх могут быть свои настройки.",31,16,Math.Max(240,footer.Width-60),48,9,muted,false);
        status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        autoSaveTimer.Interval=800; autoSaveTimer.Tick+=AutoSaveTick;
        foreach (var kv in controls) {
            initial[kv.Key]=Current(kv.Key);
            var box=kv.Value as CheckBox;
            if(box!=null) box.CheckedChanged+=(sender,e)=>Changed();
            else { var number=(NumericUpDown)kv.Value; number.ValueChanged+=(sender,e)=>Changed(); number.TextChanged+=(sender,e)=>Changed(); }
        }
        ShowPage(0);
    }
    static Label AddLabel(Control p,string text,int x,int y,int w,int h,float size,Color color,bool bold) {
        var l=new Label { Text=text, Bounds=new Rectangle(x,y,w,h), ForeColor=color, Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular) }; p.Controls.Add(l); return l;
    }
    Panel Card(string page,int height) { var p=new Panel { Bounds=new Rectangle(4,offsets[page],637,height), BackColor=Color.White }; offsets[page]+=height+10; pages[page].Controls.Add(p); return p; }
    void AddNumber(string page,string key,string title,string help,int min,int max,int step,decimal fallback,decimal scale) {
        var p=Card(page,130); AddLabel(p,title,18,13,580,25,10,ink,true); AddLabel(p,help,19,40,595,38,9,muted,false);
        decimal value; if(!decimal.TryParse(GetValue(initialText,key,fallback.ToString(CultureInfo.InvariantCulture)),NumberStyles.Float,CultureInfo.InvariantCulture,out value)) value=fallback;
        var box=new NumericUpDown { Minimum=min, Maximum=max, Increment=step, Bounds=new Rectangle(526,87,90,25), BackColor=Color.FromArgb(248,249,253) };
        box.Value=Math.Max(min,Math.Min(max,value*scale)); p.Controls.Add(box); controls[key]=box; scales[key]=scale;
        var slider=new TrackBar { Bounds=new Rectangle(15,83,495,36), Minimum=min, Maximum=max, TickStyle=TickStyle.None, SmallChange=step, LargeChange=Math.Max(1,step*10), Value=(int)box.Value, BackColor=Color.White };
        slider.ValueChanged+=(s,e)=>{ if(box.Value!=slider.Value) box.Value=slider.Value; }; box.ValueChanged+=(s,e)=>{ int v=(int)box.Value; if(slider.Value!=v) slider.Value=v; }; p.Controls.Add(slider);
    }
    void AddCheck(string page,string key,string title,string help,bool fallback) {
        var p=Card(page,91); string v=GetValue(initialText,key,fallback?"yes":"no").ToLowerInvariant();
        var box=new CheckBox { Text=title, Bounds=new Rectangle(18,12,585,25), ForeColor=ink, Font=new Font("Segoe UI",10,FontStyle.Bold), Checked=v=="yes"||v=="true"||v=="1"||v=="si"||v=="sí" };
        p.Controls.Add(box); controls[key]=box; AddLabel(p,help,38,40,570,40,9,muted,false);
    }
    void ShowPage(int index) { foreach(string n in names) { pages[n].Visible=false; nav[n].BackColor=Color.FromArgb(27,38,66); } string selected=names[index]; pages[selected].Visible=true; nav[selected].BackColor=Color.FromArgb(57,75,120); header.Text=selected; subtitle.Text=descriptions[index]; }
    void Changed() { pending=true; status.Text="Сохраняем изменения…"; status.ForeColor=muted; autoSaveTimer.Stop(); autoSaveTimer.Start(); }
    void AutoSaveTick(object sender,EventArgs e) { autoSaveTimer.Stop(); if(pending) SaveFromUi(); }
    string Current(string key) { var c=controls[key] as CheckBox; return c!=null ? (c.Checked?"yes":"no") : ((NumericUpDown)controls[key]).Value.ToString(CultureInfo.InvariantCulture); }
    void SaveFromUi() {
        try { ValidateChildren(); Save(); pending=false; }
        catch(Exception ex) { status.Text="Не удалось сохранить изменения."; MessageBox.Show(ex.Message,"Не удалось сохранить настройки",MessageBoxButtons.OK,MessageBoxIcon.Error); }
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { autoSaveTimer.Stop(); if(pending) { SaveFromUi(); if(pending) { e.Cancel=true; return; } } base.OnFormClosing(e); }
    void Save() {
        var updates=new Dictionary<string,string>();
        foreach(string key in controls.Keys) { string v=Current(key); if(v==initial[key]) continue; var num=controls[key] as NumericUpDown; updates[key]=num==null?v:(num.Value/scales[key]).ToString(CultureInfo.InvariantCulture); }
        if(updates.Count==0) { status.Text="Нет изменений для сохранения."; return; }
        byte[] bytes=File.ReadAllBytes(ini); bool bom=bytes.Length>=3 && bytes[0]==0xef && bytes[1]==0xbb && bytes[2]==0xbf;
        string text=File.ReadAllText(ini,Encoding.UTF8); string updated=SetValues(text,updates);
        File.WriteAllText(ini,updated,new UTF8Encoding(bom));
        foreach(string key in updates.Keys) initial[key]=Current(key);
        status.Text="Сохранено. Приложение перечитает настройки в течение нескольких секунд."; status.ForeColor=Color.FromArgb(31,129,94);
    }
    static Match General(string text) { var m=Regex.Match(text,@"(?ims)^[ \t]*\[general\][^\r\n]*(?:\r?\n|$)(.*?)(?=^[ \t]*\[|\z)"); if(!m.Success) throw new InvalidDataException("В файле нет раздела [general]."); return m; }
    internal static string GetValue(string text,string key,string fallback) { var m=General(text); var matches=Regex.Matches(m.Groups[1].Value,@"(?im)^[ \t]*"+Regex.Escape(key)+@"[ \t]*=[ \t]*([^\r\n#;]*)"); return matches.Count==0?fallback:matches[matches.Count-1].Groups[1].Value.Trim(); }
    static string SetValues(string text,Dictionary<string,string> updates) {
        var general=General(text); var group=general.Groups[1]; string body=group.Value; string newline=text.Contains("\r\n")?"\r\n":"\n";
        foreach(var kv in updates) { var matches=Regex.Matches(body,@"(?im)^([ \t]*"+Regex.Escape(kv.Key)+@"[ \t]*=[ \t]*)([^\r\n]*)");
            if(matches.Count>0) { Match m=matches[matches.Count-1]; var comment=Regex.Match(m.Groups[2].Value,@"(\s+[#;].*)$"); string line=m.Groups[1].Value+kv.Value+(comment.Success?comment.Value:""); body=body.Remove(m.Index,m.Length).Insert(m.Index,line); }
            else { if(body.Length>0&&!body.EndsWith("\n")) body+=newline; body+=kv.Key+" = "+kv.Value+newline; }
        } return text.Substring(0,group.Index)+body+text.Substring(group.Index+group.Length);
    }
    internal void TestChange() { ((NumericUpDown)controls["light_brightness"]).Value=16; ((NumericUpDown)controls["haptics"]).Text="85"; ((NumericUpDown)controls["speaker"]).Value=120; ((CheckBox)controls["battery_saver"]).Checked=false; }
}
