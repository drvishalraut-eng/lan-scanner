using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LanScanner
{
    static class Program
    {
        const int HwndBroadcast = 0xFFFF;

        public static readonly int ShowMessage = RegisterWindowMessage("WhiteCoatFoundry.LanScanner.Show");

        [STAThread]
        static void Main(string[] args)
        {
            using (new Mutex(true, @"Local\WhiteCoatFoundry.LanScanner", out var created))
            {
                if (!created)
                {
                    PostMessage((IntPtr)HwndBroadcast, ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                // Reverse DNS on .NET Framework blocks pool threads; a higher floor keeps lookups and timers from starving.
                ThreadPool.SetMinThreads(64, 64);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                ToolStripManager.Renderer = new DarkRenderer();
                var tray = Array.IndexOf(args, "--tray") >= 0;
                var main = new MainForm(tray);
                if (tray)
                {
                    Application.Run(main);
                    return;
                }

                // The splash is the message loop's form until it hands over; the main window's handle is made
                // up front so its first scan runs while the splash is showing.
                var splash = new SplashForm();
                var context = new ApplicationContext(splash);
                splash.Shown += (s, e) =>
                {
                    _ = main.Handle;
                    context.MainForm = main;
                    splash.Finish(main);
                };
                Application.Run(context);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int RegisterWindowMessage(string name);

        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
