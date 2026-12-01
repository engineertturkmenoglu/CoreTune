using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CoreTune
{
    static class Shell
    {
        static Encoding Oem()
        {
            try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        /// <summary>Komutu gizli pencerede çalıştırır ve çıktısını döndürür.</summary>
        public static string Run(string file, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Oem();
                psi.StandardErrorEncoding = Oem();
                using (var p = Process.Start(psi))
                {
                    // İki akış da eşzamansız okunur; aksi hâlde ReadToEnd işlem bitene kadar bloklar ve zaman aşımı hiç devreye girmez.
                    var outT = p.StandardOutput.ReadToEndAsync();
                    var errT = p.StandardError.ReadToEndAsync();
                    bool timedOut = !p.WaitForExit(timeoutMs);
                    if (timedOut) { try { p.Kill(); } catch { } }
                    // Öldürülen işlemin alt işlemleri akışı açık tutabilir; en fazla 2 sn daha beklenir.
                    string o = "", e = "";
                    try { if (outT.Wait(2000)) o = outT.Result; } catch { }
                    try { if (errT.Wait(2000)) e = errT.Result; } catch { }
                    if (timedOut) return "HATA: zaman aşımı (" + Path.GetFileName(file) + ", " + (timeoutMs / 1000) + " sn)";
                    return (o + "\r\n" + e).Trim();
                }
            }
            catch (Exception ex) { return "HATA: " + ex.Message; }
        }

        public static string Run(string file, string args) { return Run(file, args, 60000); }

        public static void Open(string target)
        {
            try { Process.Start(target); }
            catch (Exception ex) { MessageBox.Show("Açılamadı: " + target + "\n" + ex.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        public static void Open(string file, string args)
        {
            try { Process.Start(file, args); }
            catch (Exception ex) { MessageBox.Show("Açılamadı: " + file + "\n" + ex.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    public class PowerPlan
    {
        public string Guid, Name;
        public bool Active;
    }

    static class PowerPlans
    {
        public const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        public const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        public const string Saver = "a1841308-3541-4fab-bc81-f71556f20b4a";

        static readonly Regex Rx = new Regex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\((.+?)\)\s*(\*)?", RegexOptions.Compiled);

        public static List<PowerPlan> List()
        {
            var list = new List<PowerPlan>();
            string o = Shell.Run("powercfg", "/list", 10000);
            foreach (var line in o.Split('\n'))
            {
                var m = Rx.Match(line);
                if (!m.Success) continue;
                var p = new PowerPlan();
                p.Guid = m.Groups[1].Value.ToLowerInvariant();
                p.Name = m.Groups[2].Value.Trim();
                p.Active = m.Groups[3].Success;
                list.Add(p);
            }
            return list;
        }

        public static void SetActive(string guid) { Shell.Run("powercfg", "/setactive " + guid, 10000); }

        public static bool IsUltimateName(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("ultimate") || n.Contains("nihai");
        }

        /// <summary>Nihai Performans planını (gerekirse oluşturup) etkinleştirir.</summary>
        public static string EnableUltimate()
        {
            foreach (var p in List())
            {
                if (p.Guid == Ultimate || IsUltimateName(p.Name)) { SetActive(p.Guid); return p.Name; }
            }
            string o = Shell.Run("powercfg", "-duplicatescheme " + Ultimate, 15000);
            var m = Regex.Match(o, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            if (m.Success) { SetActive(m.Value); return "Nihai Performans"; }
            return null;
        }

        public static string Glyph(PowerPlan p)
        {
            if (p.Guid == Ultimate || IsUltimateName(p.Name)) return "";
            if (p.Guid == High) return "";
            if (p.Guid == Saver) return "";
            return "";
        }
    }
}
