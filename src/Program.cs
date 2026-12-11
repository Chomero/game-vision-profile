// Entry point for Competitive Display by Chomero.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GameDisplaySwitcher
{
    // =====================================================================
    //  Entry point
    // =====================================================================
    static class Program
    {
        // Still the pre-1.3.0 names on purpose: an old GameDisplaySwitcher.exe and the renamed exe
        // must never run at the same time, or both would switch the screen.
        const string MutexName = "Local\\GameDisplaySwitcher.Instance";
        const string ShowEventName = "Local\\GameDisplaySwitcher.Show";

        [STAThread]
        static int Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
                MessageBox.Show("เกิดข้อผิดพลาด: " + e.Exception.Message, MainForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Diagnostics (no display changes):
            //   --selftest out.txt
            //   --snapshot out.png [main|main-ok|main-error|editor|editor-normal] [amd|nvidia] [defaults]
            if (args.Length >= 2 && args[0] == "--selftest") { SelfTest(args[1]); return 0; }
            if (args.Length >= 2 && args[0] == "--snapshot")
            {
                if (args.Contains("amd")) ColorControl.Vendor = GpuVendor.Amd;
                if (args.Contains("nvidia")) ColorControl.Vendor = GpuVendor.Nvidia;
                string which = args.Skip(2).FirstOrDefault(a => a.StartsWith("main") || a.StartsWith("editor")) ?? "main";
                Snapshot(args[1], which, args.Contains("defaults"));
                return 0;
            }

            // Stay out of the game's way: lower priority than any game, for the whole run.
            Lightweight.Start();

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                bool startHidden = args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
                if (!createdNew)
                {
                    // Already running: bring it to the front (unless this is the silent Windows-startup launch).
                    if (!startHidden)
                        try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                    return 0;
                }
                Startup.MigrateOldName();
                var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                Application.Run(new MainForm(Config.LoadOrCreate(), showEvent, false, startHidden));
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        static void SelfTest(string outFile)
        {
            var sb = new StringBuilder();
            string dev = Display.PrimaryDevice();
            sb.AppendLine("Primary device: " + (dev ?? "(null)"));
            var cur = Display.Current(dev);
            sb.AppendLine("Current mode: " + (cur == null ? "?" : cur.ToString()));
            var modes = Display.Modes(dev);
            sb.AppendLine("Modes (" + modes.Count + "):");
            foreach (var m in modes) sb.AppendLine("  " + m);
            sb.AppendLine("GPU vendor: " + ColorControl.Vendor + " (PCI " + (Display.PrimaryVendorId() ?? "?") + ")");
            int colour;
            bool ok = ColorControl.Get(dev, out colour);
            sb.AppendLine(ColorControl.Title + ": " + (ok ? ColorControl.Format(colour) : "FAIL - " + ColorControl.Error));
            sb.Append(ColorControl.IsAmd ? Adl.Describe() : NvApi.Describe());
            var cfg = Config.Defaults();
            foreach (var p in new[] { cfg.Normal }.Concat(cfg.Games))
            {
                int r = Display.Apply(dev, p.Width, p.Height, p.Hz, true);
                sb.AppendLine("Test " + p.Name + " [" + p.Summary() + "] => " + r + " " + Display.ErrorText(r));
                if (!p.IsNormal)
                    sb.AppendLine("   process=" + p.ProcessName + " running=" + GameProcesses.IsRunning(p) +
                                  " launch=" + p.LaunchPath + " " + p.LaunchArgs);
            }
            sb.AppendLine("Config file: " + Config.FilePath);
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }

        static void Snapshot(string outFile, string which, bool defaults)
        {
            var cfg = !defaults && File.Exists(Config.FilePath) ? Config.LoadOrCreate() : Config.Defaults();
            Form f;
            if (which.StartsWith("editor"))
            {
                var ed = new EditorForm(cfg);
                if (which == "editor-normal") ed.ShowProfile(0);
                f = ed;
            }
            else
            {
                var main = new MainForm(cfg, null, true, false);
                if (which == "main-ok") main.DemoMessage(true);
                if (which == "main-error") main.DemoMessage(false);
                f = main;
            }
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-10000, -10000);
            f.ShowInTaskbar = false;
            f.Show();
            Application.DoEvents();
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(outFile, ImageFormat.Png);
            }
            f.Close();
        }
    }
}
