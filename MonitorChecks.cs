using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
class MonitorChecks {
 [STAThread] static void Main() {
  string path = Path.Combine(Path.GetTempPath(), "TaskbarMonitor-check-" + Guid.NewGuid().ToString("N") + ".json");
  try {
   Preferences.Selected = new HashSet<string>(new[] { "cpu", "weekly", "gpuTemp" });
   Preferences.AutoRenew = false; Preferences.Offset = 24;
   Preferences.Save(path);
   Preferences.Selected = new HashSet<string>(new[] { "ram" });
   Preferences.AutoRenew = true; Preferences.Offset = 0;
   Preferences.Load(path);
   if (!Preferences.Selected.SetEquals(new[] { "cpu", "weekly", "gpuTemp" }) || Preferences.AutoRenew || Preferences.Offset != 24) throw new Exception("Persistência falhou.");
   Preferences.Offset = 32; Preferences.Save(path); Preferences.Load(path);
   if (Preferences.Offset != 32) throw new Exception("Atualização atômica falhou.");
   File.WriteAllText(path, "{\"indicators\":[\"cpu\",\"desconhecido\"],\"offset\":99999,\"autoRenew\":true}");
   Preferences.Load(path);
   if (!Preferences.Selected.SetEquals(new[] { "cpu" }) || Preferences.Offset != 1600) throw new Exception("Validação falhou.");
   var cases = new[] {
    new Rectangle(0,0,1920,1032), new Rectangle(-1920,0,1920,1032),
    new Rectangle(1920,-1080,2560,1392), new Rectangle(0,48,1280,672)
   };
   foreach (var work in cases) {
    foreach (var point in new[] { new Point(work.Left,work.Bottom), new Point(work.Right-60,work.Top-48) }) {
     var popup = PopupLayout.Fit(work, new Rectangle(point, new Size(300,48)), new Size(420,760));
     if(!work.Contains(popup)) throw new Exception("Painel fora do monitor: " + popup);
    }
   }
   var bottom = PopupLayout.Fit(cases[0], new Rectangle(0,1032,300,48), new Size(420,600));
   if(bottom.Bottom >= 1032) throw new Exception("Painel deve ficar acima da barra inferior.");
   if (GitHubUpdates.ParseVersion("v1.0.10") <= GitHubUpdates.ParseVersion("v1.0.9")) throw new Exception("Comparação de versões incorreta.");
   if (GitHubUpdates.ParseVersion("v1.0.4") != new Version(1,0,4,0)) throw new Exception("Normalização de versão incorreta.");
   Console.WriteLine("OK: preferências, posicionamento do painel e comparação de versões de atualização.");
  } finally { if (File.Exists(path)) File.Delete(path); }
 }
}
