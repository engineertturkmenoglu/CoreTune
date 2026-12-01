using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>
    /// Klavye testi: tam boyutlu ISO (Türkçe Q) düzen. Düşük seviyeli klavye kancası ile Win, PrtSc, Alt gibi
    /// tuşlar da yakalanır; test penceresi öndeyken tuşlar Windows'a iletilmez (Başlat menüsü açılmaz vb.).
    /// Basılan tuş yeşil olur. Aynı anda basılı tuş sayısı (NKRO / ghosting) ve tuş çift basması (chattering) ölçülür.
    /// </summary>
    public class KeyboardTestForm : DarkDialog
    {
        class Key
        {
            public int Code; public string Label; public float X, Y, W = 1, H = 1;
            public bool Tested, Down, Chatter; public int Presses; public long LastUp;
        }

        readonly List<Key> keys = new List<Key>();
        readonly Dictionary<int, Key> map = new Dictionary<int, Key>();
        readonly HashSet<int> held = new HashSet<int>();
        int maxHeld;
        string last = "—";
        readonly Stopwatch sw = Stopwatch.StartNew();
        IntPtr hook = IntPtr.Zero;
        HookProc proc;
        readonly KeyBoard board;
        readonly TextBlock info;

        const int NUMENTER = 0x100D;

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameText(int lParam, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        public KeyboardTestForm() : base("Klavye Testi", 1180, 560)
        {
            BuildLayout();
            board = new KeyBoard(this) { BackColor = Theme.Card };
            info = new TextBlock("") { Font = Theme.Body, Color = Theme.Text };
            var hint = new TextBlock("Klavyedeki tüm tuşlara tek tek basın — çalışan tuşlar yeşile döner. Test penceresi öndeyken tuşlar başka programlara gitmez " +
                "(Win tuşu Başlat'ı açmaz). Turuncu tuş: ‘çift basma’ (chattering) algılandı — tek basışta iki kez algılanıyor, mekanik arıza belirtisi olabilir. " +
                "Aynı anda basılı tuş sayısı, klavyenin kaç tuşu birlikte algılayabildiğini (NKRO) gösterir. Not: Fn tuşu ve bazı medya tuşları Windows'a sinyal göndermez.") { Font = Theme.Small };
            var bReset = new FlatButton("Sıfırla", false, "");
            bReset.Click += (s, e) => { foreach (var k in keys) { k.Tested = false; k.Chatter = false; k.Presses = 0; } maxHeld = 0; last = "—"; Refresh2(); };
            var bClose = new FlatButton("Kapat", true, null) { Width = Theme.S(110) };
            bClose.Click += (s, e) => Close();
            Controls.AddRange(new Control[] { board, info, hint, bReset, bClose });
            int p = Theme.S(20), w = ClientSize.Width - p * 2;
            board.SetBounds(p, Theme.S(14), w, Theme.S(330));
            info.SetBounds(p, board.Bottom + Theme.S(10), w, Theme.S(48));
            int hh = hint.MeasureHeight(w);
            hint.SetBounds(p, info.Bottom + Theme.S(4), w, hh);
            int by = ClientSize.Height - Theme.S(16) - bClose.Height;
            bClose.Location = new Point(ClientSize.Width - p - bClose.Width, by);
            bReset.Location = new Point(bClose.Left - Theme.S(10) - bReset.Width, by);
            KeyPreview = true;
            Refresh2();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            proc = Hook;
            hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); // WH_KEYBOARD_LL
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            base.OnFormClosed(e);
        }

        // ---------------- düzen ----------------
        void K(int code, string label, float x, float y, float w = 1, float h = 1)
        {
            var k = new Key { Code = code, Label = label, X = x, Y = y, W = w, H = h };
            keys.Add(k);
            if (!map.ContainsKey(code)) map[code] = k;
        }

        /// <summary>Yazı tuşları: tarama kodundan geçerli klavye düzenine göre VK ve etiket.</summary>
        void T(uint sc, float x, float y, float w = 1)
        {
            int vk = (int)MapVirtualKey(sc, 3); // MAPVK_VSC_TO_VK_EX
            var sb = new StringBuilder(32);
            GetKeyNameText((int)(sc << 16), sb, 32);
            string lbl = sb.ToString();
            if (lbl.Length > 3) lbl = lbl.Substring(0, 3);
            if (vk == 0) vk = 0x2000 + (int)sc;
            K(vk, lbl.ToUpper(), x, y, w);
        }

        void BuildLayout()
        {
            // F satırı
            K(0x1B, "Esc", 0, 0);
            for (int i = 0; i < 12; i++) K(0x70 + i, "F" + (i + 1), 2 + i + (i >= 4 ? 0.5f : 0) + (i >= 8 ? 0.5f : 0), 0);
            K(0x2C, "PrtSc", 15.25f, 0); K(0x91, "ScrLk", 16.25f, 0); K(0x13, "Pause", 17.25f, 0);
            // Rakam satırı
            T(0x29, 0, 1.25f);
            for (uint s = 0x02; s <= 0x0D; s++) T(s, 1 + (s - 0x02), 1.25f);
            K(0x08, "⌫ Sil", 13, 1.25f, 2);
            // Q satırı
            K(0x09, "Tab", 0, 2.25f, 1.5f);
            for (uint s = 0x10; s <= 0x1B; s++) T(s, 1.5f + (s - 0x10), 2.25f);
            K(0x0D, "Enter", 13.75f, 2.25f, 1.25f, 2);
            // A satırı
            K(0x14, "Caps", 0, 3.25f, 1.75f);
            for (uint s = 0x1E; s <= 0x28; s++) T(s, 1.75f + (s - 0x1E), 3.25f);
            T(0x2B, 12.75f, 3.25f);
            // Z satırı
            K(0xA0, "Shift", 0, 4.25f, 1.25f);
            T(0x56, 1.25f, 4.25f);
            for (uint s = 0x2C; s <= 0x35; s++) T(s, 2.25f + (s - 0x2C), 4.25f);
            K(0xA1, "Shift", 12.25f, 4.25f, 2.75f);
            // Alt satır
            K(0xA2, "Ctrl", 0, 5.25f, 1.25f); K(0x5B, "Win", 1.25f, 5.25f, 1.25f); K(0xA4, "Alt", 2.5f, 5.25f, 1.25f);
            K(0x20, "Boşluk", 3.75f, 5.25f, 6.25f);
            K(0xA5, "AltGr", 10, 5.25f, 1.25f); K(0x5C, "Win", 11.25f, 5.25f, 1.25f); K(0x5D, "Menü", 12.5f, 5.25f, 1.25f); K(0xA3, "Ctrl", 13.75f, 5.25f, 1.25f);
            // Gezinme
            K(0x2D, "Ins", 15.25f, 1.25f); K(0x24, "Home", 16.25f, 1.25f); K(0x21, "PgUp", 17.25f, 1.25f);
            K(0x2E, "Del", 15.25f, 2.25f); K(0x23, "End", 16.25f, 2.25f); K(0x22, "PgDn", 17.25f, 2.25f);
            K(0x26, "↑", 16.25f, 4.25f); K(0x25, "←", 15.25f, 5.25f); K(0x28, "↓", 16.25f, 5.25f); K(0x27, "→", 17.25f, 5.25f);
            // Numpad
            float nx = 18.5f;
            K(0x90, "Num", nx, 1.25f); K(0x6F, "/", nx + 1, 1.25f); K(0x6A, "*", nx + 2, 1.25f); K(0x6D, "-", nx + 3, 1.25f);
            K(0x67, "7", nx, 2.25f); K(0x68, "8", nx + 1, 2.25f); K(0x69, "9", nx + 2, 2.25f); K(0x6B, "+", nx + 3, 2.25f, 1, 2);
            K(0x64, "4", nx, 3.25f); K(0x65, "5", nx + 1, 3.25f); K(0x66, "6", nx + 2, 3.25f);
            K(0x61, "1", nx, 4.25f); K(0x62, "2", nx + 1, 4.25f); K(0x63, "3", nx + 2, 4.25f); K(NUMENTER, "Ent", nx + 3, 4.25f, 1, 2);
            K(0x60, "0", nx, 5.25f, 2); K(0x6E, ",", nx + 2, 5.25f);
        }

        // ---------------- kanca ----------------
        int Normalize(KBDLLHOOKSTRUCT k)
        {
            int vk = (int)k.vkCode;
            bool ext = (k.flags & 1) != 0;
            if (vk == 0x0D && ext) return NUMENTER;
            if (!ext)
            {
                // NumLock kapalıyken numpad tuşları gezinme kodu gönderir
                switch (vk)
                {
                    case 0x2D: return 0x60; case 0x23: return 0x61; case 0x28: return 0x62; case 0x22: return 0x63;
                    case 0x25: return 0x64; case 0x0C: return 0x65; case 0x27: return 0x66; case 0x24: return 0x67;
                    case 0x26: return 0x68; case 0x21: return 0x69; case 0x2E: return 0x6E;
                }
            }
            if (vk == 0x10) return ext ? 0xA1 : 0xA0;
            if (vk == 0x11) return ext ? 0xA3 : 0xA2;
            if (vk == 0x12) return ext ? 0xA5 : 0xA4;
            if (map.ContainsKey(vk)) return vk;
            return 0x2000 + (int)k.scanCode;
        }

        IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                int msg = wParam.ToInt32();
                bool down = msg == 0x100 || msg == 0x104, up = msg == 0x101 || msg == 0x105;
                // AltGr'nin ürettiği sahte sol Ctrl'ü yok say
                bool fakeCtrl = k.vkCode == 0xA2 && (k.scanCode & 0x200) != 0;
                if (!fakeCtrl && (down || up))
                {
                    int c = Normalize(k);
                    Key key;
                    map.TryGetValue(c, out key);
                    if (down && !held.Contains(c))
                    {
                        held.Add(c);
                        maxHeld = Math.Max(maxHeld, held.Count);
                        if (key != null)
                        {
                            if (key.LastUp > 0 && sw.ElapsedMilliseconds - key.LastUp < 35) key.Chatter = true;
                            key.Tested = true; key.Down = true; key.Presses++;
                        }
                        last = (key != null ? key.Label : "?") + "   (VK 0x" + k.vkCode.ToString("X2") + ", tarama 0x" + k.scanCode.ToString("X2") + ((k.flags & 1) != 0 ? " E0" : "") + ")";
                        Refresh2();
                    }
                    else if (up)
                    {
                        held.Remove(c);
                        if (key != null) { key.Down = false; key.LastUp = sw.ElapsedMilliseconds; }
                        Refresh2();
                    }
                }
                // Test penceresi öndeyse tuşu Windows'a iletme (Win, Alt+Tab vb. tetiklenmesin)
                if (GetForegroundWindow() == Handle) return new IntPtr(1);
            }
            return CallNextHookEx(hook, code, wParam, lParam);
        }

        void Refresh2()
        {
            int tested = keys.Count(k => k.Tested), total = keys.Count, chat = keys.Count(k => k.Chatter);
            if (info != null)
            {
                info.Text = "Test edilen: " + tested + " / " + total + "     Aynı anda basılı: " + held.Count + "  (en fazla " + maxHeld + ")" +
                            (chat > 0 ? "     ⚠ Çift basma algılanan tuş: " + chat : "") + "\nSon tuş: " + last;
                info.Color = chat > 0 ? Theme.Warn : Theme.Text;
            }
            if (board != null) board.Invalidate();
        }

        class KeyBoard : Control
        {
            readonly KeyboardTestForm f;
            public KeyBoard(KeyboardTestForm form)
            {
                f = form;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float u = Math.Min(Width / 22.6f, Height / 6.35f);
                float ox = (Width - 22.5f * u) / 2, oy = (Height - 6.25f * u) / 2, gap = Math.Max(2, u * 0.08f);
                using (var f8 = new Font("Segoe UI Semibold", Math.Max(6f, u * 0.2f), GraphicsUnit.Pixel))
                    foreach (var k in f.keys)
                    {
                        var r = new RectangleF(ox + k.X * u + gap / 2, oy + k.Y * u + gap / 2, k.W * u - gap, k.H * u - gap);
                        Color fill = k.Down ? Theme.Accent : k.Chatter ? Theme.Warn : k.Tested ? Color.FromArgb(30, 120, 80) : Theme.Elevated;
                        Gfx.FillRound(g, r, u * 0.12f, fill);
                        using (var path = Gfx.Round(r, u * 0.12f)) using (var pen = new Pen(k.Tested ? Theme.Good : Theme.Border)) g.DrawPath(pen, path);
                        Color tc = k.Down ? Theme.Bg : k.Tested ? Color.White : Theme.TextDim;
                        TextRenderer.DrawText(g, k.Label, f8, Rectangle.Round(r), tc, Gfx.C);
                    }
            }
        }
    }
}
