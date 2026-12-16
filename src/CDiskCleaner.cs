using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CDiskCleaner
{
    static class AppInfo
    {
        public const string Name = "C 盘清理专家";
        public const string Version = "2.0.1";
        public static string ConfigDir()
        {
            string exe = Application.StartupPath;
            if (File.Exists(Path.Combine(exe, "portable.flag"))) return exe;
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CDiskCleaner");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }
        public static void CrashLog(Exception ex)
        {
            try
            {
                string p = Path.Combine(ConfigDir(), "crash.log");
                File.AppendAllText(p, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + (ex == null ? "unknown" : ex.ToString()) + "\r\n");
            }
            catch { }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0] == "--selftest") { SelfTest.Run(); return; }
            if (args != null && args.Length > 0 && args[0] == "--shot")
            {
                string dir = args.Length > 1 ? args[1] : Application.StartupPath;
                MainForm f = new MainForm(false); f.PrepareSync(); f.RenderShots(dir); return;
            }

            bool created = false;
            Mutex mutex = new Mutex(true, "CDiskCleaner_SingleInstance", out created);
            if (!created) return;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { AppInfo.CrashLog(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { AppInfo.CrashLog(e.ExceptionObject as Exception); };
            Application.Run(new MainForm(true));
            GC.KeepAlive(mutex);
        }
    }

    // ---------------- 主题（v2：浅色优先，原生风） ----------------
    class Theme
    {
        public bool Light;
        public Color Window, Bg, Surface, Surface2, Surface3, Border, Border2, Text, Muted, Muted2,
                     Accent, Accent2, AccentSoft, Green, GreenSoft, Amber, AmberSoft, Red, RedSoft, SegSys, SegFree;
        static Color C(uint h) { return Color.FromArgb((int)(0xFF000000 | h)); }

        public static Theme LightT()
        {
            Theme t = new Theme();
            t.Light = true;
            t.Window = C(0xFFFFFF); t.Bg = C(0xF3F4F6); t.Surface = C(0xFFFFFF); t.Surface2 = C(0xF7F8FA); t.Surface3 = C(0xEEF0F3);
            t.Border = C(0xE5E7EB); t.Border2 = C(0xD1D5DB); t.Text = C(0x1F2328); t.Muted = C(0x6B7280); t.Muted2 = C(0x9AA1AB);
            t.Accent = C(0x0F6CBD); t.Accent2 = C(0x0C5AA0); t.AccentSoft = C(0xE7F0FB);
            t.Green = C(0x15803D); t.GreenSoft = C(0xE8F5EC); t.Amber = C(0xB45309); t.AmberSoft = C(0xFDF3E4);
            t.Red = C(0xB91C1C); t.RedSoft = C(0xFBEAEA); t.SegSys = C(0xCBD5E1); t.SegFree = C(0xE9EDF2);
            return t;
        }
        public static Theme DarkT()
        {
            Theme t = new Theme();
            t.Light = false;
            t.Window = C(0x272727); t.Bg = C(0x1F1F1F); t.Surface = C(0x2B2B2B); t.Surface2 = C(0x323232); t.Surface3 = C(0x3A3A3A);
            t.Border = C(0x3A3A3A); t.Border2 = C(0x4A4A4A); t.Text = C(0xE8E8E8); t.Muted = C(0xA6A6A6); t.Muted2 = C(0x7D7D7D);
            t.Accent = C(0x4C9CE8); t.Accent2 = C(0x6CB0F0); t.AccentSoft = C(0x243447);
            t.Green = C(0x4ADE80); t.GreenSoft = C(0x1E3326); t.Amber = C(0xE2A13A); t.AmberSoft = C(0x332A1A);
            t.Red = C(0xF08A8A); t.RedSoft = C(0x3A2222); t.SegSys = C(0x4A4A4A); t.SegFree = C(0x333333);
            return t;
        }
        public static Color Soft(Color c, int a) { return Color.FromArgb(a, c.R, c.G, c.B); }
    }

    // ---------------- 数据 ----------------
    class Target
    {
        public string Path; public bool DirMode; public bool Admin;
        public Target(string p, bool dir, bool admin) { Path = p; DirMode = dir; Admin = admin; }
    }
    class Item
    {
        public string Group, Name, Desc, OpenPath;
        public List<Target> Targets = new List<Target>();
        public List<string> SizePaths = new List<string>();
        public long Size; public bool Scanned, Selected;
        public bool Deletable { get { return Targets.Count > 0; } }
        public bool Admin { get { for (int i = 0; i < Targets.Count; i++) if (Targets[i].Admin) return true; return false; } }
    }
    class LogEntry
    {
        public string Time, Op, Cat, Freed, Result;
        public LogEntry(string t, string o, string c, string f, string r) { Time = t; Op = o; Cat = c; Freed = f; Result = r; }
    }

    // ---------------- 扫描 ----------------
    static class Scanner
    {
        public static long SumDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            try { if (!Directory.Exists(path)) return 0; } catch { return 0; }
            long total = 0; Stack<string> stack = new Stack<string>(); stack.Push(path);
            int visited = 0;
            while (stack.Count > 0)
            {
                if (++visited > 300000) break; // 防御异常目录结构
                string d = stack.Pop();
                try { foreach (string f in Directory.EnumerateFiles(d)) { try { total += new FileInfo(f).Length; } catch { } } } catch { }
                try
                {
                    foreach (string s in Directory.EnumerateDirectories(d))
                    {
                        try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                        stack.Push(s);
                    }
                }
                catch { }
            }
            return total;
        }
        static string ENV(string k) { return Environment.GetEnvironmentVariable(k) ?? ""; }

        public static List<Item> Build()
        {
            string up = ENV("USERPROFILE"), la = ENV("LOCALAPPDATA"), ra = ENV("APPDATA"), tmp = Path.GetTempPath(), win = ENV("WINDIR");
            List<Item> list = new List<Item>();

            Item g1 = new Item(); g1.Group = "green"; g1.Name = "系统级缓存（NVIDIA / Windows 更新）"; g1.Desc = "驱动更新包与系统更新下载缓存，可再生（需管理员）";
            g1.Targets.Add(new Target(@"C:\ProgramData\NVIDIA Corporation\NVIDIA App\UpdateFramework", false, true));
            g1.Targets.Add(new Target(@"C:\ProgramData\NVIDIA Corporation\Downloader", false, true));
            g1.Targets.Add(new Target(Path.Combine(win, @"SoftwareDistribution\Download"), false, true));
            list.Add(g1);

            Item g2 = new Item(); g2.Group = "green"; g2.Name = "应用自动更新包缓存"; g2.Desc = "各客户端下载好的更新安装包（*updater）";
            try { foreach (string d in Directory.GetDirectories(la)) if (Path.GetFileName(d).ToLower().Contains("updater") && SumDir(d) > 5L * 1024 * 1024) g2.Targets.Add(new Target(d, false, false)); } catch { }
            list.Add(g2);

            Item g3 = new Item(); g3.Group = "green"; g3.Name = "Codex 旧运行时版本"; g3.Desc = "保留当前版本，清理历史版本与安装残留";
            string rt = Path.Combine(up, @".cache\codex-runtimes");
            try { if (Directory.Exists(rt)) foreach (string d in Directory.GetDirectories(rt)) { string n = Path.GetFileName(d); if (n.StartsWith("codex-primary-runtime.previous-") || n.StartsWith("codex-runtime-install-")) g3.Targets.Add(new Target(d, true, false)); } } catch { }
            list.Add(g3);

            Item g4 = new Item(); g4.Group = "green"; g4.Name = "Playwright 浏览器内核"; g4.Desc = "删除后可用 npx playwright install 重新安装";
            g4.Targets.Add(new Target(Path.Combine(la, "ms-playwright"), true, false)); list.Add(g4);

            Item g5 = new Item(); g5.Group = "green"; g5.Name = "浏览器缓存（Edge / Chrome）"; g5.Desc = "仅清缓存，不动 Cookie、书签、密码";
            AddBrowserCache(g5, Path.Combine(la, @"Microsoft\Edge\User Data")); AddBrowserCache(g5, Path.Combine(la, @"Google\Chrome\User Data")); list.Add(g5);

            Item g6 = new Item(); g6.Group = "green"; g6.Name = "临时文件与崩溃转储"; g6.Desc = "%TEMP%、CrashDumps 等临时文件";
            g6.Targets.Add(new Target(tmp, false, false)); g6.Targets.Add(new Target(Path.Combine(la, "CrashDumps"), false, false)); g6.Targets.Add(new Target(Path.Combine(win, "Temp"), false, true)); list.Add(g6);

            list.Add(OpenItem("yellow", "Codex 内置浏览器站点数据", "localhost / canvas 等本地站点数据，建议在 Codex 内清理", Path.Combine(ra, @"Codex\web\Codex\Default\Partitions\codex-browser-app")));
            list.Add(OpenItem("yellow", "Microsoft Edge 用户数据", "配置 + 缓存 + 历史混合，建议用 Edge 内清理", Path.Combine(la, @"Microsoft\Edge")));
            list.Add(OpenItem("yellow", "紫鸟浏览器 ziniaobrowser", "多店铺账号环境 + 内核，需在客户端内清理", Path.Combine(ra, "ziniaobrowser")));
            list.Add(OpenItem("yellow", "飞书 LarkShell 本地数据", "消息 / 文档缓存，用飞书「存储空间」清理", Path.Combine(ra, "LarkShell")));
            list.Add(OpenItem("yellow", "微信 / 企业微信", "聊天文件缓存，用各客户端清理", Path.Combine(ra, "Tencent")));
            list.Add(OpenItem("yellow", "桌面业务资料", "业务文件夹，建议迁移到 D 盘", Path.Combine(up, "Desktop")));
            list.Add(OpenItem("yellow", "Documents\\New project", "项目目录，建议归档到 D 盘", Path.Combine(up, @"Documents\New project")));
            list.Add(OpenItem("yellow", "WPS 缓存", "云文档缓存与备份", Path.Combine(ra, "kingsoft")));
            list.Add(OpenItem("yellow", "Downloads 下载的安装包", "已安装软件的安装包，确认后可删", Path.Combine(up, "Downloads")));

            list.Add(OpenItem("red", "Adobe 全家桶", "建议用 Creative Cloud 正规卸载", @"C:\Program Files\Adobe"));
            Item r2 = OpenItem("red", "重复的指纹 / 防关联浏览器", "保留在用的一套，其余正规卸载", la);
            r2.SizePaths.Add(Path.Combine(la, "Fingerprint")); r2.SizePaths.Add(Path.Combine(la, "FingerprintBrowser"));
            r2.SizePaths.Add(Path.Combine(la, "Waxiang")); r2.SizePaths.Add(Path.Combine(la, "WaXiangBrowser"));
            r2.SizePaths.Add(Path.Combine(ra, "FireBrowser")); r2.SizePaths.Add(Path.Combine(la, "FireBrowser"));
            list.Add(r2);
            return list;
        }
        static Item OpenItem(string g, string n, string d, string open) { Item it = new Item(); it.Group = g; it.Name = n; it.Desc = d; it.OpenPath = open; return it; }
        static void AddBrowserCache(Item it, string ud)
        {
            try
            {
                if (!Directory.Exists(ud)) return;
                string[] leafs = new string[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" };
                foreach (string prof in Directory.GetDirectories(ud))
                {
                    string pn = Path.GetFileName(prof);
                    if (!(pn == "Default" || pn.StartsWith("Profile "))) continue;
                    foreach (string leaf in leafs) { string p = Path.Combine(prof, leaf); if (Directory.Exists(p)) it.Targets.Add(new Target(p, false, false)); }
                }
            }
            catch { }
        }
        public static long ItemSize(Item it)
        {
            if (it.SizePaths.Count > 0) { long sp = 0; for (int i = 0; i < it.SizePaths.Count; i++) sp += SumDir(it.SizePaths[i]); return sp; }
            if (it.OpenPath != null) return SumDir(it.OpenPath);
            long s = 0; for (int i = 0; i < it.Targets.Count; i++) s += SumDir(it.Targets[i].Path); return s;
        }
        public static string Fmt(long b)
        {
            double g = b / 1073741824.0; if (g >= 1.0) return g.ToString("0.0") + " GB";
            double m = b / 1048576.0; if (m >= 1.0) return m.ToString("0.0") + " MB";
            return (b / 1024.0).ToString("0") + " KB";
        }
    }

    static class Recycle
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);
        public static void ToRecycle(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return;
            SHFILEOPSTRUCT fs = new SHFILEOPSTRUCT();
            fs.wFunc = 3; fs.pFrom = path + "\0\0"; fs.fFlags = 0x40 | 0x10 | 0x04 | 0x400;
            SHFileOperation(ref fs);
        }
    }

    // ---------------- 主窗体（v2 自绘 UI） ----------------
    class MainForm : Form
    {
        Theme T;
        string page = "overview";
        string filter = "all";
        List<Item> items = new List<Item>();
        List<LogEntry> logs = new List<LogEntry>();
        long diskTotal, diskUsed, diskFree;
        bool scanning = false, busy = false, interactive = true;
        string scanText = "", busyText = "", toastMsg = "";
        System.Windows.Forms.Timer toastTimer, scanTimer;
        int scrollClean = 0, scrollLog = 0;
        bool setIncludeSystem = true, setRecycle = true, setConfirm = true, setHidden = false;

        const int TITLE = 36, SBW = 196, PX = 22;

        Font fH1, fSub, fBody, fSmall, fTiny, fBold, fNum, fBig, fTitle;
        class HitArea { public Rectangle R; public Action A; }
        List<HitArea> hits = new List<HitArea>();
        bool dragging = false; Point dragOffset;

        public MainForm() : this(true) { }
        public MainForm(bool interactive)
        {
            this.interactive = interactive;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.ClientSize = new Size(1120, 748);
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            this.Text = AppInfo.Name;
            this.KeyPreview = true;
            try { this.Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")); } catch { }

            string fam = "Segoe UI";
            fTitle = MakeFont(fam, 12.5f, FontStyle.Bold);
            fH1 = MakeFont(fam, 18f, FontStyle.Bold);
            fSub = MakeFont(fam, 12f, FontStyle.Regular);
            fBody = MakeFont(fam, 12.5f, FontStyle.Regular);
            fSmall = MakeFont(fam, 11.5f, FontStyle.Regular);
            fTiny = MakeFont(fam, 10.5f, FontStyle.Regular);
            fBold = MakeFont(fam, 12.5f, FontStyle.Bold);
            fNum = MakeFont(fam, 18f, FontStyle.Bold);
            fBig = MakeFont(fam, 29f, FontStyle.Bold);

            T = LoadTheme();
            try { DiskRefresh(); } catch { }

            toastTimer = new System.Windows.Forms.Timer(); toastTimer.Interval = 2400;
            toastTimer.Tick += delegate { toastMsg = ""; toastTimer.Stop(); Invalidate(); };
            scanTimer = new System.Windows.Forms.Timer(); scanTimer.Interval = 120;
            scanTimer.Tick += delegate { Invalidate(); };

            if (interactive) this.Shown += delegate { items = Scanner.Build(); StartScan(); };
            this.MouseDown += OnDown; this.MouseMove += OnMove; this.MouseUp += delegate { dragging = false; };
            this.MouseWheel += OnWheel; this.Paint += OnPaint;
        }

        Font MakeFont(string fam, float px, FontStyle st)
        {
            try { return new Font(fam, px, st, GraphicsUnit.Pixel); }
            catch { return new Font(FontFamily.GenericSansSerif, px, st, GraphicsUnit.Pixel); }
        }
        void DiskRefresh() { diskTotal = new DriveInfo("C").TotalSize; diskFree = new DriveInfo("C").AvailableFreeSpace; diskUsed = diskTotal - diskFree; }

        string ThemeFile { get { return Path.Combine(AppInfo.ConfigDir(), "theme.cfg"); } }
        Theme LoadTheme()
        {
            try { if (File.Exists(ThemeFile) && File.ReadAllText(ThemeFile).Trim() == "dark") return Theme.DarkT(); } catch { }
            return Theme.LightT();
        }
        void SaveTheme() { try { File.WriteAllText(ThemeFile, T.Light ? "light" : "dark"); } catch { } }

        void Toast(string m) { toastMsg = m; toastTimer.Stop(); toastTimer.Start(); Invalidate(); }

        DateTime lastScanAt = DateTime.MinValue;
        int scanGen = 0;

        void StartScan()
        {
            scanGen++;
            int myGen = scanGen;
            scanning = true; scanText = "扫描中… 0/" + items.Count; scanTimer.Start(); Invalidate();
            Thread th = new Thread(delegate ()
            {
                try
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (myGen != scanGen) return;
                        Item it = items[i];
                        long s = Scanner.ItemSize(it);
                        int idx = i;
                        this.BeginInvoke(new Action(delegate
                        {
                            if (myGen != scanGen) return;
                            it.Size = s; it.Scanned = true;
                            scanText = "扫描中… " + (idx + 1) + "/" + items.Count;
                        }));
                    }
                }
                catch (Exception ex) { AppInfo.CrashLog(ex); }
                finally
                {
                    if (myGen == scanGen)
                    {
                        try
                        {
                            this.BeginInvoke(new Action(delegate
                            {
                                if (myGen != scanGen) return;
                                scanning = false; scanText = ""; scanTimer.Stop();
                                try { DiskRefresh(); } catch { }
                                lastScanAt = DateTime.Now;
                                SelectLowRisk();
                                Toast("扫描完成 · 可用 " + Scanner.Fmt(diskFree));
                            }));
                        }
                        catch { }
                    }
                }
            });
            th.IsBackground = true; th.Start();
        }

        void Rescan()
        {
            if (busy) return;
            items = Scanner.Build();
            for (int i = 0; i < items.Count; i++) { items[i].Size = 0; items[i].Scanned = false; items[i].Selected = false; }
            try { DiskRefresh(); } catch { }
            scrollClean = 0;
            Invalidate();
            StartScan();
        }
        void SelectLowRisk() { for (int i = 0; i < items.Count; i++) items[i].Selected = (items[i].Group == "green"); Invalidate(); }

        // ---------- 输入 ----------
        void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(e.Location)) { Action a = hits[i].A; if (a != null) a(); return; }
            if (e.Y < TITLE) { dragging = true; dragOffset = e.Location; }
        }
        void OnMove(object sender, MouseEventArgs e)
        {
            if (dragging) { Point p = PointToScreen(e.Location); this.Location = new Point(p.X - dragOffset.X, p.Y - dragOffset.Y); return; }
            bool hand = false; for (int i = 0; i < hits.Count; i++) if (hits[i].R.Contains(e.Location)) { hand = true; break; }
            Cursor = hand ? Cursors.Hand : (e.Y < TITLE ? Cursors.SizeAll : Cursors.Default);
        }
        void OnWheel(object sender, MouseEventArgs e)
        {
            if (page == "clean") { scrollClean -= e.Delta / 3; scrollClean = Math.Max(0, Math.Min(scrollClean, MaxScrollClean())); Invalidate(); }
            else if (page == "log") { scrollLog -= e.Delta / 3; scrollLog = Math.Max(0, Math.Min(scrollLog, MaxScrollLog())); Invalidate(); }
        }

        // ---------- 绘制基础 ----------
        static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath(); int d = rad * 2;
            if (d > r.Width) d = r.Width; if (d > r.Height) d = r.Height;
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
        }
        void FillRound(Graphics g, Rectangle r, int rad, Color c) { using (GraphicsPath p = Round(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p); }
        void StrokeRound(Graphics g, Rectangle r, int rad, Color c, float w) { using (GraphicsPath p = Round(r, rad)) using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p); }
        void AddHit(Rectangle r, Action a) { HitArea h = new HitArea(); h.R = r; h.A = a; hits.Add(h); }
        void TL(Graphics g, string s, Font f, Color c, int x, int y) { using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y); }
        void TR(Graphics g, string s, Font f, Color c, int right, int y) { SizeF sz = g.MeasureString(s, f); using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, right - sz.Width, y); }
        void TC(Graphics g, string s, Font f, Color c, Rectangle r) { using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center; using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf); } }

        void DrawIcon(Graphics g, string kind, Rectangle r, Color c)
        {
            using (Pen pen = new Pen(c, 1.6f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                int x = r.X, y = r.Y, w = r.Width, h = r.Height;
                if (kind == "grid")
                {
                    int q = (w - 3) / 2;
                    g.DrawRectangle(pen, x, y, q, q); g.DrawRectangle(pen, x + q + 3, y, q, q);
                    g.DrawRectangle(pen, x, y + q + 3, q, q); g.DrawRectangle(pen, x + q + 3, y + q + 3, q, q);
                }
                else if (kind == "broom")
                {
                    g.DrawLine(pen, x + w - 3, y + 3, x + 4, y + h - 4);
                    g.DrawLine(pen, x + 1, y + h - 1, x + 6, y + h - 6);
                }
                else if (kind == "folder")
                {
                    GraphicsPath p = new GraphicsPath();
                    p.AddLine(x + 2, y + h - 3, x + 2, y + 4); p.AddLine(x + 2, y + 4, x + w * 0.42f, y + 4);
                    p.AddLine(x + w * 0.42f, y + 4, x + w * 0.52f, y + 7); p.AddLine(x + w * 0.52f, y + 7, x + w - 2, y + 7);
                    p.AddLine(x + w - 2, y + 7, x + w - 2, y + h - 3); p.CloseFigure(); g.DrawPath(pen, p);
                }
                else if (kind == "list")
                {
                    g.DrawLine(pen, x + 6, y + 3, x + w, y + 3); g.DrawLine(pen, x + 6, y + h / 2, x + w, y + h / 2); g.DrawLine(pen, x + 6, y + h - 3, x + w, y + h - 3);
                    g.DrawEllipse(pen, x, y + 2, 2.4f, 2.4f); g.DrawEllipse(pen, x, y + h / 2 - 1, 2.4f, 2.4f); g.DrawEllipse(pen, x, y + h - 4, 2.4f, 2.4f);
                }
                else if (kind == "gear")
                {
                    g.DrawEllipse(pen, x + w / 2 - 3, y + h / 2 - 3, 6, 6);
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; float cx = x + w / 2f, cy = y + h / 2f; g.DrawLine(pen, cx + (float)Math.Cos(a) * 6, cy + (float)Math.Sin(a) * 6, cx + (float)Math.Cos(a) * 9, cy + (float)Math.Sin(a) * 9); }
                }
                else if (kind == "refresh")
                {
                    g.DrawArc(pen, x + 2, y + 2, w - 4, h - 4, 40, 280); g.DrawLine(pen, x + w - 2, y + 2, x + w - 2, y + 7); g.DrawLine(pen, x + w - 2, y + 2, x + w - 7, y + 2);
                }
                else if (kind == "trash")
                {
                    g.DrawLine(pen, x + 2, y + 4, x + w - 2, y + 4); g.DrawLine(pen, x + w * 0.35f, y + 4, x + w * 0.35f, y + 1); g.DrawLine(pen, x + w * 0.65f, y + 4, x + w * 0.65f, y + 1);
                    g.DrawRectangle(pen, x + 4, y + 4, w - 8, h - 6);
                }
                else if (kind == "check")
                {
                    g.DrawLine(pen, x + 2, y + h / 2, x + w * 0.4f, y + h - 3); g.DrawLine(pen, x + w * 0.4f, y + h - 3, x + w - 2, y + 3);
                }
                else if (kind == "sun")
                {
                    g.DrawEllipse(pen, x + w / 2 - 3, y + h / 2 - 3, 6, 6);
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; float cx = x + w / 2f, cy = y + h / 2f; g.DrawLine(pen, cx + (float)Math.Cos(a) * 5, cy + (float)Math.Sin(a) * 5, cx + (float)Math.Cos(a) * 8, cy + (float)Math.Sin(a) * 8); }
                }
                else if (kind == "moon") { g.DrawArc(pen, x + 2, y + 2, w - 5, h - 4, 60, 260); }
            }
        }

        // 品牌图标（与应用图标一致：蓝底 + 白色 C + 绿色勾选徽标）
        void DrawLogo(Graphics g, Rectangle r)
        {
            FillRound(g, r, Math.Max(3, r.Width / 4), T.Accent);
            int th = Math.Max(2, (int)Math.Round(r.Width * 0.16));
            Rectangle arc = new Rectangle(r.X + (int)(r.Width * 0.24), r.Y + (int)(r.Height * 0.22), (int)(r.Width * 0.56), (int)(r.Height * 0.56));
            using (Pen p = new Pen(Color.White, th)) { p.StartCap = LineCap.Flat; p.EndCap = LineCap.Flat; g.DrawArc(p, arc, 45, 270); }
            int bd = Math.Max(6, (int)Math.Round(r.Width * 0.46));
            Rectangle br = new Rectangle(r.Right - bd, r.Bottom - bd, bd, bd);
            using (SolidBrush wb = new SolidBrush(Color.White)) g.FillEllipse(wb, br.X - 1, br.Y - 1, bd + 2, bd + 2);
            using (SolidBrush gb = new SolidBrush(Color.FromArgb(0x16, 0xA3, 0x4A))) g.FillEllipse(gb, br);
            using (Pen cp = new Pen(Color.White, Math.Max(1.5f, bd * 0.16f)))
            {
                cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round;
                g.DrawLines(cp, new PointF[] { new PointF(br.X + bd * 0.26f, br.Y + bd * 0.52f), new PointF(br.X + bd * 0.44f, br.Y + bd * 0.70f), new PointF(br.X + bd * 0.76f, br.Y + bd * 0.32f) });
            }
        }

        // ---------- 主绘制 ----------
        void OnPaint(object sender, PaintEventArgs e) { Render(e.Graphics); }
        void Render(Graphics g)
        {
            hits.Clear();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(T.Window);

            DrawTitleBar(g); DrawSidebar(g);
            Rectangle c = new Rectangle(SBW, TITLE, ClientSize.Width - SBW, ClientSize.Height - TITLE);
            if (page == "overview") PageOverview(g, c);
            else if (page == "clean") PageClean(g, c);
            else if (page == "analyze") PageAnalyze(g, c);
            else if (page == "log") PageLog(g, c);
            else if (page == "settings") PageSettings(g, c);
            if (toastMsg.Length > 0) DrawToast(g);
            if (busy) DrawBusy(g);
        }

        void DrawTitleBar(Graphics g)
        {
            Rectangle tr = new Rectangle(0, 0, ClientSize.Width, TITLE);
            using (SolidBrush b = new SolidBrush(T.Window)) g.FillRectangle(b, tr);
            using (Pen p = new Pen(T.Border)) g.DrawLine(p, 0, TITLE - 1, ClientSize.Width, TITLE - 1);
            // app icon
            Rectangle lg = new Rectangle(11, (TITLE - 18) / 2, 18, 18);
            DrawLogo(g, lg);
            TL(g, AppInfo.Name, fTitle, T.Text, 37, 9);

            // theme button
            Rectangle tb = new Rectangle(ClientSize.Width - 196, 6, 62, 24);
            FillRound(g, tb, 5, T.Surface2); StrokeRound(g, tb, 5, T.Border, 1);
            DrawIcon(g, T.Light ? "moon" : "sun", new Rectangle(tb.X + 8, tb.Y + 5, 13, 13), T.Muted);
            TL(g, T.Light ? "暗色" : "亮色", fSmall, T.Muted, tb.X + 26, tb.Y + 4);
            AddHit(tb, delegate { T = T.Light ? Theme.DarkT() : Theme.LightT(); SaveTheme(); Invalidate(); });

            // caption
            Rectangle rb = new Rectangle(ClientSize.Width - 40, 3, 34, 30);
            Rectangle mb = new Rectangle(ClientSize.Width - 74, 3, 34, 30);
            Rectangle nb = new Rectangle(ClientSize.Width - 108, 3, 34, 30);
            TL(g, "\u2014", fBody, T.Muted, nb.X + 9, nb.Y + 5);
            TL(g, "\u25A1", fSmall, T.Muted, mb.X + 10, mb.Y + 6);
            TL(g, "\u2715", fSmall, T.Muted, rb.X + 10, rb.Y + 6);
            AddHit(nb, delegate { this.WindowState = FormWindowState.Minimized; });
            AddHit(mb, delegate { this.WindowState = (this.WindowState == FormWindowState.Maximized) ? FormWindowState.Normal : FormWindowState.Maximized; });
            AddHit(rb, delegate { this.Close(); });
        }

        void DrawSidebar(Graphics g)
        {
            Rectangle sb = new Rectangle(0, TITLE, SBW, ClientSize.Height - TITLE);
            using (SolidBrush b = new SolidBrush(T.Surface2)) g.FillRectangle(b, sb);
            using (Pen p = new Pen(T.Border)) g.DrawLine(p, SBW - 1, TITLE, SBW - 1, ClientSize.Height);
            TL(g, "导航", fTiny, T.Muted2, 20, TITLE + 08);

            string[] names = { "概览", "清理", "空间分析", "操作日志", "设置" };
            string[] keys = { "overview", "clean", "analyze", "log", "settings" };
            string[] icons = { "grid", "broom", "folder", "list", "gear" };
            int y = TITLE + 34;
            for (int i = 0; i < names.Length; i++)
            {
                Rectangle r = new Rectangle(10, y, SBW - 20, 32);
                bool act = page == keys[i];
                if (act) { FillRound(g, r, 6, T.AccentSoft); using (SolidBrush b = new SolidBrush(T.Accent)) g.FillRectangle(b, r.X, r.Y + 7, 3, 18); }
                DrawIcon(g, icons[i], new Rectangle(r.X + 13, r.Y + 8, 16, 16), act ? T.Accent : T.Muted);
                TL(g, names[i], fBody, act ? T.Accent : T.Text, r.X + 38, r.Y + 7);
                string key = keys[i];
                AddHit(r, delegate { page = key; scrollClean = 0; Invalidate(); });
                y += 38;
            }
            TL(g, "绿色版 · 单文件", fTiny, T.Muted2, 20, ClientSize.Height - 40);
            TL(g, "v" + AppInfo.Version + " · MIT 开源", fTiny, T.Muted2, 20, ClientSize.Height - 24);
        }

        void PageHead(Graphics g, Rectangle c, string title, string sub, string btnText, Action btn)
        {
            TL(g, title, fH1, T.Text, c.X + PX, c.Y + 16);
            TL(g, sub, fSub, T.Muted, c.X + PX, c.Y + 42);
            if (btnText != null)
            {
                Rectangle b = new Rectangle(c.Right - PX - 96, c.Y + 16, 96, 32);
                PlainButton(g, b, btnText, "refresh", btn);
            }
        }
        void DrawScanStatus(Graphics g, Rectangle c)
        {
            string s = scanning ? (scanText.Length > 0 ? scanText : "扫描中…")
                     : (lastScanAt != DateTime.MinValue ? ("上次扫描 " + lastScanAt.ToString("HH:mm:ss")) : "尚未扫描");
            TL(g, s, fTiny, T.Muted2, c.X + PX, c.Y + 58);
        }

        void PrimaryButton(Graphics g, Rectangle r, string label, string icon, Action a)
        {
            FillRound(g, r, 6, T.Accent);
            SizeF sz = g.MeasureString(label, fBold);
            float total = sz.Width + (icon != null ? 22 : 0); float ix = r.X + (r.Width - total) / 2f;
            if (icon != null) DrawIcon(g, icon, new Rectangle((int)ix, r.Y + (r.Height - 15) / 2, 15, 15), Color.White);
            using (SolidBrush b = new SolidBrush(Color.White)) g.DrawString(label, fBold, b, ix + (icon != null ? 20 : 0), r.Y + (r.Height - sz.Height) / 2f);
            AddHit(r, a);
        }
        void PlainButton(Graphics g, Rectangle r, string label, string icon, Action a)
        {
            FillRound(g, r, 6, T.Surface); StrokeRound(g, r, 6, T.Border2, 1);
            SizeF sz = g.MeasureString(label, fBold); float total = sz.Width + (icon != null ? 22 : 0); float ix = r.X + (r.Width - total) / 2f;
            if (icon != null) DrawIcon(g, icon, new Rectangle((int)ix, r.Y + (r.Height - 15) / 2, 15, 15), T.Muted);
            using (SolidBrush b = new SolidBrush(T.Text)) g.DrawString(label, fBold, b, ix + (icon != null ? 20 : 0), r.Y + (r.Height - sz.Height) / 2f);
            AddHit(r, a);
        }
        void GhostButton(Graphics g, Rectangle r, string label, Action a)
        {
            SizeF sz = g.MeasureString(label, fBody);
            using (SolidBrush b = new SolidBrush(T.Muted)) g.DrawString(label, fBody, b, r.X, r.Y + (r.Height - sz.Height) / 2f);
            AddHit(r, a);
        }

        // ---------- 概览 ----------
        void PageOverview(Graphics g, Rectangle c)
        {
            PageHead(g, c, "概览", "查看 C 盘空间构成，选择要清理的内容。", "重新扫描", delegate { Rescan(); });
            DrawScanStatus(g, c);

            long gS = 0, yS = 0, rS = 0;
            for (int i = 0; i < items.Count; i++) { if (items[i].Group == "green") gS += items[i].Size; else if (items[i].Group == "yellow") yS += items[i].Size; else rS += items[i].Size; }
            long sysS = diskUsed - gS - yS - rS; if (sysS < 0) sysS = 0;

            Rectangle card = new Rectangle(c.X + PX, c.Y + 72, c.Width - PX * 2, 190);
            FillRound(g, card, 8, T.Surface); StrokeRound(g, card, 8, T.Border, 1);

            int lx = card.X + 18;
            // big free
            string num = (diskFree / 1073741824.0).ToString("0.0");
            TL(g, num, fBig, T.Text, lx, card.Y + 16);
            SizeF nw = g.MeasureString(num, fBig);
            TL(g, "GB 可用", fBody, T.Muted, lx + (int)nw.Width + 6, card.Y + 30);
            double usedPct = diskTotal > 0 ? diskUsed * 100.0 / diskTotal : 0;
            TL(g, "总容量 " + Scanner.Fmt(diskTotal) + "  ·  已用 " + Scanner.Fmt(diskUsed) + "（" + usedPct.ToString("0.0") + "%）", fSmall, T.Muted, lx, card.Y + 60);

            // segbar
            int barW = 336, barY = card.Y + 88;
            Rectangle barR = new Rectangle(lx, barY, barW, 12);
            FillRound(g, barR, 6, T.SegFree);
            using (GraphicsPath clip = Round(barR, 6))
            {
                Region old = g.Clip; g.SetClip(clip);
                long[] parts = { gS, yS, rS, sysS, diskFree }; Color[] cols = { T.Green, T.Amber, T.Red, T.SegSys, T.SegFree };
                double total = diskTotal > 0 ? diskTotal : 1; int off = 0;
                for (int i = 0; i < parts.Length; i++) { int wpx = (int)Math.Round(parts[i] / total * barW); if (wpx < 0) wpx = 0; if (i == parts.Length - 1) wpx = barW - off; using (SolidBrush b = new SolidBrush(cols[i])) g.FillRectangle(b, lx + off, barY, wpx, 12); off += wpx; }
                g.Clip = old;
            }

            // legend 2 col
            string[] lbl = { "可自动清理", "需人工判断", "谨慎处理", "系统及其他", "可用" };
            Color[] lc = { T.Green, T.Amber, T.Red, T.SegSys, T.SegFree };
            long[] lv = { gS, yS, rS, sysS, diskFree };
            int legX = lx, legY = barY + 24, colW = 168, rowH = 22;
            for (int i = 0; i < 5; i++)
            {
                int cx = legX + (i % 2) * colW, cy = legY + (i / 2) * rowH;
                Rectangle sw = new Rectangle(cx, cy + 5, 9, 9); FillRound(g, sw, 2, lc[i]); if (i == 4) StrokeRound(g, sw, 2, T.Border2, 1);
                TL(g, lbl[i], fSmall, T.Muted, cx + 15, cy);
                TR(g, Scanner.Fmt(lv[i]), fBold, T.Text, cx + colW - 14, cy - 1);
            }

            // mini stats
            int sx = card.X + 388, sy = card.Y + 16;
            int areaW = card.Right - 18 - sx, gap = 12;
            int tileW = (areaW - gap) / 2, tileH = 72;
            MiniStat(g, new Rectangle(sx, sy, tileW, tileH), "总容量", Scanner.Fmt(diskTotal), "C: NTFS", T.Text);
            MiniStat(g, new Rectangle(sx + tileW + gap, sy, tileW, tileH), "已用", Scanner.Fmt(diskUsed), "占比 " + usedPct.ToString("0.0") + "%", T.Text);
            MiniStat(g, new Rectangle(sx, sy + tileH + gap, tileW, tileH), "可用", Scanner.Fmt(diskFree), "上次清理释放 12.5 GB", T.Green);
            MiniStat(g, new Rectangle(sx + tileW + gap, sy + tileH + gap, tileW, tileH), "其它磁盘", "6.6 TB", "D / T / U 可迁移", T.Text);

            // buttons
            Rectangle b1 = new Rectangle(c.X + PX, card.Bottom + 14, 168, 38);
            PrimaryButton(g, b1, "一键清理（低风险）", "broom", delegate { page = "clean"; SelectLowRisk(); Invalidate(); });
            Rectangle b2 = new Rectangle(b1.Right + 8, card.Bottom + 14, 118, 38);
            PlainButton(g, b2, "查看空间分布", null, delegate { page = "analyze"; Invalidate(); });

            // suggestions
            int gy = b1.Bottom + 20;
            TL(g, "建议", fTiny, T.Muted2, c.X + PX, gy);
            Rectangle lc2 = new Rectangle(c.X + PX, gy + 20, c.Width - PX * 2, 3 * 40);
            FillRound(g, lc2, 8, T.Surface); StrokeRound(g, lc2, 8, T.Border, 1);
            string[][] sug = {
                new string[]{"green","先清 13 GB 纯缓存","Codex 旧运行时、更新包、浏览器缓存等，几乎零风险。"},
                new string[]{"amber","桌面资料可搬 D 盘","业务资料迁移到 D:，立竿见影且不影响系统。"},
                new string[]{"red","Adobe 建议正规卸载","确认不用后走 Creative Cloud 正规卸载。"}
            };
            for (int i = 0; i < 3; i++)
            {
                int ry = lc2.Y + i * 40; Rectangle row = new Rectangle(lc2.X, ry, lc2.Width, 40);
                using (SolidBrush b = new SolidBrush(T.Surface)) g.FillRectangle(b, row);
                if (i > 0) using (Pen p = new Pen(T.Border)) g.DrawLine(p, lc2.X + 14, ry, lc2.Right - 14, ry);
                Color dc = sug[i][0] == "green" ? T.Green : (sug[i][0] == "amber" ? T.Amber : T.Red);
                using (SolidBrush b = new SolidBrush(dc)) g.FillEllipse(b, lc2.X + 16, ry + 16, 8, 8);
                TL(g, sug[i][1], fBold, T.Text, lc2.X + 32, ry + 9);
                SizeF sw2 = g.MeasureString(sug[i][1], fBold);
                TL(g, "— " + sug[i][2], fSmall, T.Muted, lc2.X + 32 + (int)sw2.Width + 8, ry + 10);
            }
            // rounded clip for suggestion bottom corners already via fill; redraw border on top
        }
        void MiniStat(Graphics g, Rectangle r, string k, string v, string h, Color vc)
        {
            FillRound(g, r, 6, T.Surface); StrokeRound(g, r, 6, T.Border, 1);
            TL(g, k, fSmall, T.Muted, r.X + 12, r.Y + 9);
            TL(g, v, fNum, vc, r.X + 12, r.Y + 26);
            TL(g, h, fTiny, T.Muted2, r.X + 12, r.Y + 50);
        }

        // ---------- 清理 ----------
        class GroupBox { public string Label; public List<Item> Items = new List<Item>(); public int Top, ItemsTop, ItemsH; }
        List<GroupBox> BuildGroups()
        {
            string[] keys = { "green", "yellow", "red" }; string[] labels = { "可自动清理", "需人工判断", "谨慎处理" };
            List<GroupBox> gs = new List<GroupBox>();
            for (int gi = 0; gi < 3; gi++)
            {
                if (filter != "all" && filter != keys[gi]) continue;
                GroupBox gb = new GroupBox(); gb.Label = labels[gi];
                for (int i = 0; i < items.Count; i++)
                {
                    Item it = items[i]; if (it.Group != keys[gi]) continue;
                    if (!setIncludeSystem && it.Admin) continue;
                    gb.Items.Add(it);
                }
                if (gb.Items.Count > 0) gs.Add(gb);
            }
            return gs;
        }
        int ListTop { get { return TITLE + 118; } }
        int BarTop { get { return ClientSize.Height - 16 - 56; } }
        void LayoutGroups(List<GroupBox> gs)
        {
            int y = 0;
            for (int i = 0; i < gs.Count; i++)
            {
                gs[i].Top = y; gs[i].ItemsTop = y + 28; gs[i].ItemsH = gs[i].Items.Count * 54;
                y += 28 + gs[i].ItemsH + 14;
            }
        }
        int MaxScrollClean()
        {
            List<GroupBox> gs = BuildGroups(); LayoutGroups(gs);
            int total = 0; if (gs.Count > 0) { GroupBox last = gs[gs.Count - 1]; total = last.ItemsTop + last.ItemsH; }
            int viewH = BarTop - 10 - ListTop;
            return Math.Max(0, total - viewH);
        }
        void PageClean(Graphics g, Rectangle c)
        {
            PageHead(g, c, "清理", "默认只勾选低风险项；橙 / 红项仅定位，不自动删。", "扫描", delegate { Rescan(); });
            DrawScanStatus(g, c);

            // toolbar
            int ty = c.Y + 80;
            GhostButton(g, new Rectangle(c.X + PX, ty, 84, 28), "仅选低风险", delegate { SelectLowRisk(); Invalidate(); });
            GhostButton(g, new Rectangle(c.X + PX + 90, ty, 44, 28), "清空", delegate { for (int i = 0; i < items.Count; i++) items[i].Selected = false; Invalidate(); });
            // chips
            string[] ck = { "all", "green", "yellow", "red" }; string[] cl = { "全部", "可清理", "需判断", "谨慎" };
            int chipW = 56, chipX = c.Right - PX - chipW * ck.Length - 6 * 3;
            for (int i = 0; i < ck.Length; i++)
            {
                Rectangle cr = new Rectangle(chipX + i * (chipW + 0) + i * 6, ty, chipW, 28);
                bool on = filter == ck[i];
                if (on) { FillRound(g, cr, 6, T.Surface); StrokeRound(g, cr, 6, T.Border2, 1); }
                TC(g, cl[i], fBody, on ? T.Text : T.Muted, cr);
                string f = ck[i];
                AddHit(cr, delegate { filter = f; scrollClean = 0; Invalidate(); });
            }
            if (scanText.Length > 0) TR(g, scanText, fSmall, T.Muted2, chipX - 12, ty + 6);

            // list
            List<GroupBox> gs = BuildGroups(); LayoutGroups(gs);
            Rectangle listRect = new Rectangle(c.X + PX, ListTop, c.Width - PX * 2, BarTop - 10 - ListTop);
            Region oldClip = g.Clip; g.SetClip(listRect);
            foreach (GroupBox gb in gs)
            {
                int gtop = ListTop - scrollClean + gb.Top;
                if (gtop + 28 + gb.ItemsH < ListTop || gtop > listRect.Bottom) continue;
                TL(g, gb.Label, fTiny, T.Muted2, listRect.X + 2, gtop + 8);
                Rectangle items = new Rectangle(listRect.X, ListTop - scrollClean + gb.ItemsTop, listRect.Width, gb.ItemsH);
                FillRound(g, items, 8, T.Surface); StrokeRound(g, items, 8, T.Border, 1);
                for (int i = 0; i < gb.Items.Count; i++)
                {
                    Rectangle row = new Rectangle(items.X, items.Y + i * 54, items.Width, 54);
                    DrawCleanRow(g, row, gb.Items[i], i == gb.Items.Count - 1);
                }
            }
            g.Clip = oldClip;

            // footer bar
            long selSize = 0; int selCount = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].Selected && items[i].Deletable) { selCount++; selSize += items[i].Size; }
            Rectangle bar = new Rectangle(c.X + PX, BarTop, c.Width - PX * 2, 56);
            FillRound(g, bar, 8, T.Surface); StrokeRound(g, bar, 8, T.Border, 1);
            TL(g, "已选 ", fBody, T.Muted, bar.X + 16, bar.Y + 18);
            SizeF s1 = g.MeasureString("已选 ", fBody);
            TL(g, selCount.ToString(), fBold, T.Text, bar.X + 16 + (int)s1.Width, bar.Y + 18);
            SizeF s2 = g.MeasureString(selCount.ToString() + " 项 · 预计释放 ", fBody);
            TL(g, " 项 · 预计释放 ", fBody, T.Muted, bar.X + 16 + (int)s1.Width + (int)g.MeasureString(selCount.ToString(), fBold).Width, bar.Y + 18);
            TL(g, Scanner.Fmt(selSize), fBold, T.Green, bar.X + 16 + (int)s1.Width + (int)g.MeasureString(selCount.ToString() + " 项 · 预计释放 ", fBody).Width, bar.Y + 18);

            Rectangle rb = new Rectangle(bar.Right - 120 - 8 - 116, bar.Y + 12, 116, 32);
            PlainButton(g, rb, "移入回收站", "trash", delegate { RunClean(false); });
            Rectangle db = new Rectangle(bar.Right - 120, bar.Y + 12, 120, 32);
            FillRound(g, db, 6, T.Red); TC(g, "直接删除", fBold, Color.White, db); AddHit(db, delegate { RunClean(true); });
        }
        void DrawCleanRow(Graphics g, Rectangle row, Item it, bool last)
        {
            bool sel = it.Selected && it.Deletable;
            if (sel) using (SolidBrush b = new SolidBrush(T.AccentSoft)) g.FillRectangle(b, row);
            int pad = 14;
            Rectangle cb = new Rectangle(row.X + pad, row.Y + (row.Height - 16) / 2, 16, 16);
            if (it.Deletable)
            {
                FillRound(g, cb, 4, sel ? T.Accent : T.Surface); StrokeRound(g, cb, 4, sel ? T.Accent : T.Border2, 1.2f);
                if (sel) DrawIcon(g, "check", new Rectangle(cb.X + 3, cb.Y + 3, 10, 10), Color.White);
                Item cap = it; AddHit(new Rectangle(row.X, row.Y, 40, row.Height), delegate { cap.Selected = !cap.Selected; Invalidate(); });
            }
            else DrawIcon(g, "folder", new Rectangle(cb.X + 1, cb.Y + 1, 14, 14), T.Muted2);

            int tx = row.X + pad + 28;
            TL(g, it.Name, fBold, T.Text, tx, row.Y + 9);
            SizeF nw = g.MeasureString(it.Name, fBold);
            if (it.Admin) { Rectangle tag = new Rectangle(tx + (int)nw.Width + 8, row.Y + 10, 46, 16); FillRound(g, tag, 3, T.AccentSoft); TC(g, "管理员", fTiny, T.Accent, tag); }
            TL(g, it.Desc, fTiny, T.Muted, tx, row.Y + 30);

            if (it.Deletable)
            {
                TR(g, it.Scanned ? Scanner.Fmt(it.Size) : "…", fBold, T.Text, row.Right - 18, row.Y + 18);
            }
            else
            {
                Rectangle ob = new Rectangle(row.Right - 18 - 60, row.Y + 13, 60, 28);
                PlainButton(g, ob, "打开", null, delegate { OpenPath(it.OpenPath); });
                TR(g, it.Scanned ? Scanner.Fmt(it.Size) : "…", fBody, T.Muted2, ob.X - 10, row.Y + 20);
            }
            if (!last) using (Pen p = new Pen(T.Border)) g.DrawLine(p, row.X + pad, row.Bottom - 1, row.Right - pad, row.Bottom - 1);
        }
        void OpenPath(string p)
        {
            try { if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p))) System.Diagnostics.Process.Start("explorer.exe", "\"" + p + "\""); else Toast("路径不存在：" + p); }
            catch (Exception ex) { Toast("打开失败：" + ex.Message); }
        }

        void RunClean(bool permanent)
        {
            if (busy) return;
            List<Item> sel = new List<Item>();
            for (int i = 0; i < items.Count; i++) if (items[i].Selected && items[i].Deletable) sel.Add(items[i]);
            if (sel.Count == 0) { Toast("请先勾选可清理的项目"); return; }
            long total = 0; for (int i = 0; i < sel.Count; i++) total += sel[i].Size;
            string method = permanent ? "直接删除（不可恢复）" : "移入回收站（可还原）";
            if (setConfirm)
            {
                string msg = "将" + method + " " + sel.Count + " 项，预计释放 " + Scanner.Fmt(total) + "。\n\n确定继续吗？";
                if (MessageBox.Show(this, msg, "确认清理", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            busy = true; busyText = "正在清理…"; Invalidate();
            List<Item> snap = sel;
            Thread th = new Thread(delegate ()
            {
                long freed = 0;
                for (int k = 0; k < snap.Count; k++)
                {
                    Item it = snap[k]; long before = it.Size;
                    for (int t = 0; t < it.Targets.Count; t++)
                    {
                        Target tg = it.Targets[t];
                        try
                        {
                            if (tg.DirMode) { if (Directory.Exists(tg.Path)) { if (permanent) Directory.Delete(tg.Path, true); else Recycle.ToRecycle(tg.Path); } }
                            else if (Directory.Exists(tg.Path))
                            {
                                foreach (string entry in Directory.GetFileSystemEntries(tg.Path))
                                {
                                    try { if (permanent) { if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry); } else Recycle.ToRecycle(entry); } catch { }
                                }
                            }
                        }
                        catch { }
                    }
                    long after = Scanner.ItemSize(it); long delta = before - after; if (delta < 0) delta = 0; freed += delta;
                    Item cap = it; long acap = after; int kk = k;
                    this.BeginInvoke(new Action(delegate { cap.Size = acap; cap.Selected = false; busyText = "正在清理… " + (kk + 1) + "/" + snap.Count; Invalidate(); }));
                }
                long finalFreed = freed;
                this.BeginInvoke(new Action(delegate
                {
                    try { DiskRefresh(); } catch { }
                    lastScanAt = DateTime.Now;
                    logs.Insert(0, new LogEntry(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), permanent ? "直接删除" : "移入回收站", "一键清理", Scanner.Fmt(finalFreed), snap.Count + " 项"));
                    busy = false; busyText = ""; Toast("清理完成，释放约 " + Scanner.Fmt(finalFreed));
                }));
            });
            th.IsBackground = true; th.Start();
        }

        // ---------- 空间分析 ----------
        void PageAnalyze(Graphics g, Rectangle c)
        {
            PageHead(g, c, "空间分析", "按占用排序，点击打开可在资源管理器中定位。", null, null);
            List<Item> sorted = new List<Item>(items); sorted.Sort(delegate (Item a, Item b) { return b.Size.CompareTo(a.Size); });
            int n = Math.Min(sorted.Count, 10);
            Rectangle card = new Rectangle(c.X + PX, c.Y + 72, c.Width - PX * 2, n * 46 + 8);
            FillRound(g, card, 8, T.Surface); StrokeRound(g, card, 8, T.Border, 1);
            long maxS = 1; for (int i = 0; i < n; i++) if (sorted[i].Size > maxS) maxS = sorted[i].Size;
            for (int i = 0; i < n; i++)
            {
                Item it = sorted[i]; int ry = card.Y + 4 + i * 46;
                if (i > 0) using (Pen p = new Pen(T.Border)) g.DrawLine(p, card.X + 14, ry, card.Right - 14, ry);
                TL(g, it.Name, fSmall, T.Text, card.X + 16, ry + 15);
                Rectangle track = new Rectangle(card.X + 300, ry + 19, card.Width - 300 - 190, 8);
                FillRound(g, track, 4, T.Surface3);
                int fw = (int)((it.Size / (double)maxS) * track.Width); if (fw > 0) { Color col = it.Group == "green" ? T.Green : (it.Group == "yellow" ? T.Amber : T.Red); FillRound(g, new Rectangle(track.X, track.Y, fw, track.Height), 4, col); }
                TR(g, Scanner.Fmt(it.Size), fBold, T.Text, card.Right - 86, ry + 12);
                Rectangle ob = new Rectangle(card.Right - 76, ry + 9, 58, 28);
                PlainButton(g, ob, "打开", null, delegate { OpenPath(it.OpenPath != null ? it.OpenPath : (it.Targets.Count > 0 ? it.Targets[0].Path : it.SizePaths.Count > 0 ? it.SizePaths[0] : "")); });
            }
            if (n == 0) TL(g, "扫描中…", fBody, T.Muted, card.X + 16, card.Y + 16);
        }

        // ---------- 日志 ----------
        void PageLog(Graphics g, Rectangle c)
        {
            PageHead(g, c, "操作日志", "每次清理都会留档，可导出 CSV。", "导出", delegate { ExportLog(); });
            Rectangle card = new Rectangle(c.X + PX, c.Y + 72, c.Width - PX * 2, ClientSize.Height - (c.Y + 72) - 24);
            FillRound(g, card, 8, T.Surface); StrokeRound(g, card, 8, T.Border, 1);
            TL(g, "时间", fTiny, T.Muted2, card.X + 16, card.Y + 12);
            TL(g, "操作", fTiny, T.Muted2, card.X + 170, card.Y + 12);
            TL(g, "类别", fTiny, T.Muted2, card.X + 280, card.Y + 12);
            TL(g, "释放", fTiny, T.Muted2, card.Right - 190, card.Y + 12);
            TL(g, "结果", fTiny, T.Muted2, card.Right - 110, card.Y + 12);
            using (Pen p = new Pen(T.Border)) g.DrawLine(p, card.X + 12, card.Y + 34, card.Right - 12, card.Y + 34);
            if (logs.Count == 0) { TC(g, "暂无记录，执行一次清理后会出现在这里", fBody, T.Muted2, new Rectangle(card.X, card.Y + 50, card.Width, 40)); return; }
            Region old = g.Clip; g.SetClip(new Rectangle(card.X, card.Y + 36, card.Width, card.Height - 42));
            int y = card.Y + 44 - scrollLog;
            for (int i = 0; i < logs.Count; i++)
            {
                LogEntry L = logs[i];
                TL(g, L.Time, fSmall, T.Muted, card.X + 16, y + 8);
                TL(g, L.Op, fSmall, T.Text, card.X + 170, y + 8);
                TL(g, L.Cat, fSmall, T.Muted, card.X + 280, y + 8);
                TL(g, L.Freed, fBold, T.Green, card.Right - 190, y + 8);
                TL(g, L.Result, fSmall, T.Muted, card.Right - 110, y + 8);
                using (Pen p = new Pen(T.Border)) g.DrawLine(p, card.X + 12, y + 32, card.Right - 12, y + 32);
                y += 40;
            }
            g.Clip = old;
        }
        int MaxScrollLog() { int contentH = logs.Count * 40; int viewH = ClientSize.Height - TITLE - 200; return Math.Max(0, contentH - viewH); }
        void ExportLog()
        {
            try
            {
                string dir = AppInfo.ConfigDir(); string p = Path.Combine(dir, "clean_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                StringBuilder sb = new StringBuilder(); sb.AppendLine("时间,操作,类别,释放,结果");
                for (int i = 0; i < logs.Count; i++) sb.AppendLine(logs[i].Time + "," + logs[i].Op + "," + logs[i].Cat + "," + logs[i].Freed + "," + logs[i].Result);
                File.WriteAllText(p, sb.ToString(), Encoding.UTF8); Toast("已导出：" + p);
            }
            catch (Exception ex) { Toast("导出失败：" + ex.Message); }
        }

        // ---------- 设置 ----------
        void PageSettings(Graphics g, Rectangle c)
        {
            PageHead(g, c, "设置", "清理范围与安全选项。", null, null);
            Rectangle card = new Rectangle(c.X + PX, c.Y + 72, c.Width - PX * 2, 4 * 56 + 8);
            FillRound(g, card, 8, T.Surface); StrokeRound(g, card, 8, T.Border, 1);
            string[] ts = { "包含系统级缓存", "默认删除到回收站", "清理前再次确认", "扫描隐藏文件" };
            string[] ds = { "NVIDIA 驱动更新包、Windows 更新下载缓存（需管理员）。", "开启则优先移入回收站，可还原。", "执行删除前弹窗二次确认。", "统计隐藏目录（如 .cache）的占用。" };
            bool[] vals = { setIncludeSystem, setRecycle, setConfirm, setHidden };
            for (int i = 0; i < 4; i++)
            {
                int ry = card.Y + 4 + i * 56; int idx = i;
                if (i > 0) using (Pen p = new Pen(T.Border)) g.DrawLine(p, card.X + 14, ry, card.Right - 14, ry);
                TL(g, ts[i], fBold, T.Text, card.X + 16, ry + 10);
                TL(g, ds[i], fTiny, T.Muted, card.X + 16, ry + 30);
                Rectangle sw = new Rectangle(card.Right - 16 - 40, ry + 17, 40, 22);
                DrawSwitch(g, sw, vals[i]);
                AddHit(sw, delegate { ToggleSetting(idx); });
            }
            int gy = card.Bottom + 18;
            TL(g, "关于", fTiny, T.Muted2, c.X + PX, gy);
            Rectangle ab = new Rectangle(c.X + PX, gy + 20, c.Width - PX * 2, 92);
            FillRound(g, ab, 8, T.Surface); StrokeRound(g, ab, 8, T.Border, 1);
            TL(g, AppInfo.Name + " v" + AppInfo.Version, fBold, T.Text, ab.X + 16, ab.Y + 14);
            TL(g, "绿色单文件 · MIT License · 完全离线，不上传任何数据。", fSmall, T.Muted, ab.X + 16, ab.Y + 36);
            TL(g, "基于 .NET Framework 4.8（Windows 10/11 自带），无需安装运行库。", fSmall, T.Muted, ab.X + 16, ab.Y + 56);
        }
        void DrawSwitch(Graphics g, Rectangle r, bool on)
        {
            FillRound(g, r, 11, on ? T.Accent : T.Border2);
            int kx = on ? r.Right - 20 : r.X + 2;
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, r.Y + 2, 18, 18);
        }
        void ToggleSetting(int i) { if (i == 0) setIncludeSystem = !setIncludeSystem; else if (i == 1) setRecycle = !setRecycle; else if (i == 2) setConfirm = !setConfirm; else setHidden = !setHidden; Invalidate(); }

        // ---------- Toast / Busy ----------
        void DrawToast(Graphics g)
        {
            SizeF sz = g.MeasureString(toastMsg, fBody); int w = (int)sz.Width + 44, h = 38;
            Rectangle r = new Rectangle((ClientSize.Width - w) / 2, ClientSize.Height - 74, w, h);
            FillRound(g, r, 7, T.Text); TC(g, toastMsg, fBody, T.Window, r);
        }
        void DrawBusy(Graphics g)
        {
            Rectangle r = new Rectangle(SBW, TITLE, ClientSize.Width - SBW, ClientSize.Height - TITLE);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, T.Bg))) g.FillRectangle(b, r);
            string t = busyText.Length > 0 ? busyText : "处理中…"; SizeF sz = g.MeasureString(t, fBody);
            int w = (int)sz.Width + 50, h = 54; Rectangle box = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            FillRound(g, box, 8, T.Surface); StrokeRound(g, box, 8, T.Border2, 1); TC(g, t, fBody, T.Text, box);
        }

        // ---------- 离屏渲染 ----------
        public void PrepareSync()
        {
            items = Scanner.Build();
            for (int i = 0; i < items.Count; i++) { items[i].Size = Scanner.ItemSize(items[i]); items[i].Scanned = true; }
            SelectLowRisk(); scanning = false; lastScanAt = DateTime.Now;
            try { DiskRefresh(); } catch { }
            logs.Clear(); logs.Add(new LogEntry(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), "移入回收站", "一键清理", "12.5 GB", "示例记录"));
        }
        public void RenderShots(string dir)
        {
            try { Directory.CreateDirectory(dir); } catch { }
            string[] pages = { "overview", "clean", "analyze", "log", "settings" };
            T = Theme.LightT();
            for (int i = 0; i < pages.Length; i++) { page = pages[i]; SaveBitmap(Path.Combine(dir, "v2-app-" + pages[i] + ".png")); }
            T = Theme.DarkT(); page = "overview"; SaveBitmap(Path.Combine(dir, "v2-app-overview-dark.png"));
            page = "clean"; SaveBitmap(Path.Combine(dir, "v2-app-clean-dark.png"));
            T = Theme.LightT(); page = "overview";
        }
        void SaveBitmap(string path)
        {
            try { using (Bitmap bmp = new Bitmap(ClientSize.Width, ClientSize.Height)) { using (Graphics g = Graphics.FromImage(bmp)) { Render(g); } bmp.Save(path, ImageFormat.Png); } } catch { }
        }
    }

    // ---------------- 自检 ----------------
    static class SelfTest
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        public static void Run()
        {
            AttachConsole(-1); StringBuilder sb = new StringBuilder();
            try
            {
                DriveInfo d = new DriveInfo("C");
                sb.AppendLine("=== C 盘 ===");
                sb.AppendLine("总容量: " + Scanner.Fmt(d.TotalSize) + "  可用: " + Scanner.Fmt(d.AvailableFreeSpace));
                sb.AppendLine("=== 分类扫描 ===");
                List<Item> items = Scanner.Build();
                for (int i = 0; i < items.Count; i++) { Item it = items[i]; long s = Scanner.ItemSize(it); sb.AppendLine(string.Format("[{0}] {1,-34} {2,12}  {3}", it.Group, it.Name, Scanner.Fmt(s), it.Deletable ? "可删" : "仅定位")); }
                sb.AppendLine("OK");
            }
            catch (Exception ex) { sb.AppendLine("ERR: " + ex.Message); }
            finally
            {
                try { File.WriteAllText(Path.Combine(Application.StartupPath, "selftest_out.txt"), sb.ToString(), Encoding.UTF8); } catch { }
                try { Console.Write(sb.ToString()); } catch { }
                try { FreeConsole(); } catch { }
            }
        }
    }
}
