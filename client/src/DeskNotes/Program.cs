using System;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace DeskNotes
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool minimized = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                    minimized = true;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += Application_ThreadException;

            string user = WindowsIdentity.GetCurrent().Name.Replace('\\', '_');
            string mutexName = @"Local\DeskNotes-" + user;
            string instanceSuffix = Environment.GetEnvironmentVariable("DESKNOTES_INSTANCE_SUFFIX");
            if (!string.IsNullOrWhiteSpace(instanceSuffix))
                mutexName += "-" + instanceSuffix;
            bool createdNew;
            using (Mutex mutex = new Mutex(false, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "DeskNotes 已经在运行，请查看屏幕右下角的托盘图标。",
                        "DeskNotes",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return 1;
                }

                try
                {
                    using (TrayApplicationContext context = new TrayApplicationContext(minimized))
                        Application.Run(context);
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "DeskNotes 启动失败。\r\n\r\n" + ex.Message,
                        "DeskNotes",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 2;
                }
            }
        }

        private static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            MessageBox.Show(
                "发生意外错误。\r\n\r\n" + e.Exception.Message,
                "DeskNotes",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
