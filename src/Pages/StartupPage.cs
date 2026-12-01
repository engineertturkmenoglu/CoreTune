using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CoreTune
{
    public class StartupPage : PageBase
    {
        public override string PageTitle { get { return "Başlangıç Uygulamaları"; } }
        public override string PageSubtitle { get { return "Windows ile birlikte açılan programları yönetin — daha hızlı açılış, daha az arka plan yükü"; } }

        class Entry
        {
            public string Name, Command, Source, FilePath;
            public RegistryHive ApprovedHive;
            public string ApprovedPath, ApprovedName;
            public bool Enabled;
        }

        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        Card card;
        ListView lv;
        FlatButton bToggle, bLocation, bRefresh, bTaskMgr;
        TextBlock hint;
        List<Entry> entries = new List<Entry>();

        public StartupPage()
        {
            card = new Card { Title = "Başlangıçta Çalışanlar", Subtitle = "Görev Yöneticisi ile aynı yöntemi kullanır, tamamen geri alınabilir" };
            lv = new DarkListView
            {
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.Body,
                OwnerDraw = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            lv.Columns.Add("Uygulama", 220);
            lv.Columns.Add("Durum", 110);
            lv.Columns.Add("Kaynak", 170);
            lv.Columns.Add("Komut", 500);
            lv.DrawColumnHeader += (s, e) =>
            {
                using (var b = new SolidBrush(Theme.Elevated)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.BodyBold, new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height), Theme.TextDim, Gfx.L);
            };
            lv.DrawItem += (s, e) => { };
            lv.DrawSubItem += (s, e) =>
            {
                bool sel = e.Item.Selected;
                using (var b = new SolidBrush(sel ? Color.FromArgb(0, 70, 95) : (e.ItemIndex % 2 == 0 ? Theme.Card : Color.FromArgb(26, 30, 41))))
                    e.Graphics.FillRectangle(b, e.Bounds);
                var en = e.Item.Tag as Entry;
                Color c = Theme.Text;
                if (e.ColumnIndex == 1 && en != null) c = en.Enabled ? Theme.Good : Theme.TextFaint;
                else if (e.ColumnIndex >= 2) c = Theme.TextDim;
                else if (en != null && !en.Enabled) c = Theme.TextDim;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, e.ColumnIndex == 0 ? Theme.BodyBold : Theme.Body,
                    new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height), c, Gfx.L);
            };
            lv.SelectedIndexChanged += (s, e) => UpdateButtons();
            lv.DoubleClick += (s, e) => ToggleSelected();
            lv.HandleCreated += (s, e) => Native.DarkScroll(lv);
            // Satır yüksekliği için küçük resim listesi hilesi.
            lv.SmallImageList = new ImageList { ImageSize = new Size(1, Theme.S(30)) };

            bToggle = new FlatButton("Devre Dışı Bırak", true, "");
            bToggle.Width = Theme.S(190);
            bLocation = new FlatButton("Dosya Konumunu Aç", false, "");
            bRefresh = new FlatButton("Yenile", false, "");
            bTaskMgr = new FlatButton("Görev Yöneticisi", false, "");
            bToggle.Click += (s, e) => ToggleSelected();
            bLocation.Click += (s, e) => OpenLocation();
            bRefresh.Click += (s, e) => Reload();
            bTaskMgr.Click += (s, e) => Shell.Open("taskmgr.exe", "/0 /startup");
            hint = new TextBlock("İpucu: Antivirüs, ses/dokunmatik yüzey sürücüleri ve bulut eşitleme gibi önemli öğeleri kapatmayın. Oyun başlatıcıları (Steam, Epic, Discord) güvenle kapatılabilir.") { Font = Theme.Small };

            card.Controls.AddRange(new Control[] { lv, bToggle, bLocation, bRefresh, bTaskMgr, hint });
            card.Arrange = () =>
            {
                int p = card.Pad, y = card.HeaderHeight - Theme.S(4), w = card.Width - p * 2;
                int x = p;
                foreach (var b in new[] { bToggle, bLocation, bRefresh, bTaskMgr }) { b.Location = new Point(x, y); x += b.Width + Theme.S(10); }
                y += bToggle.Height + Theme.S(12);
                int hh = hint.MeasureHeight(w);
                lv.SetBounds(p, y, w, card.Height - y - hh - Theme.S(26));
                hint.SetBounds(p, lv.Bottom + Theme.S(10), w, hh);
                if (lv.Columns.Count == 4)
                {
                    lv.Columns[0].Width = Theme.S(220);
                    lv.Columns[1].Width = Theme.S(110);
                    lv.Columns[2].Width = Theme.S(190);
                    int rest = lv.ClientSize.Width - lv.Columns[0].Width - lv.Columns[1].Width - lv.Columns[2].Width;
                    lv.Columns[3].Width = Math.Max(Theme.S(200), rest);
                }
            };
            Controls.Add(card);
        }

        public override void Activated() { Reload(); }

        protected override int Arrange(int width)
        {
            int W = width - M * 2;
            int h = Math.Max(Theme.S(460), ClientSize.Height - Theme.S(14));
            Place(card, M, Theme.S(2), W, h);
            return h - Theme.S(24);
        }

        // ---------- veri ----------
        static bool IsEnabled(RegistryHive hive, string path, string name)
        {
            var v = TweakEngine.Read(hive, path, name) as byte[];
            if (v == null || v.Length == 0) return true;
            return (v[0] & 1) == 0;
        }

        void ReadRun(RegistryHive hive, RegistryView view, string path, string source, string approvedSub)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, view))
                using (var k = b.OpenSubKey(path))
                {
                    if (k == null) return;
                    foreach (var n in k.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(n)) continue;
                        var e = new Entry();
                        e.Name = n;
                        e.Command = (k.GetValue(n) ?? "").ToString();
                        e.Source = source;
                        e.FilePath = ExtractPath(e.Command);
                        e.ApprovedHive = hive;
                        e.ApprovedPath = Approved + approvedSub;
                        e.ApprovedName = n;
                        e.Enabled = IsEnabled(hive, e.ApprovedPath, n);
                        entries.Add(e);
                    }
                }
            }
            catch { }
        }

        void ReadFolder(string dir, RegistryHive hive, string source)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir))
                {
                    string fn = Path.GetFileName(f);
                    if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    var e = new Entry();
                    e.Name = Path.GetFileNameWithoutExtension(f);
                    e.Command = f;
                    e.FilePath = f;
                    e.Source = source;
                    e.ApprovedHive = hive;
                    e.ApprovedPath = Approved + "StartupFolder";
                    e.ApprovedName = fn;
                    e.Enabled = IsEnabled(hive, e.ApprovedPath, fn);
                    entries.Add(e);
                }
            }
            catch { }
        }

        static string ExtractPath(string cmd)
        {
            cmd = Environment.ExpandEnvironmentVariables(cmd ?? "").Trim();
            if (cmd.StartsWith("\""))
            {
                int i = cmd.IndexOf('"', 1);
                if (i > 1) return cmd.Substring(1, i - 1);
            }
            var m = Regex.Match(cmd, @"^(.+?\.(exe|bat|cmd|com|lnk))", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : cmd;
        }

        void Reload()
        {
            entries.Clear();
            const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
            ReadRun(RegistryHive.CurrentUser, RegistryView.Registry64, run, "Kayıt Defteri (Kullanıcı)", "Run");
            ReadRun(RegistryHive.LocalMachine, RegistryView.Registry64, run, "Kayıt Defteri (Tüm kullanıcılar)", "Run");
            ReadRun(RegistryHive.LocalMachine, RegistryView.Registry32, run, "Kayıt Defteri (32-bit)", "Run32");
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "Başlangıç klasörü (Kullanıcı)");
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "Başlangıç klasörü (Ortak)");

            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (var e in entries.OrderByDescending(x => x.Enabled).ThenBy(x => x.Name))
            {
                var it = new ListViewItem(new[] { e.Name, e.Enabled ? "● Etkin" : "○ Devre dışı", e.Source, e.Command });
                it.Tag = e;
                lv.Items.Add(it);
            }
            lv.EndUpdate();
            int on = entries.Count(x => x.Enabled);
            card.Subtitle = entries.Count + " öğe • " + on + " etkin";
            card.Invalidate();
            UpdateButtons();
        }

        Entry Selected { get { return lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as Entry : null; } }

        void UpdateButtons()
        {
            var e = Selected;
            bToggle.Enabled = e != null;
            bLocation.Enabled = e != null;
            if (e != null)
            {
                bToggle.Text = e.Enabled ? "Devre Dışı Bırak" : "Etkinleştir";
                bToggle.Glyph = e.Enabled ? "" : "";
                bToggle.Tint = e.Enabled ? (Color?)Theme.Warn : null;
                bToggle.Invalidate();
            }
        }

        void ToggleSelected()
        {
            var e = Selected;
            if (e == null) return;
            if (e.ApprovedHive == RegistryHive.LocalMachine && !Native.IsAdmin())
            {
                MessageBox.Show("Tüm kullanıcılar için olan öğeleri değiştirmek yönetici izni gerektirir.", "CoreTune");
                return;
            }
            try
            {
                var data = new byte[12];
                if (e.Enabled)
                {
                    data[0] = 3;
                    BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4);
                }
                else data[0] = 2;
                TweakEngine.Write(e.ApprovedHive, e.ApprovedPath, e.ApprovedName, data, RegistryValueKind.Binary);
                Status((e.Enabled ? "Başlangıçtan kaldırıldı: " : "Başlangıca eklendi: ") + e.Name);
                string name = e.Name;
                Reload();
                foreach (ListViewItem it in lv.Items) if (((Entry)it.Tag).Name == name) { it.Selected = true; it.EnsureVisible(); break; }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Değiştirilemedi: " + ex.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void OpenLocation()
        {
            var e = Selected;
            if (e == null) return;
            if (File.Exists(e.FilePath)) Shell.Open("explorer.exe", "/select,\"" + e.FilePath + "\"");
            else MessageBox.Show("Dosya bulunamadı:\n" + e.FilePath, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
