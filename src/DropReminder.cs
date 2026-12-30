using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DropReminder
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SZ { public int W, H; public SZ(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    }

    // Dims the screen; a click anywhere on it, or Esc, closes the reminder.
    class Backdrop : Form
    {
        public event EventHandler Dismiss;
        public Backdrop(Rectangle area)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = area;
            BackColor = Color.Black;
            Opacity = 0.35;
            ShowInTaskbar = false;
            TopMost = true;
            MouseDown += delegate { Fire(); };
        }
        void Fire() { if (Dismiss != null) Dismiss(this, EventArgs.Empty); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Global hotkey: works even when Windows will not give us keyboard focus.
            Native.RegisterHotKey(Handle, 1, 0, (uint)Keys.Escape);
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Native.UnregisterHotKey(Handle, 1);
            base.OnFormClosed(e);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) { Fire(); return; }
            base.WndProc(ref m);
        }
    }

    // Per-pixel transparent window holding the thread, spider and message.
    class Dropper : Form
    {
        public event EventHandler Dismiss;
        public Dropper()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            MouseDown += delegate { if (Dismiss != null) Dismiss(this, EventArgs.Empty); };
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x00080000 | 0x00000080; return p; }
        }
        public void SetImage(Bitmap bmp)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr mem = Native.CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(mem, hbmp);
            Native.PT pos = new Native.PT(Left, Top), src = new Native.PT(0, 0);
            Native.SZ size = new Native.SZ(bmp.Width, bmp.Height);
            Native.BLEND blend = new Native.BLEND();
            blend.Alpha = 255; blend.Format = 1;
            Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);
            Native.SelectObject(mem, old);
            Native.DeleteObject(hbmp);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    static class Art
    {
        public static GraphicsPath Rounded(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Original round purple spider, hanging upright.
        static void Spider(Graphics g, float cx, float cy)
        {
            using (Pen leg = new Pen(Color.FromArgb(255, 76, 29, 149), 9))
            {
                leg.StartCap = leg.EndCap = LineCap.Round;
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 4; i++)
                    {
                        float y = cy - 36 + i * 24;
                        g.DrawBezier(leg, cx + side * 50, y, cx + side * 100, y - 34,
                            cx + side * 112, y - 8, cx + side * (108 - i * 6), y + 26);
                    }
            }
            using (Brush body = new SolidBrush(Color.FromArgb(255, 109, 40, 217)))
                g.FillEllipse(body, cx - 70, cy - 66, 140, 132);
            for (int side = -1; side <= 1; side += 2)
            {
                g.FillEllipse(Brushes.White, cx + side * 26 - 20, cy - 26, 40, 46);
                g.FillEllipse(Brushes.Black, cx + side * 22 - 10, cy - 10, 20, 24);
                g.FillEllipse(Brushes.White, cx + side * 22 - 3, cy - 6, 8, 8);
            }
            using (Pen mouth = new Pen(Color.White, 4))
            {
                mouth.StartCap = mouth.EndCap = LineCap.Round;
                g.DrawArc(mouth, cx - 18, cy + 18, 36, 24, 20, 140);
            }
        }

        public static Bitmap Scene(string message, float scale)
        {
            const int W = 460, H = 560;
            Bitmap bmp = new Bitmap((int)(W * scale), (int)(H * scale), PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.ScaleTransform(scale, scale);

                // images\spider.png replaces the built-in spider.
                string custom = Path.Combine(Application.StartupPath, "images", "spider.png");
                bool drawn = false;
                if (File.Exists(custom))
                {
                    try
                    {
                        using (Image img = Image.FromFile(custom))
                        {
                            float s = Math.Min(300f / img.Width, 385f / img.Height);
                            float top = 385 - img.Height * s;
                            using (Pen thread = new Pen(Color.FromArgb(230, 255, 255, 255), 2.5f))
                                g.DrawLine(thread, W / 2, 0, W / 2, top);
                            g.DrawImage(img, W / 2 - img.Width * s / 2, top, img.Width * s, img.Height * s);
                            drawn = true;
                        }
                    }
                    catch (Exception) { }
                }
                if (!drawn)
                {
                    using (Pen thread = new Pen(Color.FromArgb(230, 255, 255, 255), 2.5f))
                        g.DrawLine(thread, W / 2, 0, W / 2, 200);
                    Spider(g, W / 2, 260);
                }

                RectangleF box = new RectangleF(30, 390, W - 60, 140);
                using (GraphicsPath p = Rounded(box, 22))
                using (Brush fill = new SolidBrush(Color.FromArgb(248, 30, 28, 26)))
                    g.FillPath(fill, p);
                using (Font big = new Font("Segoe UI", 24, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font small = new Font("Segoe UI", 13, FontStyle.Regular, GraphicsUnit.Pixel))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisWord;
                    g.DrawString(message, big, Brushes.White, new RectangleF(box.X + 16, box.Y + 8, box.Width - 32, 100), sf);
                    g.DrawString("Click anywhere or press Esc to dismiss", small, Brushes.Silver,
                        new RectangleF(box.X, box.Bottom - 34, box.Width, 26), sf);
                }
            }
            return bmp;
        }

        public static Icon TrayIcon()
        {
            string file = Path.Combine(Application.StartupPath, "images", "logo.png");
            if (File.Exists(file))
            {
                try
                {
                    using (Bitmap i = new Bitmap(file))
                    using (Bitmap small = new Bitmap(i, 32, 32))
                        return Icon.FromHandle(small.GetHicon());
                }
                catch (Exception) { }
            }
            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (Pen leg = new Pen(Color.FromArgb(167, 139, 250), 2.5f))
                        for (int i = 0; i < 4; i++)
                        {
                            g.DrawLine(leg, 16, 18, 1, 6 + i * 8);
                            g.DrawLine(leg, 16, 18, 31, 6 + i * 8);
                        }
                    using (Brush body = new SolidBrush(Color.FromArgb(109, 40, 217)))
                        g.FillEllipse(body, 6, 8, 20, 20);
                    g.FillEllipse(Brushes.White, 9, 13, 6, 7);
                    g.FillEllipse(Brushes.White, 17, 13, 6, 7);
                }
                return Icon.FromHandle(b.GetHicon());
            }
        }
    }

    class Overlay
    {
        Backdrop back;
        Dropper drop;
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        DateTime start;
        int restTop, height;

        public Overlay() { anim.Interval = 15; anim.Tick += delegate { Step(); }; }

        public void Show(string message)
        {
            Close();
            Screen screen = Screen.FromPoint(Cursor.Position);
            Rectangle area = screen.Bounds;
            float scale;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            scale = Math.Min(scale, area.Height * 0.9f / 560f);

            using (Bitmap bmp = Art.Scene(message, scale))
            {
                back = new Backdrop(area);
                drop = new Dropper();
                back.Dismiss += delegate { Close(); };
                drop.Dismiss += delegate { Close(); };
                height = bmp.Height;
                restTop = area.Top;
                drop.Bounds = new Rectangle(area.Left + (area.Width - bmp.Width) / 2, area.Top - height, bmp.Width, height);
                back.Show();
                drop.Show(back);
                drop.SetImage(bmp);
                back.Activate();
            }
            System.Media.SystemSounds.Asterisk.Play();
            start = DateTime.UtcNow;
            anim.Start();
        }

        void Step()
        {
            if (drop == null) { anim.Stop(); return; }
            double t = Math.Min(1.0, (DateTime.UtcNow - start).TotalSeconds / 1.1);
            // Damped spring: falls, bounces on the thread, settles.
            double k = t >= 1 ? 1 : 1 - Math.Exp(-6 * t) * Math.Cos(11 * t);
            int y = restTop - height + (int)(height * k);
            // Clip overshoot so the thread never detaches from the top edge.
            drop.Top = Math.Min(restTop, y);
            if (t >= 1) anim.Stop();
        }

        public void Close()
        {
            anim.Stop();
            Backdrop b = back; Dropper d = drop;
            back = null; drop = null;
            if (d != null) d.Dispose();
            if (b != null) { b.Close(); b.Dispose(); }
        }
    }

    public class Schedule
    {
        public string Message = "Time to drink water!";
        public bool Repeat = false;   // false = at a clock time
        public int Hour = 8, Minute = 0;  // 24 hour
        public bool Daily = false;
        public int EveryMinutes = 30;
        public bool Active = false;
        public DateTime Next;

        public static DateTime NextClock(DateTime now, int hour, int minute)
        {
            DateTime t = now.Date.AddHours(hour).AddMinutes(minute);
            return t > now ? t : t.AddDays(1);
        }

        public void Arm(DateTime now)
        {
            Active = true;
            Next = Repeat ? now.AddMinutes(EveryMinutes) : NextClock(now, Hour, Minute);
        }

        // True if the reminder is due; also moves on to the next occurrence.
        public bool Due(DateTime now)
        {
            if (!Active || now < Next) return false;
            if (Repeat) Next = now.AddMinutes(EveryMinutes);
            else if (Daily) Next = NextClock(now, Hour, Minute);
            else Active = false;
            return true;
        }

        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DropReminder", "settings.txt"); }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new string[] {
                    Message.Replace("\r", " ").Replace("\n", " "), Repeat.ToString(), Hour.ToString(), Minute.ToString(),
                    Daily.ToString(), EveryMinutes.ToString(), Active.ToString(), Next.ToString("o") });
            }
            catch (Exception) { }
        }

        public static Schedule Load()
        {
            Schedule s = new Schedule();
            try
            {
                string[] l = File.ReadAllLines(FilePath);
                s.Message = l[0];
                s.Repeat = bool.Parse(l[1]);
                s.Hour = int.Parse(l[2]);
                s.Minute = int.Parse(l[3]);
                s.Daily = bool.Parse(l[4]);
                s.EveryMinutes = Math.Max(1, int.Parse(l[5]));
                s.Active = bool.Parse(l[6]);
                s.Next = DateTime.Parse(l[7], null, DateTimeStyles.RoundtripKind);
            }
            catch (Exception) { return new Schedule(); }
            return s;
        }
    }

    class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly Schedule sched = Schedule.Load();
        readonly Overlay overlay = new Overlay();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
        TextBox message;
        RadioButton atTime, repeat;
        NumericUpDown hour, minute, every;
        ComboBox ampm;
        CheckBox daily, autostart;
        Panel timePanel, repeatPanel;
        Label status;
        bool quitting;

        public MainForm()
        {
            Text = "Drop Reminder";
            Font = new Font("Segoe UI", 10);
            SuspendLayout();
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Art.TrayIcon();

            Add(this, new Label(), "Message", 20, 14, 300, 20);
            message = Add(this, new TextBox(), sched.Message, 20, 36, 300, 28);
            message.MaxLength = 120;

            atTime = Add(this, new RadioButton(), "At time", 20, 76, 100, 26);
            repeat = Add(this, new RadioButton(), "Repeat", 130, 76, 100, 26);

            timePanel = Add(this, new Panel(), "", 20, 108, 300, 70);
            hour = Number(timePanel, 0, 1, 12, sched.Hour % 12 == 0 ? 12 : sched.Hour % 12);
            minute = Number(timePanel, 70, 0, 59, sched.Minute);
            ampm = Add(timePanel, new ComboBox(), "", 140, 0, 70, 28);
            ampm.DropDownStyle = ComboBoxStyle.DropDownList;
            ampm.Items.AddRange(new object[] { "AM", "PM" });
            ampm.SelectedIndex = sched.Hour >= 12 ? 1 : 0;
            daily = Add(timePanel, new CheckBox(), "Every day", 0, 38, 200, 26);
            daily.Checked = sched.Daily;

            repeatPanel = Add(this, new Panel(), "", 20, 108, 300, 70);
            Add(repeatPanel, new Label(), "Every", 0, 4, 48, 22);
            every = Number(repeatPanel, 52, 1, 1440, sched.EveryMinutes);
            Add(repeatPanel, new Label(), "minutes", 122, 4, 80, 22);

            repeat.CheckedChanged += delegate { ShowPanel(); };
            repeat.Checked = sched.Repeat;
            atTime.Checked = !sched.Repeat;
            ShowPanel();

            status = Add(this, new Label(), "", 20, 188, 300, 22);
            status.TextAlign = ContentAlignment.MiddleCenter;

            Button set = Add(this, new Button(), "Set Reminder", 20, 216, 300, 40);
            set.Click += delegate { SetReminder(); };
            Button test = Add(this, new Button(), "Test Now", 20, 262, 145, 32);
            test.Click += delegate { ReadInputs(); overlay.Show(sched.Message); };
            Button cancel = Add(this, new Button(), "Cancel Reminder", 175, 262, 145, 32);
            cancel.Click += delegate { sched.Active = false; sched.Save(); UpdateStatus(); };
            AcceptButton = set;

            autostart = Add(this, new CheckBox(), "Start with Windows", 20, 308, 300, 26);
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    autostart.Checked = k != null && k.GetValue("DropReminder") != null;
            }
            catch (Exception) { }
            autostart.CheckedChanged += delegate { SetAutostart(); };
            Add(this, new Label(), "Closing this window keeps it running in the tray.", 20, 346, 310, 22).ForeColor = Color.Gray;

            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(340, 390);
            ResumeLayout(false);

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Open", null, delegate { OpenWindow(); });
            menu.Items.Add("Test Now", null, delegate { overlay.Show(sched.Message); });
            menu.Items.Add("Quit", null, delegate { quitting = true; Close(); Application.Exit(); });
            tray.Icon = Icon;
            tray.Text = "Drop Reminder";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenWindow(); };
            tray.Visible = true;

            clock.Interval = 1000;
            clock.Tick += delegate
            {
                if (sched.Due(DateTime.Now)) { sched.Save(); UpdateStatus(); overlay.Show(sched.Message); }
            };
            clock.Start();
            UpdateStatus();
        }

        static T Add<T>(Control parent, T c, string text, int x, int y, int w, int h) where T : Control
        {
            c.Text = text;
            c.SetBounds(x, y, w, h);
            parent.Controls.Add(c);
            return c;
        }

        static NumericUpDown Number(Control parent, int x, int min, int max, int value)
        {
            NumericUpDown n = Add(parent, new NumericUpDown(), "", x, 0, 62, 28);
            n.Minimum = min; n.Maximum = max;
            n.Value = Math.Max(min, Math.Min(max, value));
            return n;
        }

        void ShowPanel() { timePanel.Visible = !repeat.Checked; repeatPanel.Visible = repeat.Checked; }

        void ReadInputs()
        {
            sched.Message = message.Text.Trim().Length == 0 ? "Reminder!" : message.Text.Trim();
        }

        void SetReminder()
        {
            ReadInputs();
            sched.Repeat = repeat.Checked;
            sched.Hour = ((int)hour.Value % 12) + (ampm.SelectedIndex == 1 ? 12 : 0);
            sched.Minute = (int)minute.Value;
            sched.Daily = daily.Checked;
            sched.EveryMinutes = (int)every.Value;
            sched.Arm(DateTime.Now);
            sched.Save();
            UpdateStatus();
        }

        void UpdateStatus()
        {
            status.Text = sched.Active ? "Next: " + sched.Next.ToString("ddd h:mm tt") : "No reminder set";
        }

        void SetAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (autostart.Checked) k.SetValue("DropReminder", "\"" + Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue("DropReminder", false);
                }
            }
            catch (Exception ex) { MessageBox.Show("Could not change startup setting: " + ex.Message); }
        }

        public bool StartHidden;
        protected override void SetVisibleCore(bool value)
        {
            if (StartHidden) { StartHidden = false; if (!IsHandleCreated) CreateHandle(); value = false; }
            base.SetVisibleCore(value);
        }

        void OpenWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            overlay.Close();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (Mutex m = new Mutex(true, "DropReminderSingleInstance", out first))
            {
                if (!first) { MessageBox.Show("Drop Reminder is already running. Look in the system tray."); return; }
                try { Native.SetProcessDPIAware(); } catch (Exception) { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                MainForm form = new MainForm();
                form.StartHidden = args.Length > 0 && args[0] == "--tray";
                Application.Run(form);
            }
        }
    }
}
