using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

namespace DeskNotes
{
    internal sealed partial class TrayApplicationContext
    {
        private ToolStripMenuItem updateItem;
        private Timer updateCheckTimer;
        private SynchronizationContext updateContext;
        private string deviceId, seenPushId;
        private bool checkingUpdate, downloadingUpdate, updateBalloonActive;
        private UpdateInfo pendingUpdate;
        internal string UpdateButtonText { get { return pendingUpdate!=null && UpdateService.IsNewer(pendingUpdate) ? "升级至 "+pendingUpdate.Version : "检查升级"; } }

        private static string ReadSmall(string path)
        {
            try{return File.Exists(path)?File.ReadAllText(path).Trim():string.Empty;}catch{return string.Empty;}
        }
        private static void WriteSmall(string path,string value)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,value??"");
            if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        }
        private void InitializeUpdateChecker()
        {
            updateContext=SynchronizationContext.Current;
            string idPath=Path.Combine(AppPaths.Root,"device-id.txt");
            deviceId=ReadSmall(idPath);
            Guid parsed;
            if(!Guid.TryParse(deviceId,out parsed)){deviceId=Guid.NewGuid().ToString("N");try{WriteSmall(idPath,deviceId);}catch{}}
            seenPushId=ReadSmall(Path.Combine(AppPaths.Root,"update-seen.txt"));
            updateCheckTimer = new Timer { Interval = 15000 };
            updateCheckTimer.Tick += delegate { updateCheckTimer.Interval=60000; CheckForUpdate(true); };
            updateCheckTimer.Start();
            notifyIcon.BalloonTipClicked+=delegate {
                if(updateBalloonActive){updateBalloonActive=false;CheckForUpdate(false);}
            };
            notifyIcon.BalloonTipClosed+=delegate { updateBalloonActive=false; };
        }
        private void MarkSeen(string id)
        {
            if(string.IsNullOrWhiteSpace(id)||id==seenPushId)return;
            seenPushId=id;
            try{WriteSmall(Path.Combine(AppPaths.Root,"update-seen.txt"),seenPushId);}catch{}
        }
        private void OnUi(Action action) {
            if(updateContext!=null)updateContext.Post(delegate{if(!exiting)action();},null);
        }
        private void CheckForUpdate(bool silent)
        {
            if(exiting || downloadingUpdate)return;
            if(checkingUpdate){if(!silent)ShowBalloon("DeskNotes","正在查询服务器版本，请稍候。",ToolTipIcon.Info);return;}
            checkingUpdate=true;
            DeviceUpdateRequest request=new DeviceUpdateRequest {
                DeviceId=deviceId,DeviceName=Environment.MachineName,
                InstalledVersion=UpdateService.CurrentVersion.ToString(3),
                SeenPushId=seenPushId
            };
            Task.Run(delegate {
                try{
                    UpdateInfo info=cloudSync==null?UpdateService.CheckForUpdate():cloudSync.CheckDeviceUpdate(request);
                    OnUi(delegate{checkingUpdate=false;HandleVersion(info,silent);});
                }catch(Exception ex){
                    OnUi(delegate{checkingUpdate=false;if(!silent)ShowError("检查升级失败",ex.Message);});
                }
            });
        }
        private void HandleVersion(UpdateInfo info,bool silent)
        {
            if(info==null || !UpdateService.IsNewer(info)){
                pendingUpdate=null;updateItem.Text="检查更新 / 手动升级…";
                if(info!=null&&!string.IsNullOrWhiteSpace(info.PushId) && string.Equals(info.PushedVersion,info.Version,StringComparison.OrdinalIgnoreCase))MarkSeen(info.PushId);
                if(!silent)ShowBalloon("DeskNotes","当前已是最新版本 "+UpdateService.CurrentVersion.ToString(3)+"。",ToolTipIcon.Info);
                return;
            }
            pendingUpdate=info;
            updateItem.Text="升级到 "+info.Version+"…";
            if(silent){
                if(UpdateService.HasUnseenPush(info,seenPushId)){
                    updateBalloonActive=true;
                    notifyIcon.ShowBalloonTip(10000,"DeskNotes 有新版本 "+info.Version,"管理员已推送升级。点击此提醒，或在托盘选择“升级到 "+info.Version+"”。",ToolTipIcon.Info);
                    MarkSeen(info.PushId);
                }
                return;
            }
            if(!string.IsNullOrWhiteSpace(info.PushId))MarkSeen(info.PushId);
            DialogResult answer=MessageBox.Show("服务器最新版本："+info.Version+"\r\n\r\n"+(info.Notes??"")+"\r\n\r\n是否立即下载并升级？现有便笺先备份，升级后自动重启。","DeskNotes 版本升级",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button1);
            if(answer!=DialogResult.Yes)return;
            BeginDownload(info);
        }
        private void BeginDownload(UpdateInfo info)
        {
            downloadingUpdate=true;updateItem.Enabled=false;
            ShowBalloon("DeskNotes","正在下载并校验升级包…",ToolTipIcon.Info);
            Task.Run(delegate {
                try{
                    string updater=UpdateService.DownloadAndPrepare(info);
                    OnUi(delegate{
                        try{
                            PersistAndBackupSafely(false);
                            UpdateService.LaunchUpdater(updater);
                            ExitApplication();
                        }catch(Exception ex){downloadingUpdate=false;updateItem.Enabled=true;ShowError("升级未完成",ex.Message);}
                    });
                }catch(Exception ex){OnUi(delegate{downloadingUpdate=false;updateItem.Enabled=true;ShowError("升级包下载或校验失败",ex.Message);});}
            });
        }
    }
}
