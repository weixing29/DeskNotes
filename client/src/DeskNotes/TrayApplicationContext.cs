using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskNotes
{
    internal sealed partial class TrayApplicationContext : ApplicationContext
    {
        private readonly StorageService storage;
        private readonly List<NoteWindow> noteWindows;
        private readonly Dictionary<string, NoteData> libraryNotes = new Dictionary<string, NoteData>(StringComparer.OrdinalIgnoreCase);
        private readonly NotifyIcon notifyIcon;
        private readonly ContextMenuStrip trayMenu;
        private readonly ToolStripMenuItem showAllItem;
        private readonly ToolStripMenuItem topMostItem;
        private readonly ToolStripMenuItem startupItem;
        private readonly Timer backupTimer;
        private readonly string executablePath;
        private AppSettings settings;
        private DateTime lastBackupUtc;
        private bool exiting;

        internal TrayApplicationContext(bool minimized)
        {
            executablePath = Application.ExecutablePath;
            storage = new StorageService(AppPaths.Root);
            storage.EnsureDirectories();
            settings = storage.LoadSettings();
            settings.RunAtStartup = StartupManager.IsEnabled(executablePath);
            noteWindows = new List<NoteWindow>();

            trayMenu = new ContextMenuStrip();
            ToolStripMenuItem newItem = new ToolStripMenuItem("新建便笺", null, delegate { NewNote(); });
            showAllItem = new ToolStripMenuItem("笔记库 / 分类管理", null, delegate { ShowAllNotes(); });
            accountItem = new ToolStripMenuItem("登录 / 注册…", null, delegate { ShowAccount(); });
            syncNowItem = new ToolStripMenuItem("立即云同步", null, delegate { SyncNow(); });
            logoutItem = new ToolStripMenuItem("退出登录", null, delegate { Logout(); });
            updateItem = new ToolStripMenuItem("检查更新 / 手动升级…", null, delegate { CheckForUpdate(false); });
            topMostItem = new ToolStripMenuItem("全部置顶", null, delegate { ToggleAllTopMost(); });
            startupItem = new ToolStripMenuItem("登录时自动启动", null, delegate { ToggleStartup(); });
            ToolStripMenuItem backupItem = new ToolStripMenuItem("立即备份", null, delegate { BackupNow("手动备份", true); });
            ToolStripMenuItem openFolderItem = new ToolStripMenuItem("打开备份文件夹", null, delegate { OpenBackupFolder(); });
            ToolStripMenuItem restoreItem = new ToolStripMenuItem("从备份恢复…", null, delegate { RestoreBackup(); });
            ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置…", null, delegate { ShowSettings(); });
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出", null, delegate { ExitApplication(); });

            trayMenu.Items.Add(new ToolStripMenuItem("当前版本 v"+UpdateService.CurrentVersion.ToString(3)+" / 设备信息", null, delegate { ShowDeviceInfo(); }));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(newItem);
            trayMenu.Items.Add(showAllItem);
            trayMenu.Items.Add(new ToolStripMenuItem("隐藏全部便笺", null, delegate { HideAllNotes(); }));
            trayMenu.Items.Add(accountItem);
            trayMenu.Items.Add(syncNowItem);
            trayMenu.Items.Add(logoutItem);
            trayMenu.Items.Add(updateItem);
            trayMenu.Items.Add(new ToolStripMenuItem("管理后台", null, delegate { OpenAdminPage(); }));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(topMostItem);
            trayMenu.Items.Add(startupItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(backupItem);
            trayMenu.Items.Add(openFolderItem);
            trayMenu.Items.Add(restoreItem);
            trayMenu.Items.Add(settingsItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(exitItem);

            notifyIcon = new NotifyIcon
            {
                Icon = LoadTrayIcon(),
                Text = "DeskNotes v"+UpdateService.CurrentVersion.ToString(3),
                Visible = true,
                ContextMenuStrip = trayMenu
            };
            notifyIcon.MouseDoubleClick += notifyIcon_MouseDoubleClick;
            notifyIcon.MouseClick += notifyIcon_MouseClick;

            LoadNotes(minimized);
            System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            InitializeCloud();
            CheckImportedNotes();
            InitializeUpdateChecker();
            UpdateMenuState();
            BackupNow("启动备份", false);

            backupTimer = new Timer { Interval = 60000 };
            backupTimer.Tick += backupTimer_Tick;
            backupTimer.Start();
            if (!minimized) { var t = new Timer { Interval = 400 }; t.Tick += delegate { t.Stop(); t.Dispose(); ShowAllNotes(); }; t.Start(); }

            SystemEvents.SessionEnding += SystemEvents_SessionEnding;
            SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
            Application.ApplicationExit += Application_ApplicationExit;

            if (!string.IsNullOrEmpty(StorageService.LastRecoveryMessage))
                ShowBalloon("DeskNotes", StorageService.LastRecoveryMessage, ToolTipIcon.Warning);
        }

        internal AppSettings Settings { get { return settings; } }

        private void OpenAdminPage() { try { Process.Start(new ProcessStartInfo("https://www.roxilingt.com/desknotes-api/admin/"){UseShellExecute=true}); } catch(Exception ex) { ShowError("无法打开管理后台",ex.Message); } }

        private Icon LoadTrayIcon()
        {
            try
            {
                Icon extracted = Icon.ExtractAssociatedIcon(executablePath);
                if (extracted != null) return extracted;
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        private void LoadNotes(bool minimized)
        {
            bool hadDataFile = File.Exists(storage.NotesFile);
            StoredData data = storage.LoadData();
            if (!hadDataFile || (data.Notes.Count == 0 && !File.Exists(storage.NotesFile)))
            {
                NoteData welcome = CreateWelcomeNote();
                data.Notes.Add(welcome);
            }

            foreach (NoteData note in data.Notes) { NoteClassifier.Apply(note); libraryNotes[note.Id] = note; }
        }

        private static NoteData CreateWelcomeNote()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            DateTime now = DateTime.UtcNow;
            return new NoteData
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = "欢迎使用 DeskNotes！\r\n\r\n• 输入内容后会自动保存\r\n• 按 Ctrl+V 可粘贴图片\r\n• 拖动标题栏移动便笺\r\n• 点击标题栏 — 最小化到托盘\r\n• 拖动右下角调整大小\r\n• 右键便笺可换颜色、字号\r\n• 托盘菜单可立即备份或恢复\r\n\r\n默认每 15 分钟备份一次，并保留最近 30 份。",
                X = area.Left + 90,
                Y = area.Top + 80,
                Width = 360,
                Height = 330,
                Color = "Yellow",
                FontSize = 11f,
                CreatedUtc = now,
                ModifiedUtc = now
            };
        }

        private void CreateNoteWindow(NoteData data, bool activate)
        {
            NoteClassifier.Apply(data); libraryNotes[data.Id] = data;
            NoteWindow existing = FindNoteWindow(data.Id); if (existing != null) { existing.Show(); existing.Activate(); return; }
            NoteWindow window = new NoteWindow(this, data);
            noteWindows.Add(window);
            window.FormClosed += noteWindow_FormClosed;
            window.Show();
            if (activate) window.Activate();
        }

        private void noteWindow_FormClosed(object sender, FormClosedEventArgs e)
        {
            NoteWindow window = sender as NoteWindow;
            if (window != null) noteWindows.Remove(window);
        }

        private void UpdateMenuState()
        {
            topMostItem.Checked = settings.AlwaysOnTop;
            startupItem.Checked = settings.RunAtStartup;
            showAllItem.Enabled = true;
            if (cloudSync != null)
            {
                accountItem.Text = cloudSync.IsLoggedIn ? "账户：" + cloudSync.Username : "登录 / 注册…";
                syncNowItem.Enabled = cloudSync.IsLoggedIn;
                logoutItem.Visible = cloudSync.IsLoggedIn;
            }
        }

        private void backupTimer_Tick(object sender, EventArgs e)
        {
            if (cloudSync != null && cloudSync.IsLoggedIn) { cloudSync.QueueNotes(libraryNotes.Values); cloudSync.SyncNow(); }
            CheckImportedNotes();
            TimeSpan elapsed = DateTime.UtcNow - lastBackupUtc;
            if (elapsed.TotalMinutes >= settings.BackupIntervalMinutes)
                BackupNow("自动备份", true);
        }

        private void SystemEvents_SessionEnding(object sender, SessionEndingEventArgs e)
        {
            PersistAndBackupSafely(false);
        }

        private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
                PersistAndBackupSafely(false);
        }

        private void Application_ApplicationExit(object sender, EventArgs e)
        {
            PersistAndBackupSafely(true);
        }

        private void notifyIcon_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            ShowAllNotes();
        }

        private void notifyIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                ShowAllNotes();
        }

        private void ShowBalloon(string title, string text, ToolTipIcon icon)
        {
            try
            {
                updateBalloonActive=false;
                notifyIcon.ShowBalloonTip(3000, title, text, icon);
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.SessionEnding -= SystemEvents_SessionEnding;
                SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;
                Application.ApplicationExit -= Application_ApplicationExit;
                if (backupTimer != null) backupTimer.Dispose();
                if (updateCheckTimer != null) updateCheckTimer.Dispose();
                if (notifyIcon != null)
                {
                    notifyIcon.Visible = false;
                    notifyIcon.Dispose();
                }
                if (trayMenu != null) trayMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
