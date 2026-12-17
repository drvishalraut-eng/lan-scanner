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
                Application.Run(new MainForm(Array.IndexOf(args, "--tray") >= 0));
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int RegisterWindowMessage(string name);

        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
