using System;
using System.IO;
using System.Collections.Generic;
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
   Console.WriteLine("OK: persistência, atualização atômica, seleção e limites de posição.");
  } finally { if (File.Exists(path)) File.Delete(path); }
 }
}
