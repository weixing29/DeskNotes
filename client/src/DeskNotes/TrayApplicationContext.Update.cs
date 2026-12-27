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
        private string deviceId, seenPushId, deviceName;
        private DateTime lastDeviceCheckUtc=DateTime.MinValue;
        private bool deviceRegistered, manualCheckRequested;
        private UpdateInfo lastServerInfo;
        private bool checkingUpdate, downloadingUpdate, updateBalloonActive;
        private UpdateInfo pendingUpdate;
        internal string UpdateButtonText { get { if(downloadingUpdate)return "下载升级中…"; return pendingUpdate!=null && UpdateService.IsNewer(pendingUpdate) ? "升级至 "+pendingUpdate.Version : "检查升级"; } }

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
            string ownerPath=Path.Combine(AppPaths.Root,"device-owner.txt");
            string priorOwner=ReadSmall(ownerPath);
            deviceId=ReadSmall(idPath);
            Guid parsed;
            if(!Guid.TryParse(deviceId,out parsed) || (!string.IsNullOrEmpty(priorOwner) && !string.Equals(priorOwner,Environment.MachineName,StringComparison.OrdinalIgnoreCase))) {
                deviceId=Guid.NewGuid().ToString("N");
                try{WriteSmall(idPath,deviceId);}catch{}
            }
            try{WriteSmall(ownerPath,Environment.MachineName);}catch{}
            deviceName=ReadSmall(Path.Combine(AppPaths.Root,"device-name.txt")); if(string.IsNullOrWhiteSpace(deviceName))deviceName=Environment.MachineName;
            seenPushId=ReadSmall(Path.Combine(AppPaths.Root,"update-seen.txt"));
            updateCheckTimer = new Timer { Interval = 5000 };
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
            if(checkingUpdate){if(!silent){manualCheckRequested=true;ShowBalloon("DeskNotes","正在查询服务器版本，请稍候。",ToolTipIcon.Info);}return;}
            checkingUpdate=true;
            DeviceUpdateRequest request=new DeviceUpdateRequest {
                DeviceId=deviceId,DeviceName=deviceName,
                InstalledVersion=UpdateService.CurrentVersion.ToString(3),
                SeenPushId=seenPushId
            };
            Task.Run(delegate {
                try{
                    UpdateInfo info=cloudSync==null?UpdateService.CheckForUpdate():cloudSync.CheckDeviceUpdate(request);
                    OnUi(delegate{checkingUpdate=false;lastServerInfo=info;deviceRegistered=info!=null && info.DeviceRegistered;if(deviceRegistered)lastDeviceCheckUtc=DateTime.UtcNow;bool effectiveSilent=silent&&!manualCheckRequested;manualCheckRequested=false;HandleVersion(info,effectiveSilent);});
                }catch(Exception ex){
                    OnUi(delegate{checkingUpdate=false;deviceRegistered=false;bool show=!silent||manualCheckRequested;manualCheckRequested=false;if(show)ShowError("检查升级失败",ex.Message);});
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
        private string DeviceOnlineText {
            get {
                if(cloudSync==null || !cloudSync.IsLoggedIn)return "未登录";
                if(lastDeviceCheckUtc==DateTime.MinValue)return "等待首次登记";
                return deviceRegistered && (DateTime.UtcNow-lastDeviceCheckUtc).TotalMinutes<=3 ? "在线（已登记）" : "离线 / 等待重新连接";
            }
        }
        private void ShowDeviceInfo() {
            using(Form f=new Form {Text="DeskNotes · 设备信息",Width=570,Height=430,StartPosition=FormStartPosition.CenterScreen,Font=new System.Drawing.Font("Microsoft YaHei UI",10f),MinimizeBox=false,MaximizeBox=false}) {
                var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=9,Padding=new Padding(18),AutoScroll=true};
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,115));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                var name=new TextBox{Text=deviceName,Dock=DockStyle.Fill,MaxLength=64};
                var id=new TextBox{Text=deviceId,ReadOnly=true,Dock=DockStyle.Fill};
                var account=new Label{AutoSize=true};var version=new Label{AutoSize=true};var online=new Label{AutoSize=true};var last=new Label{AutoSize=true};var available=new Label{AutoSize=true};var push=new Label{AutoSize=true};
                Control[] values={name,id,account,version,online,last,available,push};
                string[] names={"设备名称","设备 ID","登录账户","安装版本","在线状态","最近登记","服务器最新","推送状态"};
                for(int i=0;i<values.Length;i++){layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));layout.Controls.Add(new Label{Text=names[i],AutoSize=true,Padding=new Padding(0,5,0,0)},0,i);layout.Controls.Add(values[i],1,i);}
                var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoSize=true};
                var save=new Button{Text="保存名称",AutoSize=true};var copy=new Button{Text="复制 ID",AutoSize=true};var refresh=new Button{Text="刷新登记",AutoSize=true};var update=new Button{Text="检查升级",AutoSize=true};
                buttons.Controls.AddRange(new Control[]{save,copy,refresh,update});layout.Controls.Add(buttons,0,8);layout.SetColumnSpan(buttons,2);
                Action paint=delegate{
                    account.Text=cloudSync!=null&&cloudSync.IsLoggedIn?cloudSync.Username:"尚未登录";
                    version.Text="v"+UpdateService.CurrentVersion.ToString(3);
                    online.Text=DeviceOnlineText;
                    last.Text=lastDeviceCheckUtc==DateTime.MinValue?"尚未登记":lastDeviceCheckUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                    available.Text=lastServerInfo==null?"等待服务器":lastServerInfo.Version;
                    push.Text=lastServerInfo==null||string.IsNullOrEmpty(lastServerInfo.PushId)?"暂无最新推送":(UpdateService.IsNewer(lastServerInfo)?(seenPushId==lastServerInfo.PushId?"已接收，待升级":"待接收"):"已升级到最新");
                };
                save.Click+=delegate{string v=name.Text.Trim();if(v.Length==0)return;try{WriteSmall(Path.Combine(AppPaths.Root,"device-name.txt"),v);deviceName=v;CheckForUpdate(true);ShowBalloon("DeskNotes","设备名称已保存。",ToolTipIcon.Info);}catch(Exception ex){ShowError("保存失败",ex.Message);}};
                copy.Click+=delegate{try{Clipboard.SetText(deviceId);ShowBalloon("DeskNotes","设备 ID 已复制。",ToolTipIcon.Info);}catch{}};
                refresh.Click+=delegate{CheckForUpdate(true);paint();};update.Click+=delegate{CheckForUpdate(false);};
                f.Controls.Add(layout);
                using(var timer=new Timer{Interval=1500}){timer.Tick+=delegate{paint();};timer.Start();paint();f.ShowDialog();timer.Stop();}
            }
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
