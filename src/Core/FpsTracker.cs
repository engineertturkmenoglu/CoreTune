using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace CoreTune
{
    public class FpsStats
    {
        public int Pid;
        public string Name = "";
        public double Fps, FrameMs, Low1, Avg;
        public bool Valid;
        /// <summary>Karelerin hangi kaynaktan sayıldığı: "DirectX" veya "Vulkan/OpenGL".</summary>
        public string Api = "";
    }

    /// <summary>
    /// Oturum istatistikleri: gösterge açıldığından (veya izlenen oyun değiştiğinden) beri ortalama ve en düşük FPS.
    /// Ortalama = toplam kare / toplam süre (gerçek ortalama). Min = en düşük 1 saniyelik FPS (ilk 3 sn yükleme hariç).
    /// 0,5 sn'den uzun boşluklar (Alt+Tab, yükleme ekranı) ortalamaya katılmaz.
    /// </summary>
    public static class FpsSession
    {
        static int pid;
        static long since;
        static double frames, ms, min = -1, max;
        static DateTime start, last;
        static bool primed;
        static readonly List<float> buf = new List<float>();
        static readonly object sync = new object();

        public static double Avg { get { return ms > 0 ? frames * 1000.0 / ms : -1; } }
        public static double Min { get { return min; } }
        public static double Max { get { return max; } }
        public static TimeSpan Duration { get { return pid > 0 ? DateTime.Now - start : TimeSpan.Zero; } }

        public static void Reset() { lock (sync) pid = -1; }

        public static void Update(int target, double curFps)
        {
            lock (sync)
            {
                if ((DateTime.Now - last).TotalMilliseconds < 400) return;
                last = DateTime.Now;
                if (target != pid)
                {
                    pid = target; since = 0; frames = 0; ms = 0; min = -1; max = 0; start = DateTime.Now; primed = false;
                }
                if (pid <= 0) return;
                buf.Clear();
                FpsTracker.CopyDeltas(pid, ref since, buf);
                if (!primed) { primed = true; return; } // önceki geçmişi sayma
                foreach (var d in buf) if (d > 0 && d < 500) { frames++; ms += d; }
                if ((DateTime.Now - start).TotalSeconds > 3 && curFps > 0)
                {
                    if (min < 0 || curFps < min) min = curFps;
                    if (curFps > max) max = curFps;
                }
            }
        }
    }

    /// <summary>
    /// ETW (Event Tracing for Windows) ile "Present" olaylarını dinleyerek her işlemin kare hızını ölçer
    /// (PresentMon ile aynı temel yöntem, yönetici izni gerekir):
    /// <list type="bullet">
    /// <item>DirectX 9–12: DXGI / Direct3D 9 çalışma zamanının Present olayları.</item>
    /// <item>Vulkan / OpenGL (ve diğer API'ler): bu çalışma zamanları DXGI olayı üretmez; bunun yerine Windows grafik
    /// çekirdeğinin (DxgKrnl) her kare için ürettiği Present / PresentHistory / Flip olayları sayılır.</item>
    /// </list>
    /// Her işlem için kaynaklar ayrı tutulur: DXGI/D3D9 olayı gönderen bir işlemde çekirdek olayları sayılmaz (çift sayım olmaz).
    /// </summary>
    public static class FpsTracker
    {
        const string SessionName = "CoreTune_FPS";
        static Guid DXGI = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static Guid D3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        static Guid DXGKRNL = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        const int DXGI_D1 = unchecked((int)0xCA11C036);
        const int D3D9_D1 = 0x783ACA0A;
        const int DXGK_D1 = unchecked((int)0x802EC45A);
        const ushort DXGI_PRESENT_START = 42;
        const ushort D3D9_PRESENT_START = 1;
        const ulong DXGK_KEYWORD_PRESENT = 0x8000000;

        /// <summary>
        /// DxgKrnl kare olayları, öncelik sırasıyla (Windows 10/11 manifestinden):
        /// 184 Present_Info (uygulama çekirdeğe kare gönderdi), 215 PresentHistoryDetailed_Start, 171 PresentHistory_Start
        /// (pencereli / DWM bileşimi), 168 Flip_Info, 252 FlipMultiPlaneOverlay_Info (tam ekran / bağımsız flip).
        /// Bir işlem için, son 3 sn'de olay gelen ilk kaynak kullanılır; her biri kare başına en fazla bir kez gelir.
        /// </summary>
        static readonly ushort[] KernelIds = { 184, 215, 171, 168, 252 };
        const int Sources = 6; // 0 = DXGI/D3D9 çalışma zamanı, 1.. = KernelIds

        public static volatile bool Running;
        public static string Error;
        public static long EventsSeen;

        static ulong session;
        static Thread thread;
        static EventRecordCallback callback; // GC tarafından toplanmasın diye alan olarak tutulur
        static readonly object sync = new object();
        static readonly Dictionary<int, Proc> procs = new Dictionary<int, Proc>();
        static readonly Dictionary<int, string> names = new Dictionary<int, string>();

        class Proc
        {
            public readonly Frames[] S = new Frames[Sources];
            public long Last;
        }

        // Tanı modu: (sağlayıcı, olay kimliği) histogramı
        public static bool Diagnostics;
        public static readonly Dictionary<string, int> Histogram = new Dictionary<string, int>();

        class Frames
        {
            public readonly long[] T = new long[8192];
            public int Head, Count;
            public long Last;

            public long At(int iFromNewest) { return T[(Head - 1 - iFromNewest + T.Length * 2) % T.Length]; }
        }

        static readonly HashSet<string> Ignore = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "dwm", "explorer", "msedge", "msedgewebview2", "chrome", "firefox", "opera", "brave", "vivaldi",
            "discord", "steamwebhelper", "epicwebhelper", "coretune", "nvidia overlay", "nvcontainer", "searchhost",
            "startmenuexperiencehost", "textinputhost", "shellexperiencehost", "applicationframehost", "systemsettings",
            "widgets", "whatsapp", "whatsapp.root", "spotify", "claude", "obs64", "lockapp", "phoneexperiencehost", "code", "teams", "ms-teams",
            "idle", "system", "csrss", "pid 0", "pid 4"
        };

        // ---------- ETW yapıları ----------
        [StructLayout(LayoutKind.Sequential)]
        struct WNODE_HEADER
        {
            public uint BufferSize, ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset, LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_HEADER
        {
            public ushort Size, FieldTypeFlags;
            public uint Version, ThreadId, ProcessId;
            public long TimeStamp;
            public Guid Guid;
            public ulong ProcessorTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE
        {
            public EVENT_TRACE_HEADER Header;
            public uint InstanceId, ParentInstanceId;
            public Guid ParentGuid;
            public IntPtr MofData;
            public uint MofLength, ClientContext;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize, Version, ProviderVersion, NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution, MaximumFileSize, LogFileMode, BuffersWritten;
            public Guid LogInstanceGuid;
            public IntPtr LoggerName, LogFileName;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 172)] public byte[] TimeZone;
            public long BootTime, PerfFreq, StartTime;
            public uint ReservedFlags, BuffersLost;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct EVENT_TRACE_LOGFILE
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string LogFileName;
            [MarshalAs(UnmanagedType.LPWStr)] public string LoggerName;
            public long CurrentTime;
            public uint BuffersRead;
            public uint ProcessTraceMode;
            public EVENT_TRACE CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public IntPtr BufferCallback;
            public uint BufferSize, Filled, EventsLost;
            public IntPtr EventRecordCallback;
            public uint IsKernelTrace;
            public IntPtr Context;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void EventRecordCallback(IntPtr record);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")]
        static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint controlCode, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr enableParams);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern ulong OpenTrace(ref EVENT_TRACE_LOGFILE logfile);
        [DllImport("advapi32.dll")]
        static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")]
        static extern uint CloseTrace(ulong handle);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        static IntPtr AllocProps()
        {
            int size = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES)) + 1024;
            IntPtr p = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
            var props = new EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = (uint)size;
            props.Wnode.Flags = 0x00020000;      // WNODE_FLAG_TRACED_GUID
            props.Wnode.ClientContext = 1;       // QPC zaman damgaları
            props.BufferSize = 256;              // KB — yüksek FPS'te olay kaybını önlemek için büyük tampon
            props.MinimumBuffers = 16;
            props.MaximumBuffers = 128;
            props.LogFileMode = 0x00000100;      // EVENT_TRACE_REAL_TIME_MODE
            props.FlushTimer = 1;
            props.LoggerNameOffset = (uint)Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            Marshal.StructureToPtr(props, p, false);
            return p;
        }

        static void StopByName()
        {
            IntPtr p = AllocProps();
            try { ControlTrace(0, SessionName, p, 1); } catch { }
            finally { Marshal.FreeHGlobal(p); }
        }

        /// <summary>Kaynakta olay kimliği süzgeci etkin mi (yalnızca Present olayları gelir).</summary>
        public static bool FilteredByEventId;

        /// <summary>
        /// Sağlayıcıyı yalnızca tek bir olay kimliği için etkinleştirir (EVENT_FILTER_TYPE_EVENT_ID, Windows 8.1+).
        /// Böylece her kare için 5-6 yerine 1 olay gelir; tampon taşması ve kaybolan kareler önlenir.
        /// </summary>
        static bool Enable(Guid provider, ushort eventId) { return Enable(provider, new[] { eventId }, ulong.MaxValue); }

        static bool Enable(Guid provider, ushort[] eventIds, ulong matchAny)
        {
            int fsize = 4 + 2 * eventIds.Length;
            IntPtr filter = Marshal.AllocHGlobal(fsize);  // EVENT_FILTER_EVENT_ID
            IntPtr desc = Marshal.AllocHGlobal(16);       // EVENT_FILTER_DESCRIPTOR
            IntPtr prm = Marshal.AllocHGlobal(64);        // ENABLE_TRACE_PARAMETERS
            try
            {
                for (int i = 0; i < 64; i++) Marshal.WriteByte(prm, i, 0);
                Marshal.WriteByte(filter, 0, 1);          // FilterIn = TRUE
                Marshal.WriteByte(filter, 1, 0);
                Marshal.WriteInt16(filter, 2, (short)eventIds.Length); // Count
                for (int i = 0; i < eventIds.Length; i++) Marshal.WriteInt16(filter, 4 + 2 * i, (short)eventIds[i]);
                Marshal.WriteInt64(desc, 0, filter.ToInt64());
                Marshal.WriteInt32(desc, 8, fsize);       // Size
                Marshal.WriteInt32(desc, 12, unchecked((int)0x80000200)); // EVENT_FILTER_TYPE_EVENT_ID
                Marshal.WriteInt32(prm, 0, 2);            // ENABLE_TRACE_PARAMETERS_VERSION_2
                int ptrOff = IntPtr.Size == 8 ? 32 : 28;
                Marshal.WriteIntPtr(prm, ptrOff, desc);   // EnableFilterDesc
                Marshal.WriteInt32(prm, ptrOff + IntPtr.Size, 1); // FilterDescCount
                uint err = EnableTraceEx2(session, ref provider, 1, 5, matchAny, 0, 0, prm);
                if (err == 0) return true;
            }
            catch { }
            finally { Marshal.FreeHGlobal(prm); Marshal.FreeHGlobal(desc); Marshal.FreeHGlobal(filter); }
            // Eski Windows: süzgeçsiz etkinleştir
            EnableTraceEx2(session, ref provider, 1, 5, matchAny, 0, 0, IntPtr.Zero);
            return false;
        }

        /// <summary>ETW oturumunda kaybolan olay ve tampon sayısı (doğruluk denetimi için).</summary>
        public static string LostInfo()
        {
            IntPtr p = AllocProps();
            try
            {
                if (ControlTrace(0, SessionName, p, 0) != 0) return "sorgulanamadı";
                var pr = (EVENT_TRACE_PROPERTIES)Marshal.PtrToStructure(p, typeof(EVENT_TRACE_PROPERTIES));
                return "kayıp olay=" + pr.EventsLost + ", kayıp gerçek zamanlı tampon=" + pr.RealTimeBuffersLost;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        public static bool Start()
        {
            lock (sync)
            {
                if (Running) return true;
                Error = null;
                try
                {
                    StopByName(); // önceki çökmüş oturumdan kalan izi temizle
                    IntPtr p = AllocProps();
                    uint err;
                    try { err = StartTrace(out session, SessionName, p); }
                    finally { Marshal.FreeHGlobal(p); }
                    if (err != 0)
                    {
                        Error = err == 5 ? "FPS ölçümü için yönetici izni gerekiyor." : "ETW oturumu başlatılamadı (kod " + err + ").";
                        return false;
                    }
                    FilteredByEventId = Enable(DXGI, DXGI_PRESENT_START) & Enable(D3D9, D3D9_PRESENT_START)
                                      & Enable(DXGKRNL, KernelIds, DXGK_KEYWORD_PRESENT); // Vulkan / OpenGL
                    procs.Clear();
                    Running = true;
                    thread = new Thread(Consume);
                    thread.IsBackground = true;
                    thread.Name = "FpsTracker";
                    thread.Start();
                    return true;
                }
                catch (Exception ex) { Error = ex.Message; Running = false; return false; }
            }
        }

        public static void Stop()
        {
            if (!Running) return;
            Running = false;
            StopByName(); // ProcessTrace geri döner, iş parçacığı biter
        }

        static void Consume()
        {
            ulong trace = ulong.MaxValue;
            try
            {
                callback = OnEvent;
                var lf = new EVENT_TRACE_LOGFILE();
                lf.LoggerName = SessionName;
                // REAL_TIME | EVENT_RECORD | RAW_TIMESTAMP
                lf.ProcessTraceMode = 0x00000100 | 0x10000000 | 0x00001000;
                lf.EventRecordCallback = Marshal.GetFunctionPointerForDelegate(callback);
                lf.LogfileHeader.TimeZone = new byte[172];
                trace = OpenTrace(ref lf);
                if (trace == ulong.MaxValue || trace == 0x00000000FFFFFFFF)
                {
                    Error = "ETW izi açılamadı (kod " + Marshal.GetLastWin32Error() + ").";
                    Running = false;
                    StopByName();
                    return;
                }
                ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex) { Error = ex.Message; }
            finally
            {
                if (trace != ulong.MaxValue) { try { CloseTrace(trace); } catch { } }
                Running = false;
            }
        }

        static void OnEvent(IntPtr rec)
        {
            try
            {
                int d1 = Marshal.ReadInt32(rec, 24);          // ProviderId.Data1
                ushort id = (ushort)Marshal.ReadInt16(rec, 40); // EventDescriptor.Id
                EventsSeen++;
                if (Diagnostics)
                {
                    string k = (d1 == DXGI_D1 ? "DXGI" : d1 == D3D9_D1 ? "D3D9" : d1 == DXGK_D1 ? "DXGK" : d1.ToString("X8")) + "#" + id;
                    lock (Histogram) { int c; Histogram.TryGetValue(k, out c); Histogram[k] = c + 1; }
                }
                int src;
                if ((d1 == DXGI_D1 && id == DXGI_PRESENT_START) || (d1 == D3D9_D1 && id == D3D9_PRESENT_START)) src = 0;
                else if (d1 == DXGK_D1) { src = Array.IndexOf(KernelIds, id) + 1; if (src <= 0) return; }
                else return;
                int pid = Marshal.ReadInt32(rec, 12);
                if (pid <= 4) return; // Idle / System bağlamında üretilen çekirdek olayları bir uygulamaya ait değil
                long ts = Marshal.ReadInt64(rec, 16);
                lock (sync)
                {
                    Proc p;
                    if (!procs.TryGetValue(pid, out p)) { p = new Proc(); procs[pid] = p; }
                    var f = p.S[src];
                    if (f == null) { f = new Frames(); p.S[src] = f; }
                    f.T[f.Head] = ts;
                    f.Head = (f.Head + 1) % f.T.Length;
                    if (f.Count < f.T.Length) f.Count++;
                    f.Last = ts;
                    p.Last = ts;
                }
            }
            catch { }
        }

        public static string NameOf(int pid)
        {
            lock (names)
            {
                string n;
                if (names.TryGetValue(pid, out n)) return n;
                try { n = Process.GetProcessById(pid).ProcessName; } catch { n = "pid " + pid; }
                names[pid] = n;
                return n;
            }
        }

        static bool Recent(Frames f) { return f != null && Stopwatch.GetTimestamp() - f.Last < Stopwatch.Frequency * 3; }

        /// <summary>
        /// İşlemin kare kaynağı: son 3 sn'de olay gelen en öncelikli kaynak (önce DXGI/D3D9, sonra çekirdek olayları).
        /// Hiçbiri yeni değilse en son olay gelen kaynak döner (ör. oyun simge durumundayken geçmiş korunur).
        /// </summary>
        static Frames Best(Proc p, out int src)
        {
            src = -1;
            if (p == null) return null;
            for (int s = 0; s < Sources; s++) if (Recent(p.S[s])) { src = s; return p.S[s]; }
            Frames best = null;
            for (int s = 0; s < Sources; s++)
                if (p.S[s] != null && (best == null || p.S[s].Last > best.Last)) { best = p.S[s]; src = s; }
            return best;
        }

        static Frames Best(int pid)
        {
            Proc p; int src;
            return procs.TryGetValue(pid, out p) ? Best(p, out src) : null;
        }

        /// <summary>60 sn'dir kare göndermeyen işlemlerin kayıtlarını ve ad önbelleğini temizler (PID yeniden kullanımı için).</summary>
        static void Prune()
        {
            long limit = Stopwatch.GetTimestamp() - Stopwatch.Frequency * 60;
            var old = procs.Where(kv => kv.Value.Last < limit).Select(kv => kv.Key).ToList();
            foreach (var pid in old) procs.Remove(pid);
            if (old.Count > 0) lock (names) foreach (var pid in old) names.Remove(pid);
        }

        static long lastPrune;

        /// <summary>Son 1 saniyedeki kare sayısı (yalnızca son 3 sn içinde kare gönderen işlemler).</summary>
        static int RecentCount(Proc p) { int src; return RecentCount(Best(p, out src)); }

        static int RecentCount(Frames f)
        {
            if (!Recent(f)) return 0;
            long limit = f.Last - Stopwatch.Frequency;
            int n = 0;
            for (int i = 0; i < f.Count; i++) { if (f.At(i) <= limit) break; n++; }
            return n;
        }

        /// <summary>Göstergenin hangi işlemi izleyeceğini seçer.</summary>
        public static int PickTarget(int preferredPid)
        {
            uint fg;
            GetWindowThreadProcessId(GetForegroundWindow(), out fg);
            List<KeyValuePair<int, int>> cands;
            lock (sync)
            {
                long now = Stopwatch.GetTimestamp();
                if (now - lastPrune > Stopwatch.Frequency * 10) { lastPrune = now; Prune(); }
                Proc p;
                if (preferredPid > 0 && procs.TryGetValue(preferredPid, out p) && RecentCount(p) > 0) return preferredPid;
                if (fg != 0 && procs.TryGetValue((int)fg, out p) && RecentCount(p) > 2) return (int)fg;
                cands = procs.Select(kv => new KeyValuePair<int, int>(kv.Key, RecentCount(kv.Value))).Where(x => x.Value > 2).ToList();
            }
            // İşlem adı sorgusu (Process.GetProcessById) kilit dışında yapılır; ETW olay iş parçacığı beklemez.
            int best = 0, bestN = 2;
            foreach (var c in cands)
                if (c.Value > bestN && !Ignore.Contains(NameOf(c.Key))) { best = c.Key; bestN = c.Value; }
            return best > 0 ? best : preferredPid;
        }

        public static FpsStats Stats(int pid)
        {
            var s = new FpsStats { Pid = pid };
            if (pid <= 0) return s;
            s.Name = NameOf(pid);
            long freq = Stopwatch.Frequency;
            var deltas = new List<double>();
            lock (sync)
            {
                Proc p; int src;
                if (!procs.TryGetValue(pid, out p)) return s;
                var f = Best(p, out src);
                if (f == null || f.Count < 2) return s;
                s.Valid = true;
                s.Api = src == 0 ? "DirectX" : "Vulkan/OpenGL";
                if (!Recent(f)) return s; // kare göndermiyor (simge durumunda / yükleme ekranı)
                long newest = f.Last, oneSec = newest - freq, window = newest - freq * 10;
                int inSec = 0; double secSum = 0;
                long prev = newest, oldest = newest;
                for (int i = 1; i < f.Count; i++)
                {
                    long t = f.At(i);
                    if (t <= window || t > prev) break;
                    double d = (prev - t) * 1000.0 / freq;
                    deltas.Add(d);
                    if (prev > oneSec) { inSec++; secSum += d; }
                    prev = t; oldest = t;
                }
                if (deltas.Count == 0) return s;
                s.Fps = inSec > 0 ? 1000.0 / (secSum / inSec) : 0;
                s.FrameMs = inSec > 0 ? secSum / inSec : 0;
                s.Avg = deltas.Count * (double)freq / Math.Max(1, newest - oldest);
            }
            deltas.Sort();
            double p99 = deltas[Math.Min(deltas.Count - 1, (int)(deltas.Count * 0.99))];
            s.Low1 = p99 > 0 ? 1000.0 / p99 : 0;
            return s;
        }

        /// <summary>Oturum kaydı için: verilen zamandan sonraki kare sürelerini (ms) ekler.</summary>
        public static void CopyDeltas(int pid, ref long since, List<float> outMs)
        {
            lock (sync)
            {
                var f = Best(pid);
                if (f == null || f.Count < 2) return;
                int start = 0;
                while (start < f.Count - 1 && f.At(start + 1) > since) start++;
                for (int i = start; i >= 1; i--)
                {
                    long a = f.At(i), b = f.At(i - 1);
                    if (b > a && (since == 0 || a >= since)) outMs.Add((float)((b - a) * 1000.0 / Stopwatch.Frequency));
                }
                since = f.Last;
            }
        }

        /// <summary>Tanı: son saniyede en çok kare gönderen işlemler.</summary>
        public static List<KeyValuePair<string, int>> TopPresenters()
        {
            List<KeyValuePair<int, int>> raw;
            lock (sync) raw = procs.Select(kv => new KeyValuePair<int, int>(kv.Key, RecentCount(kv.Value))).ToList();
            return raw.Select(x => new KeyValuePair<string, int>(NameOf(x.Key) + " (" + x.Key + ")", x.Value)).OrderByDescending(x => x.Value).ToList();
        }

        /// <summary>Tanı: işlem başına her kaynaktan son 1 sn'deki olay sayısı (DXGI/D3D9 ve DxgKrnl olay kimlikleri).</summary>
        public static List<string> SourceBreakdown()
        {
            var rows = new List<KeyValuePair<int, string>>();
            lock (sync)
                foreach (var kv in procs)
                {
                    int src; Best(kv.Value, out src);
                    var parts = new List<string>();
                    for (int s = 0; s < Sources; s++)
                    {
                        int n = RecentCount(kv.Value.S[s]);
                        if (n > 0) parts.Add((s == 0 ? "DX" : "K" + KernelIds[s - 1]) + "=" + n + (s == src ? "*" : ""));
                    }
                    if (parts.Count > 0) rows.Add(new KeyValuePair<int, string>(kv.Key, string.Join(" ", parts.ToArray())));
                }
            return rows.Select(r => NameOf(r.Key) + " (" + r.Key + "): " + r.Value).ToList();
        }
    }
}
