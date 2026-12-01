using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CoreTune
{
    // =====================================================================
    //  DLSS / UPSCALER — yalnızca OKUR. Oyun dosyalarına, sürücü ayarlarına
    //  dokunmaz; DLL değiştirmez, oyuna enjekte etmez (hile korumalarıyla güvenli).
    // =====================================================================
    public static class Dlss
    {
        // ---------------- Ekran kartı desteği ----------------
        public class GpuSupport
        {
            public string Gpu = "", Vendor = "";
            public int RtxGen;            // 20, 30, 40, 50 ... (0 = RTX değil)
            public bool SuperRes, RayRecon, FrameGen, MultiFrameGen, Dlss5;
            public string Note = "";
        }

        public static GpuSupport Support()
        {
            var s = new GpuSupport();
            var gpus = SysInfo.Gpus ?? new List<GpuInfo>();
            // Dizüstünde ilk sırada dahili GPU olabilir: önce RTX kartı ara.
            var g = gpus.FirstOrDefault(x => Regex.IsMatch(x.Name ?? "", @"RTX", RegexOptions.IgnoreCase))
                 ?? gpus.FirstOrDefault(x => (x.Name + " " + x.Vendor).IndexOf("nvidia", StringComparison.OrdinalIgnoreCase) >= 0)
                 ?? gpus.FirstOrDefault();
            if (g == null) { s.Note = "Ekran kartı okunamadı."; return s; }
            s.Gpu = g.Name;
            string n = (g.Name + " " + g.Vendor).ToLowerInvariant();
            s.Vendor = n.Contains("nvidia") ? "NVIDIA" : (n.Contains("amd") || n.Contains("radeon")) ? "AMD" : n.Contains("intel") ? "Intel" : g.Vendor;
            s.RtxGen = RtxGeneration(g.Name);
            if (s.RtxGen == 0)
            {
                s.Note = s.Vendor == "NVIDIA"
                    ? "DLSS yalnızca GeForce RTX kartlarda çalışır (GTX serisi desteklemez). Oyunlarda FSR veya XeSS kullanabilirsiniz."
                    : "DLSS yalnızca NVIDIA GeForce RTX kartlarda çalışır. " + (s.Vendor == "AMD" ? "AMD kartlarda oyun içinden FSR'yi seçin." : s.Vendor == "Intel" ? "Intel kartlarda oyun içinden XeSS'i seçin." : "Oyunlarda FSR veya XeSS kullanabilirsiniz.");
                return s;
            }
            s.SuperRes = true;               // RTX 20 ve sonrası
            s.RayRecon = true;               // RTX 20 ve sonrası
            s.FrameGen = s.RtxGen >= 40;     // DLSS 3 Frame Generation: RTX 40+
            s.MultiFrameGen = s.RtxGen >= 50; // DLSS 4 Multi Frame Generation: RTX 50+
            s.Dlss5 = s.RtxGen >= 50;        // NVIDIA duyurusu: RTX 50 serisi
            s.Note = s.RtxGen >= 50
                ? "Kartınız tüm DLSS özelliklerini destekler. DLSS 5'in çalışması için oyunun DLSS 5'i desteklemesi gerekir (oyun güncellemesiyle gelir)."
                : s.RtxGen >= 40
                    ? "Süper Çözünürlük, Ray Reconstruction ve Frame Generation desteklenir. Çoklu Kare Üretimi ve DLSS 5 RTX 50 serisi gerektirir."
                    : "Süper Çözünürlük ve Ray Reconstruction desteklenir. Frame Generation RTX 40, Çoklu Kare Üretimi ve DLSS 5 RTX 50 serisi gerektirir.";
            return s;
        }

        /// <summary>"NVIDIA GeForce RTX 4070 Laptop GPU" -> 40, "RTX 2080 Ti" -> 20, "RTX 5090" -> 50. RTX A/Quadro -> 30 kabul edilir.</summary>
        public static int RtxGeneration(string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) < 0) return 0;
            // İş istasyonu kartları önce: RTX PRO 6000 Blackwell / RTX 2000 Ada / RTX A4000 (Ampere) / Quadro RTX (Turing)
            if (Regex.IsMatch(name, @"RTX\s*PRO", RegexOptions.IgnoreCase) || name.IndexOf("Blackwell", StringComparison.OrdinalIgnoreCase) >= 0) return 50;
            if (Regex.IsMatch(name, @"\bAda\b", RegexOptions.IgnoreCase)) return 40;
            if (Regex.IsMatch(name, @"RTX\s*A\d", RegexOptions.IgnoreCase)) return 30;
            if (Regex.IsMatch(name, @"Quadro\s*RTX", RegexOptions.IgnoreCase)) return 20;
            var m = Regex.Match(name, @"RTX\s*(\d{4})", RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            int gen = int.Parse(m.Groups[1].Value) / 1000 * 10; // 4070 -> 40, 2080 -> 20, 5090 -> 50
            return gen >= 20 ? gen : 0;
        }

        // ---------------- Oyunlardaki kütüphaneler ----------------
        public enum Kind { SuperRes, FrameGen, RayRecon, Streamline, Fsr, Xess }

        static readonly Dictionary<string, Kind> Known = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase)
        {
            { "nvngx_dlss.dll", Kind.SuperRes },
            { "nvngx_dlssg.dll", Kind.FrameGen },
            { "nvngx_dlssd.dll", Kind.RayRecon },
            { "sl.interposer.dll", Kind.Streamline },
            { "amd_fidelityfx_dx12.dll", Kind.Fsr },
            { "amd_fidelityfx_vk.dll", Kind.Fsr },
            { "ffx_fsr2_api_x64.dll", Kind.Fsr },
            { "ffx_fsr2_api_dx12_x64.dll", Kind.Fsr },
            { "amd_fidelityfx_upscaler_dx12.dll", Kind.Fsr },
            { "libxess.dll", Kind.Xess },
        };

        public class Lib { public Kind Kind; public string Path = "", Version = ""; public Version V; }

        public class GameResult
        {
            public string Name = "", Source = "", Dir = "", Exe = "";
            public readonly Dictionary<Kind, Lib> Libs = new Dictionary<Kind, Lib>();
            public bool HasDlss { get { return Libs.ContainsKey(Kind.SuperRes) || Libs.ContainsKey(Kind.FrameGen) || Libs.ContainsKey(Kind.RayRecon); } }
            public bool HasAny { get { return Libs.Count > 0; } }
            public Lib Get(Kind k) { Lib l; return Libs.TryGetValue(k, out l) ? l : null; }
        }

        /// <summary>DLSS kütüphanesinin dosya sürümünden kullanıcıya gösterilecek nesil adı.</summary>
        public static string Generation(Lib l)
        {
            if (l == null) return "—";
            var v = l.V;
            if (v == null) return "Var";
            switch (l.Kind)
            {
                case Kind.SuperRes:
                case Kind.RayRecon:
                    if (v.Major < 2) return "DLSS 1";
                    if (v.Major == 2) return "DLSS 2";
                    if (v.Major == 3) return "DLSS 3." + Math.Max(0, v.Minor);
                    if (v.Major == 310) return v.Minor >= 5 ? "DLSS 4.5" : "DLSS 4";
                    if (v.Major > 310) return "Yeni nesil";
                    return "DLSS";
                case Kind.FrameGen:
                    if (v.Major == 3) return "FG (DLSS 3)";
                    if (v.Major == 310) return "MFG (DLSS 4)";
                    if (v.Major > 310) return "Yeni nesil";
                    return "FG";
                case Kind.Fsr: return "FSR";
                case Kind.Xess: return "XeSS " + v.Major + "." + v.Minor;
                default: return "Var";
            }
        }

        /// <summary>Steam / Epic kütüphanelerini ve oyun profillerini tarar. Uzun sürebilir: arka plan iş parçacığında çağırın.</summary>
        public static List<GameResult> ScanGames(Action<string> progress)
        {
            var targets = new List<GameResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Games.Scan())
            {
                string dir = f.InstallDir;
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || !seen.Add(Norm(dir))) continue;
                targets.Add(new GameResult { Name = f.Name, Source = f.Source, Dir = dir, Exe = f.Exe });
            }
            foreach (var p in Games.Profiles)
            {
                if (string.IsNullOrEmpty(p.Exe) || !File.Exists(p.Exe)) continue;
                string dir = GuessRoot(p.Exe);
                // Zaten taranan bir oyunun klasörünün içindeyse atla.
                if (dir == null || seen.Any(s => Norm(dir).StartsWith(s, StringComparison.OrdinalIgnoreCase)) || !seen.Add(Norm(dir))) continue;
                targets.Add(new GameResult { Name = p.Name, Source = "Profil", Dir = dir, Exe = p.Exe });
            }
            int i = 0;
            foreach (var t in targets)
            {
                i++;
                if (progress != null) progress("Taranıyor (" + i + "/" + targets.Count + "): " + t.Name);
                try { ScanDir(t); } catch { }
            }
            return targets.OrderByDescending(t => t.HasDlss).ThenByDescending(t => t.HasAny).ThenBy(t => t.Name).ToList();
        }

        static string Norm(string d) { return d.TrimEnd('\\', '/') + "\\"; }

        /// <summary>Profil exe'sinden oyunun kök klasörünü tahmin eder (Unreal: ...\Binaries\Win64\x.exe -> 3 üst klasör).</summary>
        static string GuessRoot(string exe)
        {
            try
            {
                var d = new DirectoryInfo(Path.GetDirectoryName(exe));
                if (d.Name.Equals("Win64", StringComparison.OrdinalIgnoreCase) && d.Parent != null && d.Parent.Name.Equals("Binaries", StringComparison.OrdinalIgnoreCase) && d.Parent.Parent != null && d.Parent.Parent.Parent != null)
                    return d.Parent.Parent.Parent.FullName;
                if ((d.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) || d.Name.Equals("x64", StringComparison.OrdinalIgnoreCase) || d.Name.Equals("Win64", StringComparison.OrdinalIgnoreCase)) && d.Parent != null && d.Parent.Parent != null)
                    return d.Parent.FullName;
                // Sürücü kökünü veya Program Files'ı asla tarama.
                if (d.Parent == null || d.Parent.Parent == null) return null;
                return d.FullName;
            }
            catch { return null; }
        }

        const int MaxDepth = 12, MaxDirs = 20000;

        static void ScanDir(GameResult r)
        {
            var stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(r.Dir, 0));
            int dirs = 0;
            while (stack.Count > 0 && dirs < MaxDirs)
            {
                var cur = stack.Pop();
                dirs++;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(cur.Key, "*.dll"))
                    {
                        Kind k;
                        if (!Known.TryGetValue(Path.GetFileName(f), out k)) continue;
                        var lib = Read(f, k);
                        Lib old;
                        // Aynı türden birden fazla kopya (ör. Unreal eklentisi + oyun klasörü): en yenisi
                        if (!r.Libs.TryGetValue(k, out old) || Newer(lib.V, old.V)) r.Libs[k] = lib;
                    }
                    if (cur.Value >= MaxDepth) continue;
                    foreach (var sub in Directory.EnumerateDirectories(cur.Key))
                    {
                        try
                        {
                            var a = File.GetAttributes(sub);
                            if ((a & FileAttributes.ReparsePoint) != 0) continue; // bağlantı / junction döngülerine girme
                            // DLSS 5 Modu'nun kurduğu klasörler oyunun kendi DLSS'i değildir
                            string sn = Path.GetFileName(sub);
                            if (sn.Equals("host64", StringComparison.OrdinalIgnoreCase) || sn.Equals("OptiScaler", StringComparison.OrdinalIgnoreCase) || sn.Equals("reshade-shaders", StringComparison.OrdinalIgnoreCase)) continue;
                        }
                        catch { continue; }
                        stack.Push(new KeyValuePair<string, int>(sub, cur.Value + 1));
                    }
                }
                catch { }
            }
        }

        static bool Newer(Version a, Version b)
        {
            if (a == null) return false;
            if (b == null) return true;
            return a > b;
        }

        static Lib Read(string path, Kind k)
        {
            var l = new Lib { Kind = k, Path = path };
            try
            {
                var fi = FileVersionInfo.GetVersionInfo(path);
                // DLSS dosya sürümleri "3,7,10,0" gibi virgüllü de gelebilir; sayısal alanlardan kur.
                if (fi.FileMajorPart > 0 || fi.FileMinorPart > 0 || fi.FileBuildPart > 0)
                    l.V = new Version(fi.FileMajorPart, fi.FileMinorPart, fi.FileBuildPart, fi.FilePrivatePart);
                l.Version = l.V != null ? l.V.Major + "." + l.V.Minor + "." + l.V.Build + (l.V.Revision > 0 ? "." + l.V.Revision : "") : (fi.FileVersion ?? "");
            }
            catch { }
            return l;
        }
    }
}
