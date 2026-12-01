using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace CoreTune
{
    public class SpeedResult
    {
        public double PingMs = -1, JitterMs = -1, DownMbps = -1, UpMbps = -1, LoadedPingMs = -1;
        public string Isp = "", Colo = "", City = "", Country = "", Error;
        public long BytesUsed;
        public volatile bool Limited; // sunucu HTTP 429 ile sınırladı
    }

    /// <summary>
    /// İnternet hız testi — Cloudflare hız testi altyapısı (speed.cloudflare.com).
    /// Ping: boş istek gidiş-dönüş süresi (sunucu işlem süresi düşülür). İndirme: 6 paralel bağlantı, 10 sn.
    /// Yükleme: 4 paralel bağlantı, 8 sn. İlk 2 sn (TCP hızlanması) hesaba katılmaz.
    /// </summary>
    public static class SpeedTest
    {
        const string Base = "https://speed.cloudflare.com";

        static HttpWebRequest Req(string url, string method)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Method = method;
            r.UserAgent = "CoreTune/" + Program.Version;
            r.Timeout = 15000;
            r.ReadWriteTimeout = 15000;
            r.KeepAlive = true;
            r.AutomaticDecompression = DecompressionMethods.None;
            return r;
        }

        static void Setup()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 32);
            ServicePointManager.Expect100Continue = false;
        }

        static string J(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        static List<double> TcpPings(string host, int n, Func<bool> cancel)
        {
            var list = new List<double>();
            IPAddress ip;
            try { ip = Dns.GetHostAddresses(host).First(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork); }
            catch { return list; }
            for (int i = 0; i < n && !cancel(); i++)
            {
                try
                {
                    using (var c = new System.Net.Sockets.TcpClient(System.Net.Sockets.AddressFamily.InterNetwork))
                    {
                        c.NoDelay = true;
                        var sw = Stopwatch.StartNew();
                        var ar = c.BeginConnect(ip, 443, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(3000)) continue;
                        c.EndConnect(ar);
                        sw.Stop();
                        list.Add(sw.Elapsed.TotalMilliseconds);
                    }
                }
                catch { }
                Thread.Sleep(60);
            }
            return list;
        }

        /// <param name="live">aşama adı, anlık değer (Mbps veya ms), ilerleme 0-1</param>
        public static SpeedResult Run(Action<string, double, double> live, Func<bool> cancel)
        {
            var res = new SpeedResult();
            Setup();
            try
            {
                // Sunucu konumu (yanıt başlıklarından: city, colo, country, asn)
                live("Sunucu bulunuyor…", 0, 0);
                try
                {
                    using (var resp = (HttpWebResponse)Req(Base + "/__down?bytes=0", "GET").GetResponse())
                    {
                        res.City = resp.Headers["city"] ?? ""; res.Colo = resp.Headers["colo"] ?? "";
                        res.Country = resp.Headers["country"] ?? "";
                        string asn = resp.Headers["asn"] ?? "";
                        res.Isp = asn != "" ? "AS" + asn : "";
                    }
                }
                catch (Exception ex) { throw new Exception("Hız testi sunucusuna ulaşılamadı. İnternet bağlantınızı kontrol edin. (" + ex.Message + ")"); }

                // Ping & jitter: TCP bağlantı kurulum süresi (ağ gidiş-dönüş süresine eşittir; HTTP ek yükü içermez)
                var p = TcpPings("speed.cloudflare.com", 12, cancel);
                if (p.Count > 3)
                {
                    var use = p.Skip(1).ToList();
                    var sorted = use.OrderBy(x => x).ToList();
                    res.PingMs = sorted[sorted.Count / 2];
                    double j = 0;
                    for (int i = 1; i < use.Count; i++) j += Math.Abs(use[i] - use[i - 1]);
                    res.JitterMs = j / (use.Count - 1);
                    live("Ping", res.PingMs, 1);
                }
                if (cancel()) return res;

                res.DownMbps = Transfer(false, 6, 8, live, cancel, res);
                if (cancel()) return res;
                res.UpMbps = Transfer(true, 4, 8, live, cancel, res);
                if (res.Limited)
                    res.Error = "Cloudflare hız testi sunucusu bu bağlantı için geçici bir sınır uyguladı (kısa sürede çok sayıda test yapıldı). " +
                                "Gösterilen hız gerçek değerinizden DÜŞÜK olabilir. Lütfen 10-15 dakika sonra tekrar deneyin.";
            }
            catch (Exception ex) { res.Error = ex.Message; }
            return res;
        }

        static double Transfer(bool upload, int threads, double seconds, Action<string, double, double> live, Func<bool> cancel, SpeedResult res)
        {
            long bytes = 0;
            bool stop = false;
            var active = new HttpWebRequest[threads];
            var payload = new byte[64 * 1024];
            new Random().NextBytes(payload);
            const int upSize = 8 * 1024 * 1024;
            var workers = new List<Thread>();
            for (int t = 0; t < threads; t++)
            {
                int idx = t;
                var th = new Thread(() =>
                {
                    var buf = new byte[64 * 1024];
                    while (!stop)
                    {
                        try
                        {
                            if (!upload)
                            {
                                var r = Req(Base + "/__down?bytes=25000000", "GET");
                                active[idx] = r;
                                using (var resp = r.GetResponse())
                                using (var s = resp.GetResponseStream())
                                {
                                    int n;
                                    while (!stop && (n = s.Read(buf, 0, buf.Length)) > 0) Interlocked.Add(ref bytes, n);
                                }
                            }
                            else
                            {
                                var r = Req(Base + "/__up", "POST");
                                active[idx] = r;
                                r.ContentType = "application/octet-stream";
                                r.ContentLength = upSize;
                                r.AllowWriteStreamBuffering = false;
                                using (var s = r.GetRequestStream())
                                {
                                    int sent = 0;
                                    while (!stop && sent < upSize)
                                    {
                                        int n = Math.Min(payload.Length, upSize - sent);
                                        s.Write(payload, 0, n);
                                        sent += n;
                                        Interlocked.Add(ref bytes, n);
                                    }
                                }
                                if (!stop) using (var resp = r.GetResponse()) { }
                            }
                        }
                        catch (WebException we)
                        {
                            var hr = we.Response as HttpWebResponse;
                            if (hr != null && (int)hr.StatusCode == 429) res.Limited = true;
                            if (!stop) Thread.Sleep(200);
                        }
                        catch { if (!stop) Thread.Sleep(200); }
                    }
                });
                th.IsBackground = true;
                th.Start();
                workers.Add(th);
            }

            string phase = upload ? "Yükleme" : "İndirme";
            var sw = Stopwatch.StartNew();
            long warmBytes = -1;
            double warmT = 0;
            var window = new Queue<KeyValuePair<double, long>>();
            while (sw.Elapsed.TotalSeconds < seconds && !cancel())
            {
                Thread.Sleep(200);
                double t = sw.Elapsed.TotalSeconds;
                long b = Interlocked.Read(ref bytes);
                if (warmBytes < 0 && t >= 2.0) { warmBytes = b; warmT = t; }
                window.Enqueue(new KeyValuePair<double, long>(t, b));
                while (window.Count > 2 && t - window.Peek().Key > 1.5) window.Dequeue();
                var first = window.Peek();
                double inst = t - first.Key > 0.1 ? (b - first.Value) * 8 / 1e6 / (t - first.Key) : 0;
                live(phase, inst, Math.Min(1, t / seconds));
            }
            double total = sw.Elapsed.TotalSeconds;
            long endBytes = Interlocked.Read(ref bytes);
            stop = true;
            foreach (var r in active) { try { if (r != null) r.Abort(); } catch { } }
            foreach (var th in workers) th.Join(2000);
            res.BytesUsed += endBytes;
            if (warmBytes < 0 || total - warmT < 1) return endBytes * 8 / 1e6 / Math.Max(0.5, total);
            return (endBytes - warmBytes) * 8 / 1e6 / (total - warmT);
        }
    }
}
