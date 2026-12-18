using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Um resumo desenhado em vez do tooltip de texto padrão do Windows.
sealed class MonitorDetails
{
    public const int Width = 420;
    readonly List<KeyValuePair<string, int>> temperatures = new List<KeyValuePair<string, int>>();
    readonly int cpu, ram, gpu, vram, session, weekly;
    readonly string memory, videoMemory, gpuName, status, updated, sessionReset, weeklyReset;
    readonly Color background = Color.FromArgb(16, 23, 35);
    readonly Color panel = Color.FromArgb(26, 36, 52);
    readonly Color ink = Color.FromArgb(237, 243, 251);
    readonly Color muted = Color.FromArgb(153, 171, 193);
    readonly Color teal = Color.FromArgb(68, 211, 197);
    readonly Color purple = Color.FromArgb(182, 156, 255);
    public int Height { get { return 374 + Math.Max(1, temperatures.Count) * 25; } }

    public MonitorDetails(TaskbarMeter app)
    {
        cpu = app.Cpu; ram = app.Mem; gpu = Gpu.Util; vram = Gpu.VramPct;
        session = ClaudeUsage.Session; weekly = ClaudeUsage.Weekly;
        memory = string.Format("{0:0.0} / {1:0.0} GB", app.UsedGB, app.TotGB);
        videoMemory = string.Format("{0:0.0} / {1:0.0} GB", Gpu.VramUsedGB, Gpu.VramTotGB);
        gpuName = Gpu.Name.Replace("NVIDIA GeForce ", "").Replace("AMD Radeon(TM) ", "");
        status = ClaudeUsage.Status;
        updated = ClaudeUsage.Updated == DateTime.MinValue ? "Uso do Claude aguardando atualização" : "Claude atualizado às " + ClaudeUsage.Updated.ToString("HH:mm");
        sessionReset = Reset(ClaudeUsage.SessionReset); weeklyReset = Reset(ClaudeUsage.WeeklyReset);
        foreach (var sensor in Temps.Board) temperatures.Add(new KeyValuePair<string, int>(SensorName(sensor.Key), sensor.Value));
        if (!Temps.Board.Exists(s => s.Key.StartsWith("CPU ")))
            temperatures.Add(new KeyValuePair<string, int>(HardwareSensors.IsAdmin ? "CPU · sensor indisponível" : "CPU · habilite o acesso administrativo", -1));
        if (Gpu.Temp >= 0) temperatures.Add(new KeyValuePair<string, int>("GPU · núcleo", Gpu.Temp));
        foreach (var disk in Temps.Disks) temperatures.Add(new KeyValuePair<string, int>(disk.Key.Replace("SSD ", "SSD · "), disk.Value));
    }

    static string SensorName(string raw)
    {
        int split = raw.LastIndexOf('·');
        string name = split < 0 ? raw : raw.Substring(split + 1).Trim();
        if (raw.StartsWith("Placa-mãe")) return "Placa-mãe · " + Regex.Replace(name, @"Temperature\s*#(\d+)", "sensor $1");
        if (raw.StartsWith("CPU"))
        {
            if (name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0) return "CPU · pacote (Tctl/Tdie)";
            return "CPU · " + name.Replace("Core ", "");
        }
        return name;
    }

    static string Reset(DateTime date)
    {
        if (date == DateTime.MinValue) return "Sem janela ativa";
        var left = date - DateTime.Now;
        string time = left.TotalMinutes < 1 ? "Renova agora" : left.TotalHours < 1 ? "Renova em " + (int)left.TotalMinutes + " min" : left.TotalDays < 1 ? "Renova em " + (int)left.TotalHours + "h " + left.Minutes.ToString("00") + "min" : "Renova em " + (int)left.TotalDays + "d " + left.Hours + "h";
        return time;
    }

    public void Paint(Graphics g)
    {
        g.Clear(background); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using (var title = new Font("Segoe UI Semibold", 15, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var value = new Font("Segoe UI Semibold", 24, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var text = new Font("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            using (var border = new Pen(Color.FromArgb(57, 76, 99))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            Text(g, "Visão geral", title, ink, new RectangleF(20, 16, 280, 23));
            using (var dot = new SolidBrush(teal)) g.FillEllipse(dot, 332, 24, 6, 6);
            Text(g, "SISTEMA", small, muted, new RectangleF(345, 19, 65, 18));
            Tile(g, 20, 54, "PROCESSADOR", cpu, "Uso da CPU", teal, value, small);
            Tile(g, 216, 54, "MEMÓRIA RAM", ram, memory, teal, value, small);
            Tile(g, 20, 136, "PLACA DE VÍDEO", gpu, gpuName, teal, value, small);
            Tile(g, 216, 136, "MEMÓRIA DE VÍDEO", vram, videoMemory, teal, value, small);
            Text(g, "TEMPERATURAS", small, muted, new RectangleF(20, 228, 360, 20));
            int y = 253;
            if (temperatures.Count == 0)
            {
                Text(g, "Sensores indisponíveis · confira as configurações", small, muted, new RectangleF(20, y, 380, 23));
                y += 25;
            }
            else foreach (var sensor in temperatures)
            {
                Text(g, sensor.Key, text, ink, new RectangleF(21, y, 312, 22));
                Color c = sensor.Value >= 85 ? Color.FromArgb(255, 125, 125) : sensor.Value >= 70 ? Color.FromArgb(255, 197, 108) : teal;
                Text(g, sensor.Value < 0 ? "--" : sensor.Value + " °C", text, c, new RectangleF(337, y, 61, 22), true);
                y += 25;
            }
            using (var line = new Pen(Color.FromArgb(43, 58, 79))) g.DrawLine(line, 20, y + 5, 400, y + 5);
            Text(g, "CLAUDE", small, purple, new RectangleF(20, y + 15, 150, 20));
            // O valor é a porcentagem do limite consumida, não a porcentagem restante.
            Mini(g, 20, y + 41, "Sessão · 5 horas", session, sessionReset, purple, title, small);
            Mini(g, 216, y + 41, "Semana", weekly, weeklyReset, purple, title, small);
            string foot = status == "OK" ? updated : updated + " · " + (status.StartsWith("Valores salvos") ? "valores salvos" : status);
            Text(g, foot, small, muted, new RectangleF(20, y + 88, 380, 20));
        }
    }
    void Tile(Graphics g, int x, int y, string label, int number, string subtitle, Color accent, Font value, Font small)
    {
        using (var path = Rounded(x, y, 184, 74, 9)) using (var brush = new SolidBrush(panel)) g.FillPath(brush, path);
        Text(g, label, small, muted, new RectangleF(x + 12, y + 7, 160, 16));
        Color color = number >= 90 ? Color.FromArgb(255, 143, 128) : accent;
        Text(g, number < 0 ? "--" : number + "%", value, color, new RectangleF(x + 10, y + 24, 90, 30));
        Text(g, subtitle, small, muted, new RectangleF(x + 12, y + 54, 160, 17));
        Bar(g, x + 107, y + 37, 63, number, color);
    }
    void Mini(Graphics g, int x, int y, string label, int number, string reset, Color accent, Font title, Font small)
    {
        Text(g, label, small, muted, new RectangleF(x, y - 3, 130, 18));
        Text(g, number < 0 ? "--" : number + "%", title, number >= 90 ? Color.FromArgb(255, 143, 128) : accent, new RectangleF(x + 131, y - 5, 53, 22), true);
        Bar(g, x, y + 20, 184, number, number >= 90 ? Color.FromArgb(255, 143, 128) : accent);
        Text(g, reset, small, muted, new RectangleF(x, y + 29, 184, 18));
    }
    static GraphicsPath Rounded(int x, int y, int w, int h, int r)
    {
        var p = new GraphicsPath(); int d = r * 2;
        p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    void Bar(Graphics g, int x, int y, int width, int number, Color color)
    {
        using (var b = new SolidBrush(Color.FromArgb(50, 65, 87))) g.FillRectangle(b, x, y, width, 3);
        if (number >= 0) using (var b = new SolidBrush(color)) g.FillRectangle(b, x, y, Math.Max(0, Math.Min(100, number)) * width / 100f, 3);
    }
    static void Text(Graphics g, string text, Font font, Color color, RectangleF bounds, bool right = false)
    {
        using (var b = new SolidBrush(color)) using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, Alignment = right ? StringAlignment.Far : StringAlignment.Near }) g.DrawString(text, font, b, bounds, f);
    }
}

static class PopupLayout
{
    public static Rectangle Fit(Rectangle work, Rectangle anchor, Size desired)
    {
        int margin = 8;
        int width = Math.Min(desired.Width, Math.Max(1, work.Width - 2 * margin));
        int height = Math.Min(desired.Height, Math.Max(1, work.Height - 2 * margin));
        int x = Math.Max(work.Left + margin, Math.Min(anchor.Left, work.Right - margin - width));
        int y = anchor.Top - height - margin;
        if (y < work.Top + margin) y = anchor.Bottom + margin;
        y = Math.Max(work.Top + margin, Math.Min(y, work.Bottom - margin - height));
        return new Rectangle(x, y, width, height);
    }
}

// Janela própria: o tooltip nativo pode posicionar painéis altos abaixo da tela.
sealed class DetailsPopup : Form
{
    readonly TaskbarMeter app;
    readonly Control anchor;
    readonly Timer clock;
    MonitorDetails details;
    DateTime showAt, lastUpdate, leaveAt = DateTime.MaxValue;
    float scale = 1;
    public DetailsPopup(TaskbarMeter app, Control anchor)
    {
        this.app = app; this.anchor = anchor;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual; TopMost = true;
        Text = "Visão geral do computador";
        BackColor = Color.FromArgb(16, 23, 35);
        DoubleBuffered = true; ResizeRedraw = true;
        clock = new Timer { Interval = 100 }; clock.Tick += Tick;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000; return cp; }
    }
    public void BeginHover()
    {
        showAt = DateTime.UtcNow.AddMilliseconds(350); leaveAt = DateTime.MaxValue; clock.Start();
    }
    public void Dismiss() { Hide(); clock.Stop(); leaveAt = DateTime.MaxValue; }
    void Tick(object sender, EventArgs e)
    {
        if (anchor.IsDisposed || !anchor.Visible) { Dismiss(); return; }
        var area = anchor.RectangleToScreen(anchor.ClientRectangle);
        bool inside = area.Contains(Cursor.Position) || (Visible && Bounds.Contains(Cursor.Position));
        if (!inside)
        {
            if (leaveAt == DateTime.MaxValue) leaveAt = DateTime.UtcNow;
            if ((DateTime.UtcNow - leaveAt).TotalMilliseconds > 240) Dismiss();
            return;
        }
        leaveAt = DateTime.MaxValue;
        if (!Visible && DateTime.UtcNow < showAt) return;
        if (!Visible || (DateTime.UtcNow - lastUpdate).TotalSeconds >= 1)
        {
            details = new MonitorDetails(app); lastUpdate = DateTime.UtcNow;
            Rectangle work = Screen.FromRectangle(area).WorkingArea;
            using (var graphics = anchor.CreateGraphics()) scale = graphics.DpiX / 96f;
            scale = Math.Min(scale, Math.Min((work.Width - 16f) / MonitorDetails.Width, (work.Height - 16f) / details.Height));
            scale = Math.Max(0.1f, scale);
            Bounds = PopupLayout.Fit(work, area, new Size((int)Math.Ceiling(MonitorDetails.Width * scale), (int)Math.Ceiling(details.Height * scale)));
            if (!Visible) Show(anchor);
            Invalidate();
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (details == null) return;
        e.Graphics.ScaleTransform(scale, scale); details.Paint(e.Graphics);
    }
    protected override void Dispose(bool disposing) { if (disposing) clock.Dispose(); base.Dispose(disposing); }
}
