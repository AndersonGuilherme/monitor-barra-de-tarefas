using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;

static class InicializacaoAutomatica
{
    public static string TaskName { get { return "TaskbarMonitor-" + WindowsIdentity.GetCurrent().User.Value; } }
    static DateTime checkedAt = DateTime.MinValue;
    static bool enabled;
    public static bool Enabled
    {
        get
        {
            if ((DateTime.Now - checkedAt).TotalSeconds < 5) return enabled;
            checkedAt = DateTime.Now;
            object service = null, folder = null, task = null;
            try
            {
                service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                dynamic scheduler = service;
                scheduler.Connect();
                folder = scheduler.GetFolder("\\");
                task = ((dynamic)folder).GetTask(TaskName);
                enabled = ((dynamic)task).Enabled;
            }
            catch { enabled = false; }
            finally
            {
                foreach (object value in new[] { task, folder, service }) if (value != null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
            }
            return enabled;
        }
    }
    public static void Configure(bool activate, bool restart)
    {
        string script = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configurar-Inicializacao.ps1");
        if (!File.Exists(script)) throw new FileNotFoundException("Reinstale o pacote completo: o configurador de inicialização não foi encontrado.");
        string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(powershell, "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -Acao " + (activate ? "Ativar" : "Desativar") + (restart ? " -Reiniciar" : ""));
        start.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
        start.UseShellExecute = true;
        start.Verb = "runas";
        start.WindowStyle = ProcessWindowStyle.Hidden;
        Process.Start(start);
        checkedAt = DateTime.MinValue;
    }
}
