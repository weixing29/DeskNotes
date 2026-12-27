using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed partial class TrayApplicationContext
    {
        private CloudSyncService cloudSync;
        private ToolStripMenuItem accountItem;
        private ToolStripMenuItem syncNowItem;
        private ToolStripMenuItem logoutItem;

        private void InitializeCloud()
        {
            cloudSync = new CloudSyncService(AppPaths.Root);
            cloudSync.StatusChanged += cloudSync_StatusChanged;
            cloudSync.NotesPulled += cloudSync_NotesPulled;
            if (cloudSync.IsLoggedIn)
                cloudSync.QueueNotes(libraryNotes.Values);
        }

        private void cloudSync_StatusChanged(string status)
        {
            if (accountItem == null) return;
            accountItem.Text = cloudSync.IsLoggedIn ? "账户：" + cloudSync.Username : "登录 / 注册…";
            syncNowItem.Enabled = cloudSync.IsLoggedIn;
            logoutItem.Visible = cloudSync.IsLoggedIn;
            string caption = "DeskNotes v"+UpdateService.CurrentVersion.ToString(3)+" · " + status; notifyIcon.Text = caption.Length>63?caption.Substring(0,63):caption;
        }

        private void cloudSync_NotesPulled(List<NoteData> remoteNotes)
        {
            if (exiting || remoteNotes == null) return;
            MergeRemoteNotes(remoteNotes);
        }

        private void MergeRemoteNotes(List<NoteData> remoteNotes)
        {
            bool changed = false;
            List<NoteData> localNewer = new List<NoteData>();
            foreach (NoteData remote in remoteNotes)
            {
                if (remote == null || string.IsNullOrWhiteSpace(remote.Id)) continue;
                NoteData local;
                libraryNotes.TryGetValue(remote.Id, out local);
                if (local != null && local.ModifiedUtc > remote.ModifiedUtc)
                { if(local.Text==remote.Text && local.Rtf==remote.Rtf && local.Title==remote.Title && local.Source==remote.Source && local.Category==remote.Category && local.CategoryLocked==remote.CategoryLocked && local.Deleted==remote.Deleted && local.SourceHash==remote.SourceHash) { local.ModifiedUtc=remote.ModifiedUtc; changed=true; } else localNewer.Add(local); continue; }
                if (local != null && local.ModifiedUtc == remote.ModifiedUtc &&
                    local.Category == remote.Category && local.Source == remote.Source &&
                    local.Title == remote.Title && local.CategoryLocked == remote.CategoryLocked && local.Deleted == remote.Deleted && local.Text == remote.Text && local.Rtf == remote.Rtf && local.SourceHash == remote.SourceHash) continue;
                NoteClassifier.Apply(remote);
                NoteWindow window = FindNoteWindow(remote.Id);
                if (window != null)
                {
                    if (remote.Deleted) window.ForceClose();
                    else { window.ApplyRemoteData(remote); libraryNotes[remote.Id] = window.Data; changed = true; continue; }
                }
                libraryNotes[remote.Id] = remote;
                changed = true;
            }
            if (changed) { libraryRevision++; PersistNotes(); }
            if (localNewer.Count > 0) cloudSync.QueueNotes(localNewer);
            UpdateMenuState();
        }

        private NoteWindow FindNoteWindow(string noteId)
        {
            foreach (NoteWindow window in noteWindows)
            {
                if (!window.IsDisposed && string.Equals(window.Data.Id, noteId, StringComparison.OrdinalIgnoreCase))
                    return window;
            }
            return null;
        }

        private void ShowAccount()
        {
            if (cloudSync == null) return;
            if (cloudSync.IsLoggedIn)
            {
                MessageBox.Show(
                    "当前登录用户：" + cloudSync.Username + "\r\n\r\n状态：" + cloudSync.Status,
                    "DeskNotes 云账户",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            using (AuthDialog dialog = new AuthDialog())
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                Cursor previous = Cursor.Current;
                Cursor.Current = Cursors.WaitCursor;
                try
                {
                    string bound = System.IO.Path.Combine(AppPaths.Root, "bound-account.txt");
                    if (System.IO.File.Exists(bound) && !string.Equals(System.IO.File.ReadAllText(bound).Trim(), dialog.Username.Trim(), StringComparison.OrdinalIgnoreCase)) { ShowError("账户不匹配", "此笔记库已绑定另一云账户。请使用原账户。"); return; }
                    if (dialog.IsRegister)
                        cloudSync.Register(dialog.Username, dialog.Password);
                    else
                        cloudSync.Login(dialog.Username, dialog.Password);
                    System.IO.File.WriteAllText(bound, dialog.Username.Trim());
                    cloudSync.QueueNotes(libraryNotes.Values);
                    CheckForUpdate(true);
                    UpdateMenuState();
                    ShowBalloon("DeskNotes", "登录成功，正在同步便笺。", ToolTipIcon.Info);
                }
                catch (Exception ex)
                {
                    ShowError("登录失败", ex.Message);
                }
                finally
                {
                    Cursor.Current = previous;
                }
            }
        }

        private void SyncNow()
        {
            if (cloudSync == null || !cloudSync.IsLoggedIn) return;
            cloudSync.SyncNow();
            ShowBalloon("DeskNotes", "云同步已开始。", ToolTipIcon.Info);
        }

        private void Logout()
        {
            if (cloudSync == null || !cloudSync.IsLoggedIn) return;
            DialogResult result = MessageBox.Show(
                "确定退出当前云账户吗？本地便笺会保留。",
                "退出登录",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;
            cloudSync.Logout();
            UpdateMenuState();
            ShowBalloon("DeskNotes", "已退出云账户。", ToolTipIcon.Info);
        }
    }
}
