using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    public class MEMSTAT
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMSTAT));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile,
                     ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pd, ref SIZE ps, IntPtr src, ref POINT pps, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx([In, Out] MEMSTAT m);

    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
}

// ---------------------------------------------------------------- GPU
// NVIDIA via NVML (nvml.dll do driver). Sem NVIDIA: contadores "GPU Engine" do Windows (3D).
static class Gpu
{
    [StructLayout(LayoutKind.Sequential)] struct NvUtil { public uint gpu, memory; }
    [StructLayout(LayoutKind.Sequential)] struct NvMem { public ulong total, free, used; }
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr dev);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr dev, out NvUtil u);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr dev, out NvMem m);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr dev, int sensor, out uint t);
    [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlDeviceGetName(IntPtr dev, StringBuilder name, uint len);

    static bool nvOk, nvTried;
    static IntPtr dev;
    static readonly Dictionary<string, PerformanceCounter> counters = new Dictionary<string, PerformanceCounter>();
    static int counterRefresh;

    public static volatile int Util = -1, VramPct = -1, Temp = -1;
    public static double VramUsedGB, VramTotGB;
    public static string Name = "GPU";

    public static void Sample()
    {
        if (!nvTried)
        {
            nvTried = true;
            try
            {
                if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out dev) == 0)
                {
                    nvOk = true;
                    var sb = new StringBuilder(96);
                    if (nvmlDeviceGetName(dev, sb, 96) == 0) Name = sb.ToString();
                }
            }
            catch { nvOk = false; }
        }

        if (nvOk)
        {
            try
            {
                NvUtil u; NvMem m; uint t;
                if (nvmlDeviceGetUtilizationRates(dev, out u) == 0) Util = (int)u.gpu;
                if (nvmlDeviceGetMemoryInfo(dev, out m) == 0 && m.total > 0)
                {
                    VramUsedGB = m.used / 1073741824.0;
                    VramTotGB = m.total / 1073741824.0;
                    VramPct = (int)Math.Round(m.used * 100.0 / m.total);
                }
                if (nvmlDeviceGetTemperature(dev, 0, out t) == 0) Temp = (int)t;
                return;
            }
            catch { nvOk = false; }
        }
        SampleCounters();
    }

    static void SampleCounters()
    {
        try
        {
            if (counterRefresh-- <= 0)
            {
                counterRefresh = 5;
                var cat = new PerformanceCounterCategory("GPU Engine");
                var names = new HashSet<string>();
                foreach (var n in cat.GetInstanceNames()) if (n.Contains("engtype_3D")) names.Add(n);
                var gone = new List<string>();
                foreach (var k in counters.Keys) if (!names.Contains(k)) gone.Add(k);
                foreach (var k in gone) { counters[k].Dispose(); counters.Remove(k); }
                foreach (var n in names)
                    if (!counters.ContainsKey(n))
                    {
                        var pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", n, true);
                        pc.NextValue();
                        counters[n] = pc;
                    }
            }
            double sum = 0;
            foreach (var pc in counters.Values) { try { sum += pc.NextValue(); } catch { } }
            Util = (int)Math.Round(Math.Min(100, sum));
        }
        catch { Util = -1; }
    }
}

// ---------------------------------------------------------------- Temperaturas
// SSD NVMe: log de saúde do próprio SSD (não precisa de administrador).
// CPU/placa-mãe: lidas do LibreHardwareMonitor (ou OpenHardwareMonitor) quando estiver aberto,
// pois o Windows não expõe esses sensores sem um driver de hardware.
static class Temps
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sa, uint c, uint f, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, byte[] inb, int inl, byte[] outb, int outl, out int ret, IntPtr ov);
    const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x2D1400;

    public static volatile List<KeyValuePair<string, int>> Disks = new List<KeyValuePair<string, int>>();
    public static volatile List<KeyValuePair<string, int>> Board = new List<KeyValuePair<string, int>>();
    public static volatile bool MonitorFound;

    public static void Sample()
    {
        try { Disks = ReadDisks(); } catch { }
        HardwareSensors.Sample();
        var board = new List<KeyValuePair<string, int>>();
        foreach (var item in HardwareSensors.Values) if (item.Key.StartsWith("CPU ") || item.Key.StartsWith("Placa-mãe ")) board.Add(item);
        Board = board; MonitorFound = board.Count > 0;
    }

    static List<KeyValuePair<string, int>> ReadDisks()
    {
        var list = new List<KeyValuePair<string, int>>();
        for (int i = 0; i < 8; i++)
        {
            using (var h = CreateFile(@"\\.\PhysicalDrive" + i, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) continue;
                const int off = 40;
                var buf = new byte[8 + off + 512];
                BitConverter.GetBytes(50).CopyTo(buf, 0);   // StorageDeviceProtocolSpecificProperty
                BitConverter.GetBytes(3).CopyTo(buf, 8);    // ProtocolTypeNvme
                BitConverter.GetBytes(2).CopyTo(buf, 12);   // NVMeDataTypeLogPage
                BitConverter.GetBytes(2).CopyTo(buf, 16);   // log de saúde (SMART)
                BitConverter.GetBytes(off).CopyTo(buf, 24);
                BitConverter.GetBytes(512).CopyTo(buf, 28);
                int r;
                if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, buf.Length, buf, buf.Length, out r, IntPtr.Zero)) continue;
                int kelvin = BitConverter.ToUInt16(buf, 8 + off + 1);
                if (kelvin < 200) continue;
                list.Add(new KeyValuePair<string, int>("SSD " + Model(h, i), kelvin - 273));
            }
        }
        return list;
    }

    static string Model(Microsoft.Win32.SafeHandles.SafeFileHandle h, int i)
    {
        var q = new byte[12];   // StorageDeviceProperty, PropertyStandardQuery
        var o = new byte[1024];
        int r;
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, q.Length, o, o.Length, out r, IntPtr.Zero))
        {
            int p = BitConverter.ToInt32(o, 16);
            if (p > 0 && p < r)
            {
                int e = p; while (e < r && o[e] != 0) e++;
                string s = Encoding.ASCII.GetString(o, p, e - p).Trim();
                if (s.Length > 0) return s;
            }
        }
        return "disco " + i;
    }

    static string Prefix(string id)
    {
        id = id.ToLowerInvariant();
        return id.Contains("cpu") ? "CPU"
             : id.Contains("lpc") || id.Contains("mainboard") ? "Placa-mãe"
             : id.StartsWith("/hdd/") ? "HD"
             : null;   // GPU e SSD NVMe já vêm de outras fontes
    }

    // LibreHardwareMonitor 0.9+: servidor web local (Options > Remote Web Server > Run), /data.json
    static List<KeyValuePair<string, int>> ReadHwWeb()
    {
        var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:8085/data.json");
        req.Timeout = 1500;
        req.ReadWriteTimeout = 1500;
        req.Proxy = null;
        string body;
        using (var resp = req.GetResponse())
        using (var rd = new StreamReader(resp.GetResponseStream()))
            body = rd.ReadToEnd();
        var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
        ser.MaxJsonLength = int.MaxValue;
        var root = ser.DeserializeObject(body) as Dictionary<string, object>;
        var list = new List<KeyValuePair<string, int>>();
        if (root != null) Walk(root, list, 0, "");
        list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        return list;
    }

    static void Walk(Dictionary<string, object> node, List<KeyValuePair<string, int>> list, int depth, string hw)
    {
        object sid, type, val, text;
        node.TryGetValue("Text", out text);
        if (depth == 2) hw = Convert.ToString(text);   // raiz > computador > hardware
        if (node.TryGetValue("SensorId", out sid) && sid != null &&
            ((node.TryGetValue("Type", out type) && Convert.ToString(type) == "Temperature") ||
             Convert.ToString(sid).Contains("/temperature/")))
        {
            string p = Prefix(Convert.ToString(sid));
            if (p != null && node.TryGetValue("Value", out val))
            {
                var m = Regex.Match(Convert.ToString(val), @"-?\d+(?:[.,]\d+)?");
                double v;
                // abaixo de 15 °C é sensor desconectado/leitura inválida
                if (m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 15 && v < 130)
                {
                    string name = Convert.ToString(text);
                    if (p == "HD") name = hw;
                    else if (p == "Placa-mãe") name = name.Replace("Temperature #", "sensor ");
                    list.Add(new KeyValuePair<string, int>(p + " " + name, (int)Math.Round(v)));
                }
            }
        }
        object ch;
        if (node.TryGetValue("Children", out ch) && ch is object[])
            foreach (var c in (object[])ch)
            {
                var d = c as Dictionary<string, object>;
                if (d != null) Walk(d, list, depth + 1, hw);
            }
    }

    static List<KeyValuePair<string, int>> ReadHwMonitor()
    {
        try
        {
            var web = ReadHwWeb();
            MonitorFound = true;
            return web;
        }
        catch { }
        var list = new List<KeyValuePair<string, int>>();
        foreach (var ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
        {
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher(ns,
                    "SELECT Name, Identifier, Value FROM Sensor WHERE SensorType='Temperature'"))
                {
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        string name = Convert.ToString(o["Name"]);
                        float v = Convert.ToSingle(o["Value"]);
                        if (v <= 0 || v > 130) continue;
                        string prefix = Prefix(Convert.ToString(o["Identifier"]));
                        if (prefix == null) continue;
                        list.Add(new KeyValuePair<string, int>(prefix + " " + name, (int)Math.Round(v)));
                    }
                }
                MonitorFound = true;
                list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
                return list;
            }
            catch { }
        }
        MonitorFound = false;
        return list;
    }
}

// ---------------------------------------------------------------- Claude
// Usa o login do Claude Code (~/.claude/.credentials.json, autorizado pelo usuário) para
// consultar o uso do plano na API da Anthropic: sessão (janela de 5 h) e semana (7 dias).
// O token só é lido e enviado para api.anthropic.com; nunca é renovado nem gravado aqui.
static class ClaudeUsage
{
    public static volatile int Session = -1, Weekly = -1;
    public static DateTime SessionReset = DateTime.MinValue, WeeklyReset = DateTime.MinValue;
    public static DateTime Updated = DateTime.MinValue;
    public static volatile string Status = "Consultando...";
    static int busy;
    static readonly string CachePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarMonitor", "usage-cache.json");

    static ClaudeUsage()
    {
        try
        {
            var j = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(CachePath));
            Session = Convert.ToInt32(j["session"]); Weekly = Convert.ToInt32(j["weekly"]);
            SessionReset = DateTime.FromBinary(Convert.ToInt64(j["sessionReset"]));
            WeeklyReset = DateTime.FromBinary(Convert.ToInt64(j["weeklyReset"]));
            Updated = DateTime.FromBinary(Convert.ToInt64(j["updated"]));
            Status = "Valores salvos; atualizando...";
        }
        catch { }
    }

    static string CredPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json"); }
    }

    static DateTime nextAllowed = DateTime.MinValue;   // pausa após limite de requisições (429)
    static DateTime lastRenew = DateTime.MinValue;

    public static void CredentialsChanged()
    {
        nextAllowed = DateTime.MinValue;
        lastRenew = DateTime.MinValue;
        Refresh();
    }

    public static void Refresh()
    {
        if (DateTime.Now < nextAllowed) return;
        if (Interlocked.Exchange(ref busy, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { Fetch(); }
            catch (Exception ex) { Status = "Erro: " + ex.Message; }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }

    static bool ReadToken(out string token, out DateTime expires)
    {
        token = null; expires = DateTime.MaxValue;
        if (!File.Exists(CredPath)) return false;
        var root = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(CredPath));
        object value;
        if (!root.TryGetValue("claudeAiOauth", out value)) return false;
        var oauth = value as Dictionary<string, object>;
        if (oauth == null || !oauth.TryGetValue("accessToken", out value)) return false;
        token = Convert.ToString(value);
        if (oauth.TryGetValue("expiresAt", out value)) expires = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(value)).LocalDateTime;
        return !string.IsNullOrEmpty(token);
    }

    // O token de acesso vale ~8 h e só a CLI do Claude Code o renova no arquivo.
    // Uma chamada mínima da CLI renova o acesso; pode consumir uma pequena quantidade de uso.
    static bool RenewViaCli()
    {
        if (!Preferences.AutoRenew) return false;
        if ((DateTime.Now - lastRenew).TotalMinutes < 30) return false;
        lastRenew = DateTime.Now;
        try
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
            var psi = File.Exists(exe)
                ? new ProcessStartInfo(exe, "-p \"Responda apenas OK\" --max-turns 1 --tools \"\" --no-session-persistence")
                : new ProcessStartInfo("cmd.exe", "/c claude -p \"Responda apenas OK\" --max-turns 1 --tools \"\" --no-session-persistence");
            psi.WorkingDirectory = Path.GetTempPath();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                p.OutputDataReceived += delegate { };
                p.ErrorDataReceived += delegate { };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(45000)) { try { p.Kill(); } catch { } }
            }
            return true;
        }
        catch { return false; }
    }

    static void Fetch()
    {
        string token; DateTime expires;
        if (!ReadToken(out token, out expires)) { Status = "Login do Claude Code não encontrado: rode claude auth login"; return; }
        if (expires < DateTime.Now.AddMinutes(10) && RenewViaCli())
            ReadToken(out token, out expires);
        if (expires < DateTime.Now) { Status = "Login expirado: rode claude auth login"; return; }

        int code;
        string body = Get(token, out code);
        if (code == 401 && RenewViaCli() && ReadToken(out token, out expires))
            body = Get(token, out code);

        if (code == 429)
        {
            nextAllowed = DateTime.Now.AddMinutes(5);
            Status = "API pediu uma pausa; mostrando os últimos valores";
            return;
        }
        if (code == 401) { Status = "Login expirado: rode claude auth login"; return; }
        if (body == null) { Status = "Sem resposta da API (" + code + "); mostrando os últimos valores"; return; }

        // Só substitui os valores quando a resposta traz números válidos
        DateTime rs, rw;
        int s = Parse(body, "five_hour", out rs), w = Parse(body, "seven_day", out rw);
        if (s >= 0) { Session = s; SessionReset = rs; }
        if (w >= 0) { Weekly = w; WeeklyReset = rw; }
        if (s < 0 && w < 0) { Status = "Resposta da API sem dados de uso"; return; }
        Updated = DateTime.Now;
        Status = "OK";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
            var cache = new Dictionary<string, object> { { "session", Session }, { "weekly", Weekly },
                { "sessionReset", SessionReset.ToBinary() }, { "weeklyReset", WeeklyReset.ToBinary() }, { "updated", Updated.ToBinary() } };
            File.WriteAllText(CachePath, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(cache));
        }
        catch { }
    }

    static string Get(string token, out int code)
    {
        code = 0;
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var req = (HttpWebRequest)WebRequest.Create("https://api.anthropic.com/api/oauth/usage");
        req.Method = "GET";
        req.Timeout = 15000;
        req.UserAgent = "TaskbarMeter/2.0";
        req.Accept = "application/json";
        req.Headers["Authorization"] = "Bearer " + token;
        req.Headers["anthropic-beta"] = "oauth-2025-04-20";
        try
        {
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var rd = new StreamReader(resp.GetResponseStream()))
            {
                code = (int)resp.StatusCode;
                return rd.ReadToEnd();
            }
        }
        catch (WebException wex)
        {
            var r = wex.Response as HttpWebResponse;
            code = r != null ? (int)r.StatusCode : -1;
            return null;
        }
    }

    static int Parse(string body, string key, out DateTime reset)
    {
        reset = DateTime.MinValue;
        var m = Regex.Match(body, "\"" + key + "\"\\s*:\\s*(\\{[^}]*\\}|null)");
        if (!m.Success) return -1;
        if (m.Groups[1].Value == "null") return 0;
        string blk = m.Groups[1].Value;
        var mu = Regex.Match(blk, "\"(?:used_percentage|utilization)\"\\s*:\\s*([0-9.]+)");
        var mrn = Regex.Match(blk, "\"resets_at\"\\s*:\\s*([0-9]+)");
        var mrs = Regex.Match(blk, "\"resets_at\"\\s*:\\s*\"([^\"]+)\"");
        DateTime d;
        if (mrn.Success)
            reset = DateTimeOffset.FromUnixTimeSeconds(long.Parse(mrn.Groups[1].Value)).LocalDateTime;
        else if (mrs.Success && DateTime.TryParse(mrs.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d))
            reset = d.ToLocalTime();
        if (!mu.Success) return -1;
        return (int)Math.Round(double.Parse(mu.Groups[1].Value, CultureInfo.InvariantCulture));
    }
}

// ---------------------------------------------------------------- App
public class TaskbarMeter : ApplicationContext
{
    public int Cpu, Mem;
    public double UsedGB, TotGB;
    public bool Light;
    public readonly ContextMenuStrip Menu;

    readonly System.Windows.Forms.Timer timer;
    readonly System.Threading.Timer gpuTimer;
    readonly Dictionary<IntPtr, MeterWindow> windows = new Dictionary<IntPtr, MeterWindow>();
    readonly ToolStripMenuItem startupItem;
    readonly NotifyIcon tray;
    SettingsWindow settings;
    static EventWaitHandle settingsRequest;
    static bool openSettingsOnStart;
    int sampleBusy;
    DateTime lastCredentialWrite = DateTime.MinValue;
    long pIdle, pTotal;
    int ticks;

    const string StartupName = "Monitor CPU-Memoria.lnk";

    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string name = new System.Reflection.AssemblyName(e.Name).Name + ".dll";
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LibreHardwareMonitor", name);
            return File.Exists(path) ? System.Reflection.Assembly.LoadFrom(path) : null;
        };
        Preferences.Load();
        if (args.Length == 2 && args[0] == "--details-preview")
        {
            var sample = new TaskbarMeter(false);
            var details = new MonitorDetails(sample);
            using (var bitmap = new Bitmap(MonitorDetails.Width, details.Height))
            {
                using (var graphics = Graphics.FromImage(bitmap)) details.Paint(graphics);
                bitmap.Save(args[1], ImageFormat.Png);
            }
            HardwareSensors.Close();
            return;
        }
        if (args.Length > 0 && args[0] == "--elevated-settings") Thread.Sleep(1500);
        var eventSecurity = new System.Security.AccessControl.EventWaitHandleSecurity();
        string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        eventSecurity.SetSecurityDescriptorSddlForm("D:(A;;GA;;;" + sid + ")");
        bool eventCreated;
        settingsRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\TaskbarMonitorOpenSettings", out eventCreated, eventSecurity);
        openSettingsOnStart = Preferences.FirstRun || (args.Length > 0 && (args[0] == "--settings" || args[0] == "--elevated-settings"));
        if (args.Length == 2 && args[0] == "--usage-check")
        {
            ClaudeUsage.Refresh();
            for (int i = 0; i < 70 && ClaudeUsage.Status == "Consultando..."; i++) Thread.Sleep(1000);
            Thread.Sleep(2000);
            File.WriteAllText(args[1], ClaudeUsage.Status + "\n5h: " + ClaudeUsage.Session + "\nSemana: " + ClaudeUsage.Weekly);
            return;
        }
        // --dump <arquivo>: grava o texto do tooltip após alguns segundos e sai (diagnóstico)
        if (args.Length == 2 && args[0] == "--dump")
        {
            var t = new TaskbarMeter(false);   // não consulta a API do Claude (evita limite de requisições)
            Thread.Sleep(2000);
            t.Sample();
            File.WriteAllText(args[1], t.Tooltip, Encoding.UTF8);
            return;
        }
        bool created;
        using (var mutex = new Mutex(true, "Global\\TaskbarMonitorCpuMem", out created))
        {
            if (!created) { settingsRequest.Set(); return; }
            Run();
        }
    }

    public static void Run()
    {
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new TaskbarMeter());
    }

    TaskbarMeter(bool ui)
    {
        Sample();
        Gpu.Sample(); Temps.Sample();
    }

    public TaskbarMeter()
    {
        Menu = new ContextMenuStrip();
        Menu.Items.Add("Configurações...", null, delegate { ShowSettings(); });
        Menu.Items.Add(new ToolStripSeparator());
        Menu.Items.Add("Gerenciador de Tarefas", null, delegate { OpenTaskMgr(); });
        Menu.Items.Add("Atualizar uso do Claude agora", null, delegate { ClaudeUsage.Refresh(); });
        Menu.Items.Add("Abrir página de uso do Claude", null, delegate { try { Process.Start("https://claude.ai/settings/usage"); } catch { } });
        Menu.Items.Add(new ToolStripSeparator());
        startupItem = new ToolStripMenuItem("Iniciar com o Windows");
        startupItem.Click += delegate { ToggleStartup(); };
        Menu.Items.Add(startupItem);
        Menu.Opening += delegate { startupItem.Checked = File.Exists(StartupLink); };
        Menu.Items.Add(new ToolStripSeparator());
        Menu.Items.Add("Sair", null, delegate { Quit(); });
        tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "Monitor da Barra de Tarefas", ContextMenuStrip = Menu, Visible = true };
        tray.DoubleClick += delegate { ShowSettings(); };

        Sample();
        ClaudeUsage.Refresh();
        int gpuTicks = 0;
        gpuTimer = new System.Threading.Timer(delegate
        {
            if (Interlocked.Exchange(ref sampleBusy, 1) != 0) return;
            try
            {
                try { Gpu.Sample(); } catch { }
                if (gpuTicks++ % 5 == 0) { try { Temps.Sample(); } catch { } }
            }
            finally { Interlocked.Exchange(ref sampleBusy, 0); }
        }, null, 0, 1000);

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 250;
        timer.Tick += OnTick;
        timer.Start();
        OnTick(null, EventArgs.Empty);
        if (openSettingsOnStart) settingsRequest.Set();
    }

    public void ShowSettings()
    {
        if (settings == null || settings.IsDisposed) settings = new SettingsWindow(this);
        settings.Show(); if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
        Native.ShowWindow(settings.Handle, 5);
        settings.Activate();
    }
    public void Repaint() { foreach (var w in windows.Values) w.Place(true); }
    public void Shutdown() { Quit(); }

    static string StartupLink
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupName); }
    }

    void ToggleStartup()
    {
        try
        {
            if (File.Exists(StartupLink)) { File.Delete(StartupLink); return; }
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object lnk = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { StartupLink });
            var lt = lnk.GetType();
            lt.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { Application.ExecutablePath });
            lt.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
            lt.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, lnk, null);
        }
        catch (Exception ex) { MessageBox.Show("Não foi possível alterar a inicialização: " + ex.Message); }
    }

    public static void OpenTaskMgr()
    {
        try { Process.Start("taskmgr.exe"); } catch { }
    }

    void Quit()
    {
        timer.Stop();
        gpuTimer.Dispose();
        HardwareSensors.Close();
        if (settings != null) settings.Close();
        tray.Visible = false;
        tray.Dispose();
        foreach (var w in windows.Values) w.Close();
        windows.Clear();
        ExitThread();
    }

    static string Pct(int v) { return v < 0 ? "--" : v + "%"; }

    static string When(DateTime d)
    {
        if (d == DateTime.MinValue) return "";
        var left = d - DateTime.Now;
        string rel = left.TotalMinutes < 1 ? "agora"
            : left.TotalHours < 1 ? string.Format("em {0} min", (int)left.TotalMinutes)
            : left.TotalDays < 1 ? string.Format("em {0} h {1:00} min", (int)left.TotalHours, left.Minutes)
            : string.Format("em {0} d {1} h", (int)left.TotalDays, left.Hours);
        return string.Format(" · renova {0} ({1:ddd dd/MM HH:mm})", rel, d);
    }

    public string Tooltip
    {
        get
        {
            var sb = new StringBuilder();
            sb.AppendFormat("CPU: {0}%\n", Cpu);
            sb.AppendFormat("Memória: {0:0.0} de {1:0.0} GB ({2}%)\n", UsedGB, TotGB, Mem);
            sb.AppendFormat("{0}: {1}\n", Gpu.Name, Pct(Gpu.Util));
            if (Gpu.VramPct >= 0) sb.AppendFormat("VRAM: {0:0.0} de {1:0.0} GB ({2}%)\n", Gpu.VramUsedGB, Gpu.VramTotGB, Gpu.VramPct);

            sb.Append("\nTemperaturas\n");
            var board = Temps.Board;
            int cpuLines = 0;
            foreach (var t in board) if (t.Key.StartsWith("CPU")) cpuLines++;
            if (cpuLines == 0)
                sb.Append(HardwareSensors.Status + "\n");
            foreach (var t in board) sb.AppendFormat("{0}: {1} °C\n", t.Key, t.Value);
            if (Gpu.Temp >= 0) sb.AppendFormat("GPU: {0} °C\n", Gpu.Temp);
            foreach (var t in Temps.Disks) sb.AppendFormat("{0}: {1} °C\n", t.Key, t.Value);
            sb.Append("\nClaude");
            if (ClaudeUsage.Status != "OK") sb.Append(" — " + ClaudeUsage.Status);
            sb.Append("\n");
            sb.AppendFormat("Sessão (5 h): {0}{1}\n", Pct(ClaudeUsage.Session), When(ClaudeUsage.SessionReset));
            sb.AppendFormat("Semana: {0}{1}", Pct(ClaudeUsage.Weekly), When(ClaudeUsage.WeeklyReset));
            if (ClaudeUsage.Updated != DateTime.MinValue) sb.AppendFormat("\nAtualizado às {0:HH:mm}", ClaudeUsage.Updated);
            return sb.ToString();
        }
    }

    void OnTick(object sender, EventArgs e)
    {
        if (settingsRequest != null && settingsRequest.WaitOne(0)) ShowSettings();
        if (ticks % 20 == 0)
        {
            try
            {
                DateTime write = File.GetLastWriteTimeUtc(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json"));
                if (lastCredentialWrite != DateTime.MinValue && write != lastCredentialWrite) ClaudeUsage.CredentialsChanged();
                lastCredentialWrite = write;
            }
            catch { }
        }
        bool fresh = ticks++ % 4 == 0;
        if (fresh) { Sample(); UpdateTheme(); }
        if (ticks % (4 * 180) == 0) ClaudeUsage.Refresh();   // a cada 3 min

        var bars = new List<IntPtr>();
        IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) bars.Add(main);
        IntPtr sec = IntPtr.Zero;
        while ((sec = Native.FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            bars.Add(sec);

        var gone = new List<IntPtr>();
        foreach (var k in windows.Keys) if (!bars.Contains(k)) gone.Add(k);
        foreach (var k in gone) { windows[k].Close(); windows.Remove(k); }

        foreach (var b in bars)
        {
            MeterWindow w;
            if (!windows.TryGetValue(b, out w))
            {
                w = new MeterWindow(this, b);
                windows[b] = w;
                w.Show();
                fresh = true;
            }
            w.Place(fresh);
        }
    }

    void Sample()
    {
        long i, k, u;
        if (Native.GetSystemTimes(out i, out k, out u))
        {
            long t = k + u, dt = t - pTotal, di = i - pIdle;
            pIdle = i; pTotal = t;
            if (dt > 0) Cpu = (int)Math.Round(Math.Max(0, Math.Min(100, (dt - di) * 100.0 / dt)));
        }
        var m = new Native.MEMSTAT();
        if (Native.GlobalMemoryStatusEx(m))
        {
            Mem = (int)m.dwMemoryLoad;
            UsedGB = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
            TotGB = m.ullTotalPhys / 1073741824.0;
        }
    }

    void UpdateTheme()
    {
        try
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            Light = v is int && (int)v == 1;
        }
        catch { }
    }
}

// Mostrador de duas linhas e três colunas (CPU/RAM · GPU/VRAM · Claude 5h/Semana).
public class MeterWindow : Form
{
    const int COL_W = 64;       // largura de cada coluna para barra de 48 px (100%)
    const int GAP = 12;         // espaço entre colunas
    const int PAD = 9;          // margem interna
    const int MARGIN_LEFT = 8;  // distância da borda esquerda da barra

    readonly TaskbarMeter app;
    readonly IntPtr taskbar;
    readonly ToolTip tip;
    MonitorDetails details;
    float detailsScale = 1;
    bool hover, dirty = true, shown = true;
    int lastX = int.MinValue, lastY, lastH;

    public MeterWindow(TaskbarMeter app, IntPtr taskbar)
    {
        this.app = app;
        this.taskbar = taskbar;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        Size = new Size(1, 1);
        Text = "Monitor CPU/Memória/GPU/Claude";

        tip = new ToolTip();
        tip.InitialDelay = 400;
        tip.AutoPopDelay = 20000;
        tip.ShowAlways = true;
        tip.OwnerDraw = true;
        tip.UseAnimation = false;
        tip.UseFading = false;
        tip.Popup += delegate(object sender, PopupEventArgs e)
        {
            details = new MonitorDetails(app);
            using (var graphics = CreateGraphics()) detailsScale = graphics.DpiX / 96f;
            float limit = (Screen.FromControl(this).WorkingArea.Height - 20f) / details.Height;
            detailsScale = Math.Max(0.5f, Math.Min(detailsScale, limit));
            e.ToolTipSize = new Size((int)Math.Ceiling(MonitorDetails.Width * detailsScale), (int)Math.Ceiling(details.Height * detailsScale));
        };
        tip.Draw += delegate(object sender, DrawToolTipEventArgs e)
        {
            if (details == null) details = new MonitorDetails(app);
            var state = e.Graphics.Save();
            e.Graphics.ScaleTransform(detailsScale, detailsScale);
            details.Paint(e.Graphics);
            e.Graphics.Restore(state);
        };
        tip.SetToolTip(this, "Resumo do computador");
        FormClosed += delegate { tip.Dispose(); };

        MouseEnter += delegate { hover = true; dirty = true; Place(false); };
        MouseLeave += delegate { hover = false; dirty = true; Place(false); };
        MouseUp += (s, e) =>
        {
            if (e.Button == MouseButtons.Right) { Native.SetForegroundWindow(Handle); app.Menu.Show(Cursor.Position); }
            else if (e.Button == MouseButtons.Left) app.ShowSettings();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x80 | 0x8 | 0x08000000;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    void SetShown(bool v)
    {
        if (v == shown) return;
        shown = v;
        if (v) { Show(); dirty = true; } else Hide();
    }

    bool IsFullscreenApp()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return false;
        var sb = new StringBuilder(64);
        Native.GetClassName(fg, sb, 64);
        string c = sb.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
        Native.RECT r;
        if (!Native.GetWindowRect(fg, out r)) return false;
        Rectangle sc = Screen.FromHandle(taskbar).Bounds;
        return r.L <= sc.Left && r.T <= sc.Top && r.R >= sc.Right && r.B >= sc.Bottom;
    }

    public void Place(bool fresh)
    {
        if (fresh) dirty = true;

        Native.RECT tr;
        if (!Native.IsWindow(taskbar) || !Native.GetWindowRect(taskbar, out tr)) { SetShown(false); return; }
        int h = tr.B - tr.T;
        if (h <= 0 || h > (tr.R - tr.L) / 2) { SetShown(false); return; }

        double scale = h / 48.0;
        int columns = Math.Max(1, (Indicator.Get(app).Count + 1) / 2);
        int w = (int)Math.Round((2 * PAD + columns * COL_W + (columns - 1) * GAP) * scale);
        int x = Math.Min(tr.R - w, tr.L + (int)Math.Round(Preferences.Offset * scale));
        int y = tr.T;

        SetShown(true);
        if (dirty || x != lastX || y != lastY || h != lastH)
        {
            Render(x, y, w, h, scale);
            lastX = x; lastY = y; lastH = h; dirty = false;
        }
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    Color ValueColor(int pct, Color normal)
    {
        bool light = app.Light;
        if (pct >= 90) return light ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 107, 107);
        if (pct >= 75) return light ? Color.FromArgb(170, 95, 0) : Color.FromArgb(255, 190, 80);
        return normal;
    }

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void Render(int x, int y, int w, int h, double scale)
    {
        bool light = app.Light;
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(1, 0, 0, 0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                if (hover)
                {
                    float pad = (float)(4 * scale);
                    using (var path = RoundRect(new RectangleF(1, pad, w - 2, h - 2 * pad), (float)(5 * scale)))
                    using (var b = new SolidBrush(light ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(20, 255, 255, 255)))
                        g.FillPath(b, path);
                }

                Color fg = light ? Color.FromArgb(26, 26, 26) : Color.White;
                Color dim = light ? Color.FromArgb(96, 96, 96) : Color.FromArgb(200, 200, 200);
                Color claude = light ? Color.FromArgb(184, 84, 50) : Color.FromArgb(232, 140, 105);
                Color sep = light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(50, 255, 255, 255);
                float lineH = (float)(16 * scale);
                float top = (h - 2 * lineH) / 2f;
                float padX = (float)(PAD * scale);
                float colW = (float)(COL_W * scale);
                float gap = (float)(GAP * scale);

                using (var font = new Font("Segoe UI", (float)(12 * scale), FontStyle.Regular, GraphicsUnit.Pixel))
                using (var pen = new Pen(sep, 1f))
                {
                    var indicators = Indicator.Get(app);
                    for (int i = 0; i < indicators.Count; i++)
                    {
                        float cx = padX + (i / 2) * (colW + gap);
                        if (i > 0 && i % 2 == 0) g.DrawLine(pen, cx - gap / 2, top + 2, cx - gap / 2, top + 2 * lineH - 2);
                        var item = indicators[i];
                        DrawLine(g, font, item.Label, item.Value, new RectangleF(cx, top + (i % 2) * lineH, colW, lineH), fg, item.Claude ? claude : dim, item.Temperature);
                    }
                }
            }
            Push(bmp, x, y);
        }
    }

    void DrawLine(Graphics g, Font font, string label, int pct, RectangleF r, Color fg, Color labelColor, bool temperature)
    {
        using (var sf = new StringFormat())
        using (var bl = new SolidBrush(labelColor))
        using (var bv = new SolidBrush(pct < 0 ? labelColor : ValueColor(pct, fg)))
        {
            sf.LineAlignment = StringAlignment.Center;
            sf.Alignment = StringAlignment.Near;
            g.DrawString(label, font, bl, r, sf);
            sf.Alignment = StringAlignment.Far;
            g.DrawString(pct < 0 ? "--" : pct + (temperature ? "°C" : "%"), font, bv, r, sf);
        }
    }

    void Push(Bitmap bmp, int x, int y)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screen);
        IntPtr hb = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = Native.SelectObject(memDc, hb);
        try
        {
            var sz = new Native.SIZE { W = bmp.Width, H = bmp.Height };
            var src = new Native.POINT();
            var dst = new Native.POINT { X = x, Y = y };
            var bf = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screen, ref dst, ref sz, memDc, ref src, 0, ref bf, 2);
        }
        finally
        {
            Native.SelectObject(memDc, old);
            Native.DeleteObject(hb);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
