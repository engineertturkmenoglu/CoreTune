using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>
    /// FPS doğruluk testi: kendi DirectX 11 takas zincirimizle bilinen sayıda kare gönderip
    /// (gerçek değer) ETW ölçümüyle karşılaştırır. "CoreTune.exe --fps-accuracy rapor.txt"
    /// </summary>
    static class SelfTests
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MODE { public uint W, H, RefreshNum, RefreshDen, Format, Scanline, Scaling; }
        [StructLayout(LayoutKind.Sequential)]
        struct SWAPDESC
        {
            public MODE Buffer;
            public uint SampleCount, SampleQuality, Usage, BufferCount;
            public IntPtr Window;
            public int Windowed;
            public uint SwapEffect, Flags;
        }
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr levels, uint numLevels,
            uint sdk, ref SWAPDESC desc, out IntPtr swap, out IntPtr device, out int level, out IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int PresentFn(IntPtr self, uint sync, uint flags);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint p);

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        /// <summary>Tanı: CoreTune (LHM) CPU sensörleri ile HeatSync penceresini aynı anlarda kaydeder.</summary>
        public static int TempCompare(string outDir)
        {
            var sb = new StringBuilder();
            Directory.CreateDirectory(outDir);
            bool ok = Lhm.Start(false);
            sb.AppendLine("LHM=" + ok + " " + Lhm.Error + " PawnIO=" + Lhm.PawnIOInstalled);
            Process hs = null;
            string hsDir = @"C:\Program Files\HeatSync-ArrowFix", hsExe = Path.Combine(hsDir, "HeatSync-ArrowFix.exe");
            bool hsDebug = File.Exists(hsExe);
            var startLog = DateTime.Now;
            if (hsDebug)
            {
                // HeatSync'i LCD paketlerini kaydeden --debug modunda yeniden başlat (test sonunda normale döner)
                foreach (var p in Process.GetProcessesByName("HeatSync-ArrowFix")) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
                Thread.Sleep(1500);
                try { Process.Start(new ProcessStartInfo(hsExe, "-auto --debug") { WorkingDirectory = hsDir, UseShellExecute = true }); }
                catch (Exception ex) { sb.AppendLine("HeatSync debug baslatilamadi: " + ex.Message); hsDebug = false; }
                Thread.Sleep(12000);
            }
            bool stopLoad = false;
            var load = new List<Thread>();
            PerformanceCounter acpi = null;
            try
            {
                var inst = new PerformanceCounterCategory("Thermal Zone Information").GetInstanceNames();
                if (inst.Length > 0) { acpi = new PerformanceCounter("Thermal Zone Information", "Temperature", inst[0], true); acpi.NextValue(); }
            }
            catch { }
            sb.AppendLine("zaman     asama   Tctl   CCD1   ACPI   paketW");
            var start = DateTime.Now;
            int n = 0;
            while (true)
            {
                double t = (DateTime.Now - start).TotalSeconds;
                if (t > 92) break;
                string phase = t < 10 ? "bosta" : t < 70 ? "YUK" : "soguma";
                if (phase == "YUK" && load.Count == 0)
                    for (int c = 0; c < Environment.ProcessorCount; c++)
                    {
                        var th = new Thread(() => { double x = 1; while (!stopLoad) x = Math.Sqrt(x + 1.0001); }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                        th.Start(); load.Add(th);
                    }
                if (phase == "soguma") stopLoad = true;
                Lhm.Update();
                float ac = -1;
                try { if (acpi != null) ac = acpi.NextValue() - 273.15f; } catch { }
                sb.AppendLine(string.Format("{0}  {1,-7} {2,5:0.0}  {3,5:0.0}  {4,5:0.0}  {5,5:0.0}", DateTime.Now.ToString("HH:mm:ss"), phase, Lhm.CpuTctl, Lhm.CpuCcd, ac, Lhm.CpuPower));
                if (hs != null)
                {
                    try
                    {
                        hs.Refresh();
                        RECT r;
                        if (GetWindowRect(hs.MainWindowHandle, out r) && r.R - r.L > 50)
                        {
                            if (n == 0) SetForegroundWindow(hs.MainWindowHandle);
                            // Yalnızca "ŞU AN LCD'YE GİDEN" değerler bölümü
                            int w = r.R - r.L, h = r.B - r.T;
                            var crop = new Rectangle(r.L, r.T + (int)(h * 0.76), (int)(w * 0.55), (int)(h * 0.16));
                            using (var bmp = new Bitmap(crop.Width, crop.Height))
                            {
                                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(crop.X, crop.Y, 0, 0, bmp.Size);
                                bmp.Save(Path.Combine(outDir, "hs_" + n.ToString("00") + "_" + phase + "_" + DateTime.Now.ToString("HHmmss") + ".png"));
                            }
                        }
                    }
                    catch (Exception ex) { sb.AppendLine("ekran goruntusu hatasi: " + ex.Message); }
                }
                n++;
                Thread.Sleep(1000);
            }
            stopLoad = true;
            Lhm.Stop();
            if (hsDebug)
            {
                // En yeni LCD kaydını kopyala ve HeatSync'i normal modda yeniden başlat
                try
                {
                    var lg = new DirectoryInfo(Path.Combine(hsDir, "logs")).GetFiles("lcd_*.log").Where(f => f.LastWriteTime >= startLog).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                    if (lg != null) File.Copy(lg.FullName, Path.Combine(outDir, "heatsync_lcd.log"), true);
                    else sb.AppendLine("HeatSync LCD kaydi bulunamadi");
                }
                catch (Exception ex) { sb.AppendLine("kayit kopyalanamadi: " + ex.Message); }
                foreach (var p in Process.GetProcessesByName("HeatSync-ArrowFix")) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
                Thread.Sleep(1500);
                try { Process.Start(new ProcessStartInfo(hsExe, "-auto") { WorkingDirectory = hsDir, UseShellExecute = true }); } catch { }
            }
            File.WriteAllText(Path.Combine(outDir, "temp-compare.txt"), sb.ToString(), Encoding.UTF8);
            return 0;
        }

        public static int FpsAccuracy(string outFile)
        {
            var sb = new StringBuilder();
            Application.EnableVisualStyles();
            Theme.Init();
            HwMonitor.Start();
            bool ok = FpsTracker.Start();
            sb.AppendLine("ETW basladi=" + ok + " hata=" + FpsTracker.Error + " olayKimligiSuzgeci=" + FpsTracker.FilteredByEventId);
            var form = new Form { Text = "CoreTune FPS doğruluk testi", ClientSize = new Size(480, 270), StartPosition = FormStartPosition.CenterScreen, TopMost = true };
            form.Show();
            Application.DoEvents();

            var d = new SWAPDESC();
            d.Buffer.Format = 28; d.SampleCount = 1; d.Usage = 0x20; d.BufferCount = 1;
            d.Window = form.Handle; d.Windowed = 1; d.SwapEffect = 0;
            IntPtr swap, dev, ctx; int fl;
            int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d, out swap, out dev, out fl, out ctx);
            if (hr != 0) { sb.AppendLine("D3D11 olusturulamadi hr=0x" + hr.ToString("X8")); File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8); return 1; }
            var present = (PresentFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(swap), 8 * IntPtr.Size), typeof(PresentFn));
            int pid = Process.GetCurrentProcess().Id;
            timeBeginPeriod(1);
            Thread.Sleep(1500);

            sb.AppendLine();
            sb.AppendLine("Asama                           Gercek FPS   CoreTune FPS (ort / min-max)   Hata");
            Phase(sb, present, swap, pid, "Sinirsiz (V-Sync kapali)", 0, 8, false);
            Phase(sb, present, swap, pid, "Sinirsiz + gosterge ACIK", 0, 8, true);
            Phase(sb, present, swap, pid, "240 FPS sinirli", 240, 7, false);
            Phase(sb, present, swap, pid, "144 FPS sinirli", 144, 7, false);
            Phase(sb, present, swap, pid, "144 FPS + gosterge ACIK", 144, 7, true);
            Phase(sb, present, swap, pid, "60 FPS sinirli", 60, 7, false);
            sb.AppendLine();
            sb.AppendLine("ETW: " + FpsTracker.LostInfo());

            var s = HwMonitor.Latest;
            sb.AppendLine();
            sb.AppendLine("GPU kaynagi: " + HwMonitor.GpuSource);
            if (s != null)
                sb.AppendLine("CoreTune GPU: sicaklik=" + s.GpuTemp + " frekans=" + s.GpuMhz + " guc=" + s.GpuPower.ToString("0.0") + " kullanim=" + s.GpuPct.ToString("0") + " vram=" + (s.VramUsed / 1048576).ToString("0") + "MB");
            string smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (File.Exists(smi))
                sb.AppendLine("nvidia-smi : " + Shell.Run(smi, "--query-gpu=temperature.gpu,clocks.gr,power.draw,utilization.gpu,memory.used --format=csv,noheader", 5000));
            if (s != null) sb.AppendLine("CPU: kullanim=" + s.CpuPct.ToString("0") + "% sicaklik=" + s.CpuTemp.ToString("0") + " kaynak=" + HwMonitor.CpuTempSource + " frekans=" + s.CpuMhz.ToString("0"));

            timeEndPeriod(1);
            FpsTracker.Stop();
            form.Close();
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        static void Phase(StringBuilder sb, PresentFn present, IntPtr swap, int pid, string name, int target, double dur, bool overlay)
        {
            if (overlay) Overlay.ShowOverlay();
            var sw = Stopwatch.StartNew();
            long counted = 0;
            double next = 0, lastPump = 0, lastSample = 0;
            var meas = new List<double>();
            while (true)
            {
                double t = sw.Elapsed.TotalSeconds;
                if (t >= dur) break;
                present(swap, 0, 0);
                if (t >= 2.0) counted++;
                if (t - lastPump > 0.02) { Application.DoEvents(); lastPump = t; }
                if (t >= 3.5 && t - lastSample >= 0.5)
                {
                    var st = FpsTracker.Stats(pid);
                    if (st.Valid && st.Fps > 0) meas.Add(st.Fps);
                    lastSample = t;
                }
                if (target > 0)
                {
                    next += 1.0 / target;
                    double rem;
                    while ((rem = next - sw.Elapsed.TotalSeconds) > 0)
                    {
                        if (rem > 0.0015) Thread.Sleep(1); else Thread.SpinWait(40);
                    }
                }
            }
            if (overlay) Overlay.HideOverlay();
            double truth = counted / (dur - 2.0);
            double avg = meas.Count > 0 ? meas.Average() : 0;
            double err = truth > 0 ? (avg - truth) / truth * 100 : 0;
            sb.AppendLine(string.Format("{0,-32}{1,10:0.0}   {2,10:0.0} / {3:0}-{4:0}{5,16}",
                name, truth, avg, meas.Count > 0 ? meas.Min() : 0, meas.Count > 0 ? meas.Max() : 0, (err >= 0 ? "+" : "") + err.ToString("0.0") + "%"));
            Application.DoEvents();
            Thread.Sleep(800);
        }
    }
}
