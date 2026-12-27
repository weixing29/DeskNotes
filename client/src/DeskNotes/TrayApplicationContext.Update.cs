using System;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed partial class TrayApplicationContext
    {
        private ToolStripMenuItem updateItem;
        private Timer updateCheckTimer;

        private void InitializeUpdateChecker()
        {
            updateCheckTimer = new Timer { Interval = 30000 };
            updateCheckTimer.Tick += updateCheckTimer_Tick;
            updateCheckTimer.Start();
        }

        private void updateCheckTimer_Tick(object sender, EventArgs e)
        {


            updateCheckTimer.Interval = 1800000;
            CheckForUpdate(true);
        }

        private void CheckForUpdate(bool silent)
        {
            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                UpdateInfo info = UpdateService.CheckForUpdate();
                if (!UpdateService.IsNewer(info))
                {
                    if (!silent)
                        ShowBalloon("DeskNotes", "当前已是最新版本 " + UpdateService.CurrentVersion + "。", ToolTipIcon.Info);
                    return;
                }

                if (silent)
                {
                    string autoUpdater = UpdateService.DownloadAndPrepare(info);
                    PersistAndBackupSafely(false);
                    UpdateService.LaunchUpdater(autoUpdater);
                    ExitApplication();
                    return;
                }
                DialogResult answer = MessageBox.Show(
                    "发现新版本 " + info.Version + "。\r\n\r\n" + (info.Notes ?? string.Empty) + "\r\n\r\n是否下载更新包？",
                    "DeskNotes 更新",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button1);
                if (answer != DialogResult.Yes) return;

                string updater = UpdateService.DownloadAndPrepare(info);
                PersistAndBackupSafely(false);
                UpdateService.LaunchUpdater(updater);
                ExitApplication();
            }
            catch (Exception ex)
            {
                if (!silent)
                    ShowError("检查更新失败", ex.Message);
            }
            finally
            {
                Cursor.Current = previous;
            }
        }
    }
}
