using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace CoreTune
{
    public class DiskHealthInfo
    {
        public int Number = -1;
        public string Model = "", Serial = "", Firmware = "", Bus = "", Media = "", Source = "";
        public ulong Size;
        public int Health = -1;          // 0 iyi, 1 dikkat, 2 kötü, -1 bilinmiyor
        public int TempC = -1, PercentUsed = -1, AvailSpare = -1, SpareThreshold = -1, CriticalWarning = -1;
        public double ReadTB = -1, WrittenTB = -1;
        public long PowerOnHours = -1, PowerCycles = -1, UnsafeShutdowns = -1, MediaErrors = -1, ReadErrors = -1, WriteErrors = -1;
        public List<string> Notes = new List<string>();

        public int LifePercent { get { return PercentUsed < 0 ? -1 : Math.Max(0, 100 - PercentUsed); } }
        public string HealthText
        {
            get { return Health == 0 ? "İyi" : Health == 1 ? "Dikkat" : Health == 2 ? "Kötü" : "Bilinmiyor"; }
        }
    }

    /// <summary>S.M.A.R.T. / NVMe sağlık bilgisi ve disk hız testi.</summary>
    public static class DiskTools
    {
        // ---------------- Win32 ----------------
        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const uint OPEN_EXISTING = 3, CREATE_ALWAYS = 2;
        const uint FILE_FLAG_NO_BUFFERING = 0x20000000, FILE_FLAG_WRITE_THROUGH = 0x80000000, FILE_FLAG_DELETE_ON_CLOSE = 0x04000000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out uint returned, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(SafeFileHandle h, IntPtr buf, uint n, out uint done, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, IntPtr buf, uint n, out uint done, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetEndOfFile(SafeFileHandle h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);

        // ---------------- Sağlık ----------------
        static string S(ManagementBaseObject o, string p) { try { var v = o[p]; return v == null ? "" : v.ToString().Trim(); } catch { return ""; } }
        static long N(ManagementBaseObject o, string p) { long v; return long.TryParse(S(o, p), out v) ? v : -1; }

        public static List<DiskHealthInfo> Health()
        {
            var list = new List<DiskHealthInfo>();
            const string ns = @"root\Microsoft\Windows\Storage";
            var counters = new Dictionary<string, ManagementBaseObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(ns, "SELECT * FROM MSFT_StorageReliabilityCounter"))
                    foreach (var o in s.Get()) counters[S(o, "DeviceId")] = o;
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher(ns, "SELECT * FROM MSFT_PhysicalDisk"))
                    foreach (ManagementObject o in s.Get())
                    {
                        var d = new DiskHealthInfo();
                        int num; int.TryParse(S(o, "DeviceId"), out num); d.Number = num;
                        d.Model = S(o, "FriendlyName");
                        d.Serial = S(o, "SerialNumber");
                        d.Firmware = S(o, "FirmwareVersion");
                        long sz = N(o, "Size"); d.Size = sz > 0 ? (ulong)sz : 0;
                        long mt = N(o, "MediaType"), bt = N(o, "BusType"), hs = N(o, "HealthStatus");
                        d.Media = mt == 4 ? "SSD" : mt == 3 ? "HDD" : mt == 5 ? "SCM" : "";
                        d.Bus = bt == 17 ? "NVMe" : bt == 11 ? "SATA" : bt == 7 ? "USB" : bt == 8 ? "RAID" : bt == 10 ? "SAS" : "";
                        if (d.Bus == "NVMe" && d.Media == "") d.Media = "SSD";
                        d.Health = hs == 0 ? 0 : hs == 1 ? 1 : hs == 2 ? 2 : -1;

                        if (d.Bus == "NVMe" && ReadNvme(d)) d.Source = "NVMe sağlık kaydı";

                        ManagementBaseObject rc;
                        if (!counters.TryGetValue(S(o, "DeviceId"), out rc))
                        {
                            try
                            {
                                var outp = o.InvokeMethod("GetStorageReliabilityCounter", null, null);
                                rc = outp == null ? null : outp["StorageReliabilityCounter"] as ManagementBaseObject;
                            }
                            catch { rc = null; }
                        }
                        if (rc != null)
                        {
                            if (d.TempC < 0) { long t = N(rc, "Temperature"); if (t > 0 && t < 150) d.TempC = (int)t; }
                            if (d.PercentUsed < 0) { long w = N(rc, "Wear"); if (w >= 0 && w <= 100 && S(rc, "Wear") != "") d.PercentUsed = (int)w; }
                            if (d.PowerOnHours < 0) d.PowerOnHours = N(rc, "PowerOnHours");
                            if (d.PowerCycles < 0) d.PowerCycles = N(rc, "StartStopCycleCount");
                            d.ReadErrors = N(rc, "ReadErrorsUncorrected");
                            d.WriteErrors = N(rc, "WriteErrorsUncorrected");
                            if (d.Source == "") d.Source = "Windows güvenilirlik sayaçları";
                        }
                        if (d.Source == "") d.Source = "Windows sağlık durumu";
                        Evaluate(d);
                        list.Add(d);
                    }
            }
            catch { }
            return list.OrderBy(x => x.Number).ToList();
        }

        static void Evaluate(DiskHealthInfo d)
        {
            int h = Math.Max(0, d.Health);
            if (d.CriticalWarning > 0) { h = 2; d.Notes.Add("Disk kritik uyarı bildiriyor (kod " + d.CriticalWarning + ")."); }
            if (d.AvailSpare >= 0 && d.SpareThreshold > 0 && d.AvailSpare < d.SpareThreshold) { h = 2; d.Notes.Add("Yedek alan eşik değerin altında."); }
            if (d.PercentUsed >= 90) { h = Math.Max(h, 1); d.Notes.Add("Disk ömrünün %" + d.PercentUsed + "'i kullanılmış."); }
            if (d.MediaErrors > 0) { h = Math.Max(h, 1); d.Notes.Add(d.MediaErrors + " medya/veri bütünlüğü hatası kaydedilmiş."); }
            if (d.ReadErrors > 0 || d.WriteErrors > 0) { h = Math.Max(h, 1); d.Notes.Add("Düzeltilemeyen okuma/yazma hataları var."); }
            if (d.TempC >= 70) { h = Math.Max(h, 1); d.Notes.Add("Disk sıcaklığı yüksek."); }
            if (d.Health < 0 && d.Source == "Windows sağlık durumu") d.Health = -1; else d.Health = h;
            if (d.Notes.Count == 0 && d.Health == 0) d.Notes.Add("Herhangi bir sorun bulunmadı.");
        }

        /// <summary>NVMe "SMART / Health Information" kayıt sayfasını (Log Page 02h) okur.</summary>
        static bool ReadNvme(DiskHealthInfo d)
        {
            IntPtr buf = IntPtr.Zero;
            try
            {
                using (var h = CreateFile(@"\\.\PhysicalDrive" + d.Number, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return false;
                    const int len = 8 + 40 + 512;
                    buf = Marshal.AllocHGlobal(len);
                    for (int i = 0; i < len; i++) Marshal.WriteByte(buf, i, 0);
                    Marshal.WriteInt32(buf, 0, 50);       // StorageDeviceProtocolSpecificProperty
                    Marshal.WriteInt32(buf, 4, 0);        // PropertyStandardQuery
                    Marshal.WriteInt32(buf, 8 + 0, 3);    // ProtocolTypeNvme
                    Marshal.WriteInt32(buf, 8 + 4, 2);    // NVMeDataTypeLogPage
                    Marshal.WriteInt32(buf, 8 + 8, 2);    // NVME_LOG_PAGE_HEALTH_INFO
                    Marshal.WriteInt32(buf, 8 + 12, 0);
                    Marshal.WriteInt32(buf, 8 + 16, 40);  // ProtocolDataOffset
                    Marshal.WriteInt32(buf, 8 + 20, 512); // ProtocolDataLength
                    uint ret;
                    if (!DeviceIoControl(h, 0x002D1400, buf, len, buf, len, out ret, IntPtr.Zero)) return false;
                    int off = Marshal.ReadInt32(buf, 8 + 16);
                    if (off <= 0 || off > 64) off = 40;
                    IntPtr p = IntPtr.Add(buf, 8 + off);
                    d.CriticalWarning = Marshal.ReadByte(p, 0);
                    int k = (ushort)Marshal.ReadInt16(p, 1);
                    if (k > 200) d.TempC = k - 273;
                    d.AvailSpare = Marshal.ReadByte(p, 3);
                    d.SpareThreshold = Marshal.ReadByte(p, 4);
                    d.PercentUsed = Marshal.ReadByte(p, 5);
                    d.ReadTB = (ulong)Marshal.ReadInt64(p, 32) * 512000.0 / 1e12;
                    d.WrittenTB = (ulong)Marshal.ReadInt64(p, 48) * 512000.0 / 1e12;
                    d.PowerCycles = Marshal.ReadInt64(p, 112);
                    d.PowerOnHours = Marshal.ReadInt64(p, 128);
                    d.UnsafeShutdowns = Marshal.ReadInt64(p, 144);
                    d.MediaErrors = Marshal.ReadInt64(p, 160);
                    return true;
                }
            }
            catch { return false; }
            finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
        }

        // ---------------- Hız testi ----------------
        public class BenchResult
        {
            public double SeqRead = -1, SeqWrite = -1, RndRead = -1, RndWrite = -1; // MB/s
            public double RndReadIops = -1, RndWriteIops = -1;
            public string Error;
        }

        const int Chunk = 8 * 1024 * 1024;
        const int Threads = 4;

        static IntPtr Alloc(int size, bool random)
        {
            IntPtr p = VirtualAlloc(IntPtr.Zero, (UIntPtr)size, 0x3000, 0x04); // MEM_COMMIT|RESERVE, PAGE_READWRITE
            if (p == IntPtr.Zero) throw new OutOfMemoryException();
            if (random)
            {
                var r = new Random();
                var tmp = new byte[65536];
                for (int o = 0; o < size; o += tmp.Length) { r.NextBytes(tmp); Marshal.Copy(tmp, 0, IntPtr.Add(p, o), Math.Min(tmp.Length, size - o)); }
            }
            return p;
        }

        static void Free(IntPtr p) { if (p != IntPtr.Zero) VirtualFree(p, UIntPtr.Zero, 0x8000); }

        static SafeFileHandle Open(string path, bool create)
        {
            uint flags = FILE_FLAG_NO_BUFFERING | FILE_FLAG_WRITE_THROUGH | (create ? FILE_FLAG_DELETE_ON_CLOSE : 0);
            var h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, 7, IntPtr.Zero, create ? CREATE_ALWAYS : OPEN_EXISTING, flags, IntPtr.Zero);
            if (h.IsInvalid) throw new IOException("Test dosyası açılamadı (hata " + Marshal.GetLastWin32Error() + ").");
            return h;
        }

        /// <summary>Paralel sıralı okuma/yazma (4 iş parçacığı × 8 MB blok). MB/s döndürür.</summary>
        static double Sequential(string path, long size, bool write, Func<bool> cancel)
        {
            long chunks = size / Chunk;
            long next = -1;
            var sw = Stopwatch.StartNew();
            Exception err = null;
            var threads = new List<Thread>();
            for (int t = 0; t < Threads; t++)
            {
                var th = new Thread(() =>
                {
                    IntPtr buf = IntPtr.Zero;
                    try
                    {
                        buf = Alloc(Chunk, write);
                        using (var h = Open(path, false))
                        {
                            while (!cancel())
                            {
                                long i = Interlocked.Increment(ref next);
                                if (i >= chunks) break;
                                long pos;
                                SetFilePointerEx(h, i * Chunk, out pos, 0);
                                uint done;
                                bool ok = write ? WriteFile(h, buf, Chunk, out done, IntPtr.Zero) : ReadFile(h, buf, Chunk, out done, IntPtr.Zero);
                                if (!ok) throw new IOException("G/Ç hatası " + Marshal.GetLastWin32Error());
                            }
                        }
                    }
                    catch (Exception ex) { err = ex; }
                    finally { Free(buf); }
                });
                th.IsBackground = true;
                th.Start();
                threads.Add(th);
            }
            foreach (var th in threads) th.Join();
            sw.Stop();
            if (err != null) throw err;
            return size / 1e6 / sw.Elapsed.TotalSeconds;
        }

        /// <summary>4 KB rastgele erişim, kuyruk derinliği 1 (oyun yükleme / sistem tepkiselliği için en önemli değer).</summary>
        static double Random4K(SafeFileHandle h, long size, bool write, double seconds, out double iops, Func<bool> cancel)
        {
            IntPtr buf = Alloc(4096, write);
            try
            {
                var r = new Random();
                long blocks = size / 4096;
                long ops = 0;
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < seconds && !cancel())
                {
                    long b = (long)(r.NextDouble() * (blocks - 1));
                    long pos;
                    SetFilePointerEx(h, b * 4096, out pos, 0);
                    uint done;
                    bool ok = write ? WriteFile(h, buf, 4096, out done, IntPtr.Zero) : ReadFile(h, buf, 4096, out done, IntPtr.Zero);
                    if (!ok) throw new IOException("G/Ç hatası " + Marshal.GetLastWin32Error());
                    ops++;
                }
                double s = sw.Elapsed.TotalSeconds;
                iops = ops / s;
                return ops * 4096 / 1e6 / s;
            }
            finally { Free(buf); }
        }

        public static BenchResult Bench(string driveRoot, long size, Action<string, BenchResult> progress, Func<bool> cancel)
        {
            var res = new BenchResult();
            string path = Path.Combine(driveRoot, "CoreTune_hiz_testi.tmp");
            try
            {
                var di = new DriveInfo(driveRoot);
                if (di.AvailableFreeSpace < size + 2L * 1024 * 1024 * 1024)
                    throw new IOException("Sürücüde yeterli boş alan yok (" + Gfx.Size(size) + " + 2 GB gerekli).");
                using (var main = Open(path, true))
                {
                    long pos;
                    SetFilePointerEx(main, size, out pos, 0);
                    SetEndOfFile(main);

                    progress("Sıralı yazma testi…", res);
                    res.SeqWrite = Sequential(path, size, true, cancel);
                    if (cancel()) return res;
                    progress("Sıralı okuma testi…", res);
                    Thread.Sleep(500);
                    res.SeqRead = Sequential(path, size, false, cancel);
                    if (cancel()) return res;
                    progress("4K rastgele okuma testi…", res);
                    double iops;
                    res.RndRead = Random4K(main, size, false, 5, out iops, cancel); res.RndReadIops = iops;
                    if (cancel()) return res;
                    progress("4K rastgele yazma testi…", res);
                    res.RndWrite = Random4K(main, size, true, 5, out iops, cancel); res.RndWriteIops = iops;
                }
                progress("Tamamlandı.", res);
            }
            catch (Exception ex) { res.Error = ex.Message; }
            finally { try { if (File.Exists(path)) File.Delete(path); } catch { } }
            return res;
        }
    }
}
