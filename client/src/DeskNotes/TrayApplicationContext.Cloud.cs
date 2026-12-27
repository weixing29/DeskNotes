using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Linq;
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
            accountItem.Text = cloudSync.IsLoggedIn ? "账户：" + cloudSync.Username : "登录 / 注册云账户…";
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

        private void ConfigureCloudServer() {
            if(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKNOTES_API_URL"))) {
                MessageBox.Show("当前服务器地址由 DESKNOTES_API_URL 环境变量指定。请修改环境变量并重新启动。","云服务器设置",MessageBoxButtons.OK,MessageBoxIcon.Information);return;
            }
            if((cloudSync!=null && cloudSync.IsLoggedIn) || File.Exists(Path.Combine(AppPaths.Root,"bound-account.txt"))) {
                MessageBox.Show("此资料库已绑定云账户。为避免误同步到其他账户或服务器，请新建一个独立资料库，再配置新服务器。","云服务器设置",MessageBoxButtons.OK,MessageBoxIcon.Information);return;
            }
            using(Form f=new Form { Text="DeskNotes 云服务器设置",Width=620,Height=265,StartPosition=FormStartPosition.CenterScreen,Font=new Font("Microsoft YaHei UI",10f),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false }) {
                Label tip=new Label{Text="本地使用不需要注册。可注册官方云账户，也可自建服务器。\r\n请填写自建后端的 HTTPS 地址（本地开发可使用 http://127.0.0.1）。",Left=15,Top=15,Width=580,Height=65};
                TextBox url=new TextBox{Text=CloudApi.BaseUrl,Left=15,Top=90,Width=580};
                Button ok=new Button{Text="保存并重启提示",Left=320,Top=145,Width=130,DialogResult=DialogResult.OK};Button cancel=new Button{Text="取消",Left=465,Top=145,Width=100,DialogResult=DialogResult.Cancel};
                f.Controls.AddRange(new Control[]{tip,url,ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;
                if(f.ShowDialog()!=DialogResult.OK)return;
                try{
                    string endpoint=CloudApi.NormalizeServerUrl(url.Text);
                    if(string.Equals(endpoint,CloudApi.BaseUrl,StringComparison.OrdinalIgnoreCase))return;
                    if(MessageBox.Show("切换后，下次登录时，本地便笺可能同步至你指定的新服务器。现有本地数据会保留。是否确定切换？","确认同步服务器",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    PersistAndBackupSafely(false);
                    string endpointPath=Path.Combine(AppPaths.Root,"cloud-endpoint.txt");
                    File.WriteAllText(endpointPath,endpoint);
                    MessageBox.Show("新服务器已保存。退出并重新打开 DeskNotes，然后登录目标服务器账户。","DeskNotes",MessageBoxButtons.OK,MessageBoxIcon.Information);
                }catch(Exception ex){ShowError("服务器设置失败",ex.Message);}
            }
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
                    string boundServer=Path.Combine(AppPaths.Root,"bound-server.txt");
                    if(File.Exists(boundServer) && !string.Equals(CloudApi.NormalizeServerUrl(File.ReadAllText(boundServer).Trim()),CloudApi.BaseUrl,StringComparison.OrdinalIgnoreCase)) {ShowError("服务器已绑定","请选择新建独立资料库，不要把此账号笔记上传到其他服务器。");return;}
                    int existingNotes=libraryNotes.Values.Count(n=>!n.Deleted);
                    if(!File.Exists(bound) && existingNotes>0 && MessageBox.Show("是否将当前本地资料库的 "+existingNotes+" 篇便笺绑定并同步到账号 "+dialog.Username+"？\r\n如果这些不是你的资料，请选否并新建独立资料库。","首次绑定账号",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    if (dialog.IsRegister)
                        cloudSync.Register(dialog.Username, dialog.Password);
                    else
                        cloudSync.Login(dialog.Username, dialog.Password);
                    System.IO.File.WriteAllText(bound, dialog.Username.Trim());
                    System.IO.File.WriteAllText(boundServer,CloudApi.BaseUrl);
                    UnlockProfile();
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
            LockProfile();if(activeLibraryForm!=null && !activeLibraryForm.IsDisposed)activeLibraryForm.Close();HideAllNotes();
            UpdateMenuState();
            ShowBalloon("DeskNotes", "已退出云账户。", ToolTipIcon.Info);
        }
    }
}
