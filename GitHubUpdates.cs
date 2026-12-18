using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

sealed class GitHubRelease
{
    public string Tag, Notes, ZipUrl, ZipName, HashUrl, Digest;
    public long Size;
    public Version Version;
}

static class GitHubUpdates
{
    public const string Repository = "AndersonGuilherme/monitor-barra-de-tarefas";
    public const string ApiRoot = "https://api.github.com/repos/" + Repository;
    public static Version CurrentVersion { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
    public static Version ParseVersion(string tag)
    {
        Version v;
        if (string.IsNullOrWhiteSpace(tag) || !Version.TryParse(tag.TrimStart('v', 'V'), out v)) throw new InvalidDataException("A versão publicada não é compatível com este atualizador.");
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
    }
    static bool Allowed(Uri uri)
    {
        return uri.Scheme == "https" && uri.IsDefaultPort && (uri.Host == "api.github.com" || uri.Host == "github.com" || uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
    }
    static HttpWebResponse Open(string url, bool binary)
    {
        var uri = new Uri(url);
        if (uri.Host != "api.github.com" || !uri.AbsolutePath.StartsWith("/repos/" + Repository + "/", StringComparison.Ordinal)) throw new InvalidDataException("Endereço de atualização fora do repositório configurado.");
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        for (int redirects = 0; redirects < 6; redirects++)
        {
            if (!Allowed(uri)) throw new InvalidDataException("Redirecionamento de download não permitido.");
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent = "TaskbarMonitor-Updater/" + CurrentVersion;
            request.Accept = binary ? "application/octet-stream" : "application/vnd.github+json";
            request.Timeout = 20000; request.ReadWriteTimeout = 60000; request.AllowAutoRedirect = false;
            if (uri.Host == "api.github.com")
            {
                request.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            }
            try
            {
                var response = (HttpWebResponse)request.GetResponse();
                if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                {
                    string location = response.Headers["Location"]; response.Dispose();
                    uri = new Uri(uri, location); continue;
                }
                return response;
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                int code = response == null ? 0 : (int)response.StatusCode;
                if (response != null) response.Dispose();
                if (code == 401 || code == 404) throw new InvalidOperationException("A versão ou o repositório público não está disponível no GitHub. Tente novamente mais tarde.");
                if (code == 403 || code == 429) throw new InvalidOperationException("O GitHub recusou a consulta ou limitou as requisições. Confira o acesso e tente novamente mais tarde.");
                throw new IOException("Não foi possível acessar o GitHub. Verifique sua conexão e tente novamente.");
            }
        }
        throw new IOException("O GitHub retornou redirecionamentos demais.");
    }
    static string Read(string url, bool binary)
    {
        using (var response = Open(url, binary))
        using (var reader = new StreamReader(response.GetResponseStream())) return reader.ReadToEnd();
    }
    public static GitHubRelease Latest()
    {
        var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Read(ApiRoot + "/releases/latest", false));
        if ((bool)data["draft"] || (bool)data["prerelease"]) throw new InvalidDataException("A versão encontrada ainda não é uma versão estável.");
        var release = new GitHubRelease { Tag = Convert.ToString(data["tag_name"]), Notes = Convert.ToString(data["body"]) };
        release.Version = ParseVersion(release.Tag);
        release.ZipName = "Monitor-Barra-de-Tarefas-v" + release.Version.ToString(3) + "-win-x64.zip";
        foreach (var item in (IEnumerable)data["assets"])
        {
            var asset = (Dictionary<string, object>)item;
            if (Convert.ToString(asset["state"]) != "uploaded") continue;
            string name = Convert.ToString(asset["name"]);
            if (name == release.ZipName)
            {
                release.ZipUrl = Convert.ToString(asset["url"]); release.Size = Convert.ToInt64(asset["size"]);
                object digest; if (asset.TryGetValue("digest", out digest)) release.Digest = Convert.ToString(digest);
            }
            if (name == release.ZipName + ".sha256") release.HashUrl = Convert.ToString(asset["url"]);
        }
        if (release.ZipUrl == null || release.HashUrl == null || release.Size <= 0 || release.Size > 150 * 1024 * 1024) throw new InvalidDataException("A versão publicada ainda não tem um pacote completo com checksum. Tente mais tarde.");
        return release;
    }
    public static string Hash(string path)
    {
        using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
    public static string Download(GitHubRelease release, Action<int> progress)
    {
        string checksum = Read(release.HashUrl, true).Trim();
        string[] parts = checksum.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !System.Text.RegularExpressions.Regex.IsMatch(parts[0], "^[a-fA-F0-9]{64}$") || parts[1] != release.ZipName) throw new InvalidDataException("O checksum publicado não corresponde ao pacote.");
        string folder = Path.Combine(Preferences.Folder, "updates", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, release.ZipName);
        using (var response = Open(release.ZipUrl, true))
        using (var input = response.GetResponseStream())
        using (var output = File.Create(path))
        {
            byte[] buffer = new byte[65536]; long total = 0; int count, previous = -1;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += count; if (total > release.Size) throw new InvalidDataException("O download ultrapassou o tamanho publicado.");
                output.Write(buffer, 0, count);
                int percent = (int)(total * 99 / release.Size);
                if (percent != previous) { progress(percent); previous = percent; }
            }
            if (total != release.Size) throw new InvalidDataException("Download incompleto. A instalação não foi alterada.");
        }
        string hash = Hash(path);
        if (!hash.Equals(parts[0], StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrEmpty(release.Digest) && release.Digest != "sha256:" + hash)) throw new InvalidDataException("A verificação SHA256 falhou. A instalação não foi alterada.");
        progress(100); return path;
    }
    public static void Install(GitHubRelease release, string path)
    {
        string helper = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Aplicar-Atualizacao.ps1");
        if (!File.Exists(helper)) throw new FileNotFoundException("Reinstale o pacote completo: o instalador de atualizações está ausente.");
        string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        string args = "-NoProfile -ExecutionPolicy Bypass -File \"" + helper + "\" -PackagePath \"" + path + "\" -InstallDirectory \"" + AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') + "\" -ExpectedVersion " + release.Version.ToString(3) + " -ExpectedHash " + Hash(path) + " -MainPid " + Process.GetCurrentProcess().Id;
        Process.Start(new ProcessStartInfo(shell, args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory });
    }
}

sealed class UpdatesWindow : Form
{
    readonly Label status;
    readonly TextBox notes;
    readonly Button check, install;
    readonly ProgressBar progress;
    GitHubRelease release;
    bool busy;
    bool installerStarted;
    public UpdatesWindow()
    {
        Text = "Atualizações · Monitor da Barra de Tarefas";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(700, 500); MinimumSize = new Size(716, 539);
        StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(17, 24, 39); ForeColor = Color.FromArgb(231, 238, 247);
        LabelAt("Mantenha seu monitor atualizado", 24, 18, 650, 35).Font = new Font("Segoe UI Semibold", 19);
        LabelAt("Instalado: v" + GitHubUpdates.CurrentVersion.ToString(3) + "  ·  GitHub / " + GitHubUpdates.Repository, 26, 64, 650, 40);
        status = LabelAt("Verifique se existe uma nova versão estável.", 26, 108, 650, 48);
        check = ButtonAt("Verificar atualizações", 26, 161, 220, async delegate { await Check(); });
        install = ButtonAt("Baixar e instalar", 259, 161, 215, async delegate { await Install(); }); install.Enabled = false;
        progress = new ProgressBar { Location = new Point(26, 215), Size = new Size(648, 13) }; Controls.Add(progress);
        notes = new TextBox { Location = new Point(26, 245), Size = new Size(648, 160), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(27, 38, 55), ForeColor = ForeColor }; Controls.Add(notes);
        LabelAt("Atualizações públicas · sem conta ou token do GitHub", 26, 421, 650, 25);
        LabelAt("O pacote é verificado por SHA256. A versão anterior fica em backup.\nO Windows poderá solicitar autorização para substituir o programa em execução.", 26, 451, 650, 46).Font = new Font("Segoe UI", 9);
        FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) { e.Cancel = true; status.Text = "Aguarde a operação terminar antes de fechar."; } };
        Shown += async delegate { await Check(); };
    }
    Label LabelAt(string text, int x, int y, int w, int h) { var l = new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h) }; Controls.Add(l); return l; }
    Button ButtonAt(string text, int x, int y, int w, EventHandler action) { var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 39), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(36, 111, 121), ForeColor = Color.White }; b.FlatAppearance.BorderSize = 0; b.Click += action; Controls.Add(b); return b; }
    void Busy(bool value) { busy = value; check.Enabled = !value && !installerStarted; install.Enabled = !value && !installerStarted && release != null && release.Version > GitHubUpdates.CurrentVersion; }
    async Task Check()
    {
        Busy(true); release = null; status.Text = "Consultando versões no GitHub...";
        try { release = await Task.Run(() => GitHubUpdates.Latest()); notes.Text = release.Notes.Replace("\n", Environment.NewLine); status.Text = release.Version > GitHubUpdates.CurrentVersion ? "Nova versão disponível: " + release.Tag : "Você está usando a versão mais recente (ou uma versão local mais nova)."; }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { Busy(false); }
    }
    async Task Install()
    {
        if (release == null || release.Version <= GitHubUpdates.CurrentVersion) return;
        if (MessageBox.Show(this, "Instalar " + release.Tag + "? O monitor será reiniciado. Suas preferências, login e inicialização serão preservados.", "Atualizar o monitor", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Busy(true); progress.Value = 0; status.Text = "Baixando e verificando o pacote...";
        try { var observer = new Progress<int>(p => { if (!IsDisposed) progress.Value = p; }); string path = await Task.Run(() => GitHubUpdates.Download(release, p => ((IProgress<int>)observer).Report(p))); GitHubUpdates.Install(release, path); installerStarted = true; status.Text = "Instalador iniciado. Autorize o Windows se solicitado; o monitor será reiniciado."; }
        catch (System.ComponentModel.Win32Exception) { status.Text = "Instalação não autorizada. O monitor continua na versão atual."; }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { Busy(false); }
    }
}
