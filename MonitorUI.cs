using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using LibreHardwareMonitor.Hardware;

static class Preferences
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarMonitor");
    public static readonly string FilePath = Path.Combine(Folder, "settings.json");
    public static readonly string[] Keys = { "cpu", "ram", "gpu", "vram", "session", "weekly", "cpuTemp", "gpuTemp", "boardTemp", "diskTemp" };
    public static readonly string[] Names = { "Uso da CPU", "Memória RAM", "Uso da GPU", "Memória da GPU (VRAM)", "Claude · sessão de 5 horas", "Claude · semana", "Temperatura da CPU", "Temperatura da GPU", "Temperatura da placa-mãe", "Temperatura dos discos" };
    public static HashSet<string> Selected = new HashSet<string>(new[] { "cpu", "ram", "gpu", "vram", "session", "weekly" });
    public static bool AutoRenew = true;
    public static int Offset = 8;
    public static bool FirstRun = !File.Exists(FilePath);
    public static void Load(string filePath = null)
    {
        try
        {
            var j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(filePath ?? FilePath));
            var selected = new HashSet<string>();
            foreach (object v in (System.Collections.IEnumerable)j["indicators"]) if (Array.IndexOf(Keys, Convert.ToString(v)) >= 0) selected.Add(Convert.ToString(v));
            if (selected.Count > 0) Selected = selected;
            if (j.ContainsKey("autoRenew")) AutoRenew = Convert.ToBoolean(j["autoRenew"]);
            if (j.ContainsKey("offset")) Offset = Math.Max(0, Math.Min(1600, Convert.ToInt32(j["offset"])));
        }
        catch { }
    }
    public static void Save(string filePath = null)
    {
        string output = filePath ?? FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        var j = new Dictionary<string, object> { { "indicators", new List<string>(Selected) }, { "autoRenew", AutoRenew }, { "offset", Offset } };
        string tmp = output + ".tmp";
        File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(j));
        if (File.Exists(output)) File.Replace(tmp, output, null); else File.Move(tmp, output);
    }
}

static class HardwareSensors
{
    static Computer computer;
    static int busy;
    static DateTime retry = DateTime.MinValue;
    public static volatile List<KeyValuePair<string, int>> Values = new List<KeyValuePair<string, int>>();
    public static volatile string Status = "Inicializando sensores integrados...";
    public static bool IsAdmin { get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } }
    public static void Sample()
    {
        if (Interlocked.Exchange(ref busy, 1) != 0) return;
        try
        {
            if (DateTime.Now < retry) return;
            if (computer == null)
            {
                computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true, IsStorageEnabled = true };
                computer.Open();
            }
            var list = new List<KeyValuePair<string, int>>();
            foreach (var hardware in computer.Hardware) Read(hardware, list, "");
            Values = list;
            bool cpu = list.Exists(v => v.Key.StartsWith("CPU "));
            Status = cpu ? "Sensores integrados ativos · LibreHardwareMonitorLib / PawnIO"
                : IsAdmin ? "Leitura ativa; CPU sem leitura disponível neste hardware/driver."
                : "GPU/discos disponíveis. Habilite acesso administrativo para CPU e placa-mãe.";
        }
        catch (Exception ex)
        {
            Status = "Sensores: " + ex.Message;
            try { if (computer != null) computer.Close(); } catch { }
            computer = null; retry = DateTime.Now.AddMinutes(1);
        }
        finally { Interlocked.Exchange(ref busy, 0); }
    }
    static void Read(IHardware h, List<KeyValuePair<string, int>> list, string inherited)
    {
        h.Update();
        string type = h.HardwareType.ToString();
        string prefix = type == "Cpu" ? "CPU" : type.StartsWith("Gpu") ? "GPU" : type == "Storage" ? "Disco" : type == "Motherboard" || type == "SuperIO" ? "Placa-mãe" : inherited;
        foreach (var s in h.Sensors)
            if (s.SensorType == SensorType.Temperature && s.Value.HasValue && s.Value.Value > 0 && s.Value.Value < 150)
                list.Add(new KeyValuePair<string, int>(prefix + " " + h.Name + " · " + s.Name, (int)Math.Round(s.Value.Value)));
        foreach (var sub in h.SubHardware) Read(sub, list, prefix);
    }
    public static int Temperature(string prefix)
    {
        int value = -1;
        foreach (var item in Values) if (item.Key.StartsWith(prefix + " ")) value = Math.Max(value, item.Value);
        if (prefix == "GPU") value = Math.Max(value, Gpu.Temp);
        if (prefix == "Disco") foreach (var item in Temps.Disks) value = Math.Max(value, item.Value);
        return value;
    }
    public static void Close() { if (Interlocked.CompareExchange(ref busy, 1, 0) == 0) { try { if (computer != null) computer.Close(); } catch { } } }
}

class Indicator
{
    public string Label; public int Value; public bool Temperature; public bool Claude;
    public Indicator(string label, int value, bool temp, bool claude) { Label = label; Value = value; Temperature = temp; Claude = claude; }
    public static List<Indicator> Get(TaskbarMeter app)
    {
        var list = new List<Indicator>();
        foreach (string k in Preferences.Keys)
        {
            if (!Preferences.Selected.Contains(k)) continue;
            switch (k)
            {
                case "cpu": list.Add(new Indicator("CPU", app.Cpu, false, false)); break;
                case "ram": list.Add(new Indicator("RAM", app.Mem, false, false)); break;
                case "gpu": list.Add(new Indicator("GPU", Gpu.Util, false, false)); break;
                case "vram": list.Add(new Indicator("VRAM", Gpu.VramPct, false, false)); break;
                case "session": list.Add(new Indicator("5h", ClaudeUsage.Session, false, true)); break;
                case "weekly": list.Add(new Indicator("Sem", ClaudeUsage.Weekly, false, true)); break;
                case "cpuTemp": list.Add(new Indicator("CPU°", HardwareSensors.Temperature("CPU"), true, false)); break;
                case "gpuTemp": list.Add(new Indicator("GPU°", HardwareSensors.Temperature("GPU"), true, false)); break;
                case "boardTemp": list.Add(new Indicator("MB°", HardwareSensors.Temperature("Placa-mãe"), true, false)); break;
                case "diskTemp": list.Add(new Indicator("SSD°", HardwareSensors.Temperature("Disco"), true, false)); break;
            }
        }
        return list;
    }
}

sealed class SettingsWindow : Form
{
    readonly TaskbarMeter app;
    readonly CheckedListBox choices;
    readonly CheckBox renew;
    readonly NumericUpDown offset;
    readonly Label account;
    readonly Label usage;
    readonly Label sensorStatus;
    readonly TextBox sensorValues;
    readonly Label feedback;
    readonly System.Windows.Forms.Timer clock;
    Process login;
    readonly Color bg = Color.FromArgb(17, 24, 39);
    readonly Color card = Color.FromArgb(27, 38, 55);
    readonly Color ink = Color.FromArgb(231, 238, 247);
    public SettingsWindow(TaskbarMeter owner)
    {
        app = owner;
        Text = "Monitor da Barra de Tarefas · Configurações";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = bg; ForeColor = ink; Font = new Font("Segoe UI", 10);
        ClientSize = new Size(880, 650); MinimumSize = new Size(810, 640);
        AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterScreen;
        Label title = L("Seu computador. Num olhar.", 26, 20, 800, 40); title.Font = new Font("Segoe UI Semibold", 23);
        L("MONITOR DA BARRA DE TAREFAS", 29, 67, 750, 24).ForeColor = Color.FromArgb(90, 211, 200);
        var tabs = new TabControl { Location = new Point(28, 110), Size = new Size(824, 460), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        Controls.Add(tabs);
        TabPage display = Page(tabs, "  Exibição  ");
        TabPage claude = Page(tabs, "  Conta Claude  ");
        TabPage sensors = Page(tabs, "  Temperaturas  ");
        TabPage updates = Page(tabs, "  Atualizações  ");
        AddLabel(updates, "Atualizações pelo GitHub", 20, 20, 730, 35, 17);
        AddLabel(updates, "Versão instalada: v" + GitHubUpdates.CurrentVersion.ToString(3), 20, 72, 730, 30, 11);
        AddLabel(updates, "Verifique novas versões, consulte as mudanças e instale sem baixar ZIP manualmente.\nSeu login do Claude, suas preferências e a inicialização com temperaturas são preservados.", 20, 118, 740, 70, 11);
        B(updates, "Verificar e instalar atualizações", 22, 212, 350, delegate { app.ShowUpdates(); });
        AddLabel(updates, "As atualizações vêm do repositório público no GitHub. Não é necessário instalar o Git, entrar em uma conta nem informar um token.", 20, 277, 740, 75, 10);
        AddLabel(display, "Escolha os indicadores da barra", 20, 16, 720, 28, 14);
        AddLabel(display, "As alterações entram em vigor ao salvar. Pelo menos um indicador deve ficar ativo.", 20, 49, 750, 32, 10);
        choices = new CheckedListBox { Location = new Point(22, 90), Size = new Size(440, 285), CheckOnClick = true, BorderStyle = BorderStyle.None, BackColor = card, ForeColor = ink, Font = new Font("Segoe UI", 11) };
        for (int i = 0; i < Preferences.Keys.Length; i++) choices.Items.Add(Preferences.Names[i], Preferences.Selected.Contains(Preferences.Keys[i]));
        display.Controls.Add(choices);
        AddLabel(display, "POSIÇÃO NA BARRA", 490, 95, 280, 25, 10);
        AddLabel(display, "Distância da borda esquerda (px)", 490, 131, 280, 45, 10);
        offset = new NumericUpDown { Location = new Point(492, 185), Width = 180, Minimum = 0, Maximum = 1600, Value = Preferences.Offset, BackColor = bg, ForeColor = ink };
        display.Controls.Add(offset);
        AddLabel(display, "Dica: aumente a distância para não cobrir o menu Iniciar ou os aplicativos fixados.", 490, 235, 280, 85, 10);
        AddLabel(claude, "Conecte sua conta Claude", 20, 16, 730, 32, 16);
        AddLabel(claude, "O login usa o fluxo oficial do Claude Code, no navegador. Nenhuma senha é solicitada aqui.", 20, 58, 755, 44, 10);
        account = AddLabel(claude, "Verificando conta...", 20, 112, 750, 50, 11);
        B(claude, "Entrar / trocar conta", 22, 177, 215, delegate { Login(); });
        B(claude, "Atualizar uso", 250, 177, 175, delegate { ClaudeUsage.Refresh(); });
        B(claude, "Abrir uso no navegador", 438, 177, 245, delegate { OpenUrl("https://claude.ai/settings/usage"); });
        usage = AddLabel(claude, "", 20, 235, 755, 65, 11);
        renew = new CheckBox { Text = "Renovar acesso automaticamente pelo Claude Code", Location = new Point(22, 312), Size = new Size(750, 30), Checked = Preferences.AutoRenew, ForeColor = ink };
        claude.Controls.Add(renew);
        AddLabel(claude, "A renovação faz uma solicitação mínima ao Claude e pode consumir uso.\nOs limites exibidos são de 5 horas e da semana; não há indicador diário nesta integração.", 22, 349, 750, 55, 10);
        AddLabel(sensors, "Sensores integrados", 20, 16, 730, 32, 16);
        AddLabel(sensors, "LibreHardwareMonitorLib lê os sensores diretamente. Você não precisa abrir outro monitor.", 20, 58, 760, 38, 10);
        sensorStatus = AddLabel(sensors, "", 20, 102, 755, 48, 10);
        B(sensors, "Ativar temperaturas ao iniciar o Windows", 22, 160, 420, delegate { Elevate(); });
        sensorValues = new TextBox { Location = new Point(22, 217), Size = new Size(750, 170), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = bg, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        sensors.Controls.Add(sensorValues);
        AddLabel(sensors, "Quando houver vários sensores, a barra mostra a maior temperatura do grupo.", 22, 390, 750, 28, 9);
        feedback = L("As preferências ficam salvas neste computador.", 29, 596, 560, 32); feedback.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        try
        {
            string resultPath = Path.Combine(Preferences.Folder, "update-result.json");
            if (File.Exists(resultPath) && (DateTime.Now - File.GetLastWriteTime(resultPath)).TotalMinutes < 5)
            {
                var result = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(resultPath));
                feedback.Text = Convert.ToBoolean(result["Success"]) ? "Atualizado para v" + Convert.ToString(result["Version"]) + ". Suas preferências foram mantidas." : "A atualização falhou. Consulte a versão anterior e o resultado em Atualizações.";
            }
        }
        catch { }
        var save = B(this, "Salvar alterações", 664, 588, 188, delegate { Save(); }); save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        clock = new System.Windows.Forms.Timer { Interval = 1500 }; clock.Tick += delegate { UpdateStatus(); }; clock.Start();
        FormClosed += delegate { clock.Dispose(); if (login != null) login.Dispose(); };
        UpdateStatus();
    }
    TabPage Page(TabControl tabs, string title) { var p = new TabPage(title) { BackColor = card, ForeColor = ink }; tabs.TabPages.Add(p); return p; }
    Label L(string text, int x, int y, int w, int h) { return AddLabel(this, text, x, y, w, h, 10); }
    Label AddLabel(Control parent, string text, int x, int y, int w, int h, float size)
    {
        var label = new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h), ForeColor = ink, Font = new Font("Segoe UI", size) }; parent.Controls.Add(label); return label;
    }
    Button B(Control parent, string text, int x, int y, int w, EventHandler click)
    {
        var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 39), BackColor = Color.FromArgb(36, 111, 121), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        b.FlatAppearance.BorderSize = 0; b.Click += click; parent.Controls.Add(b); return b;
    }
    void Save()
    {
        if (choices.CheckedItems.Count == 0) { feedback.Text = "Selecione pelo menos um indicador."; return; }
        var old = Preferences.Selected; bool oldRenew = Preferences.AutoRenew; int oldOffset = Preferences.Offset;
        try
        {
            var selected = new HashSet<string>(); foreach (int i in choices.CheckedIndices) selected.Add(Preferences.Keys[i]);
            Preferences.Selected = selected; Preferences.AutoRenew = renew.Checked; Preferences.Offset = (int)offset.Value;
            Preferences.Save(); app.Repaint(); feedback.Text = "Salvo. A barra já está atualizada.";
        }
        catch (Exception ex) { Preferences.Selected = old; Preferences.AutoRenew = oldRenew; Preferences.Offset = oldOffset; feedback.Text = "Não foi possível salvar: " + ex.Message; }
    }
    void Login()
    {
        try
        {
            if (login != null && !login.HasExited) { feedback.Text = "Conclua o login na janela do Claude Code."; return; }
            string cli = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
            if (!File.Exists(cli)) { feedback.Text = "Claude Code não encontrado. Instale a CLI para conectar sua conta."; return; }
            var psi = new ProcessStartInfo("cmd.exe", "/d /c \"\"" + cli + "\" auth login & pause\"") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Normal, WorkingDirectory = Path.GetTempPath() };
            login = Process.Start(psi); feedback.Text = "Autorize no navegador e conclua o login no terminal aberto.";
        }
        catch (Exception ex) { feedback.Text = "Não foi possível abrir o login: " + ex.Message; }
    }
    DateTime credentialWrite = DateTime.MinValue;
    void UpdateStatus()
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json");
            var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
            object o; var auth = root.TryGetValue("claudeAiOauth", out o) ? o as Dictionary<string, object> : null;
            object token; bool connected = auth != null && auth.TryGetValue("accessToken", out token) && !string.IsNullOrEmpty(Convert.ToString(token));
            bool expired = connected && auth.ContainsKey("expiresAt") && DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(auth["expiresAt"])).UtcDateTime <= DateTime.UtcNow;
            account.Text = connected ? (expired ? "Acesso expirado · " + (Preferences.AutoRenew ? "tentando renovação automática." : "entre novamente ou ative a renovação.") : "Conta conectada pelo Claude Code.") + "\nPlano: " + (auth.ContainsKey("subscriptionType") ? Convert.ToString(auth["subscriptionType"]) : "Claude") : "Conta desconectada. Clique em Entrar para autorizar.";
            DateTime changed = File.GetLastWriteTimeUtc(path);
            credentialWrite = changed;
        }
        catch { account.Text = "Conta desconectada. Clique em Entrar para autorizar."; }
        usage.Text = "Sessão (5 h): " + Pct(ClaudeUsage.Session) + "     Semana: " + Pct(ClaudeUsage.Weekly) + "\n" + ClaudeUsage.Status + (ClaudeUsage.Updated == DateTime.MinValue ? "" : " · atualizado " + ClaudeUsage.Updated.ToString("dd/MM HH:mm"));
        sensorStatus.Text = HardwareSensors.Status + (InicializacaoAutomatica.Enabled ? "\nInicialização com temperaturas: ATIVA para esta conta." : "\nAtive abaixo para autorizar uma vez e iniciar automaticamente.");
        var lines = new List<string>(); foreach (var sensor in HardwareSensors.Values) lines.Add(sensor.Key + ": " + sensor.Value + " °C");
        if (lines.Count == 0) lines.Add("Aguardando sensores. Para CPU e placa-mãe, habilite o acesso administrativo acima.");
        string text = string.Join(Environment.NewLine, lines.ToArray()); if (sensorValues.Text != text) sensorValues.Text = text;
    }
    static string Pct(int v) { return v < 0 ? "aguardando" : v + "%"; }
    static void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
    void Elevate()
    {
        try
        {
            Save();
            InicializacaoAutomatica.Configure(true, true);
            feedback.Text = "Autorize o Windows uma vez. O monitor será reiniciado com temperaturas.";
        }
        catch (System.ComponentModel.Win32Exception) { feedback.Text = "Acesso administrativo não autorizado. O monitor continua funcionando."; }
        catch (Exception ex) { feedback.Text = ex.Message; }
    }
}
