using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed partial class TrayApplicationContext
    {
        private bool finalBackupDone;

        internal void NewNote()
        {
            if(IsProfileLocked){ShowAccount();if(IsProfileLocked)return;}
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int offset = (noteWindows.Count % 8) * 28;
            DateTime now = DateTime.UtcNow;
            NoteData data = new NoteData
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = string.Empty,
                X = area.Left + 80 + offset,
                Y = area.Top + 70 + offset,
                Width = 340,
                Height = 280,
                Color = "Yellow",
                FontSize = 11f,
                CreatedUtc = now,
                ModifiedUtc = now
            };
            CreateNoteWindow(data, true);
            UpdateMenuState();
        }

        private void HideAllNotes() { SaveAll(false); foreach (NoteWindow window in new List<NoteWindow>(noteWindows)) if (!window.IsDisposed) window.Hide(); }

        private void ShowAllNotes()
        {
            if(IsProfileLocked){MessageBox.Show("当前资料库已退出云账户。请登录原账户，或从托盘菜单切换到另一个独立资料库。","资料库已锁定",MessageBoxButtons.OK,MessageBoxIcon.Information);ShowAccount();if(IsProfileLocked)return;}
            ShowLibrary();
        }

        internal void SaveAll(bool showFeedback)
        {
            if (exiting) return;
            try
            {
                StoredData saved = PersistNotes();
                foreach (NoteWindow window in noteWindows)
                {
                    if (!window.IsDisposed) window.UpdateData(true);
                }
                if (cloudSync != null)
                    cloudSync.QueueNotes(saved.Notes);
                if (showFeedback)
                    ShowBalloon("DeskNotes", "所有便笺已保存。", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                ShowError("保存失败", ex.Message);
            }
        }

        private StoredData PersistNotes()
        {
            StoredData data = new StoredData();
            foreach (NoteWindow window in noteWindows)
            {
                if (!window.IsDisposed)
                {
                    window.UpdateData(false);
                    NoteClassifier.Apply(window.Data);
                    libraryNotes[window.Data.Id] = window.Data;
                }
            }
            data.Notes.AddRange(libraryNotes.Values);
            storage.SaveData(data);
            return data;
        }

        private void BackupNow(string reason, bool notify)
        {
            if (exiting) return;
            try
            {
                StoredData saved = PersistNotes();
                string path = storage.CreateBackup(saved, settings.BackupRetentionCount);
                lastBackupUtc = DateTime.UtcNow;
                if (notify)
                    ShowBalloon("DeskNotes", reason + "完成：" + Path.GetFileName(path), ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                ShowError("备份失败", ex.Message);
            }
        }

        private void PersistAndBackupSafely(bool final)
        {
            if (final && finalBackupDone) return;
            try
            {
                StoredData saved = PersistNotes();
                storage.CreateBackup(saved, settings.BackupRetentionCount);
                lastBackupUtc = DateTime.UtcNow;
                if (final) finalBackupDone = true;
            }
            catch
            {
            }
        }

        internal void RequestDeleteNote(NoteWindow note)
        {
            if (note == null || note.IsDisposed) return;
            if (settings.ConfirmBeforeDelete)
            {
                string preview = NoteClassifier.IsSensitive(note.Data) ? "（私密笔记）" : (note.Data.Text ?? string.Empty);
                if (preview.Length > 90) preview = preview.Substring(0, 90) + "…";
                if (string.IsNullOrWhiteSpace(preview)) preview = "（空白便笺）";
                DialogResult result = MessageBox.Show(
                    "确定删除这张便笺吗？\r\n\r\n" + preview,
                    "删除便笺",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes) return;
            }

            string deletedId = note.Data.Id;
            note.Data.Deleted = true; note.Data.ModifiedUtc = DateTime.UtcNow;
            note.Data.Text = ""; note.Data.Rtf = ""; libraryNotes[deletedId] = note.Data;
            note.ForceClose();
            UpdateMenuState();
            SaveAll(false);
            if (cloudSync != null)
                cloudSync.QueueDelete(deletedId);
        }

        internal void ToggleAllTopMost()
        {
            settings.AlwaysOnTop = !settings.AlwaysOnTop;
            try
            {
                storage.SaveSettings(settings);
                foreach (NoteWindow window in noteWindows)
                {
                    if (!window.IsDisposed) window.RefreshTopMostUi();
                }
                UpdateMenuState();
                ShowBalloon("DeskNotes", settings.AlwaysOnTop ? "所有便笺已置顶。" : "已取消全部置顶。", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                settings.AlwaysOnTop = !settings.AlwaysOnTop;
                ShowError("设置失败", ex.Message);
            }
        }

        private void ToggleStartup()
        {
            bool enabled = !settings.RunAtStartup;
            try
            {
                StartupManager.SetEnabled(enabled, executablePath);
                settings.RunAtStartup = enabled;
                storage.SaveSettings(settings);
                UpdateMenuState();
                ShowBalloon("DeskNotes", enabled ? "已开启登录自动启动。" : "已关闭登录自动启动。", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                ShowError("启动设置失败", ex.Message);
            }
        }

        private void ShowSettings()
        {
            using (SettingsDialog dialog = new SettingsDialog(settings))
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                AppSettings updated = dialog.ResultSettings;
                try
                {
                    StartupManager.SetEnabled(updated.RunAtStartup, executablePath);
                    settings = updated;
                    storage.SaveSettings(settings);
                    foreach (NoteWindow window in noteWindows)
                    {
                        if (!window.IsDisposed) window.RefreshTopMostUi();
                    }
                    UpdateMenuState();
                    ShowBalloon("DeskNotes", "设置已保存。", ToolTipIcon.Info);
                }
                catch (Exception ex)
                {
                    ShowError("设置失败", ex.Message);
                }
            }
        }

        private void OpenBackupFolder()
        {
            try
            {
                storage.EnsureDirectories();
                Process.Start("explorer.exe", "\"" + storage.BackupDirectory + "\"");
            }
            catch (Exception ex)
            {
                ShowError("无法打开备份文件夹", ex.Message + "\r\n\r\n路径：" + storage.BackupDirectory);
            }
        }

        private void RestoreBackup()
        {
            if(IsProfileLocked){ShowError("资料库已锁定","请先登录原账户。");return;}
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择要恢复的便笺备份";
                dialog.InitialDirectory = storage.BackupDirectory;
                dialog.Filter = "DeskNotes 备份 (*.json)|*.json|所有文件 (*.*)|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                if (dialog.ShowDialog() != DialogResult.OK) return;

                string error;
                StoredData restored = storage.TryLoadBackup(dialog.FileName, out error);
                if (restored == null)
                {
                    ShowError("备份无效", "无法读取所选备份。\r\n\r\n" + error);
                    return;
                }

                DialogResult answer = MessageBox.Show(
                    "恢复前会先备份当前便笺。恢复后，当前内容将被所选备份替换。\r\n\r\n继续吗？",
                    "从备份恢复",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes) return;

                try
                {
                    BackupNow("恢复前安全备份", false);
                    foreach (NoteWindow window in new List<NoteWindow>(noteWindows))
                        window.ForceClose();
                    noteWindows.Clear();
                    libraryNotes.Clear();
                    foreach (NoteData note in restored.Notes) { NoteClassifier.Apply(note); libraryNotes[note.Id] = note; }
                    storage.SaveData(restored);
                    SaveAll(false);
                    UpdateMenuState();
                    MessageBox.Show("恢复完成。", "DeskNotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    ShowError("恢复失败", ex.Message);
                }
            }
        }

        private void ExitApplication()
        {
            if (exiting) return;
            backupTimer.Stop();
            PersistAndBackupSafely(true);
            exiting = true;
            foreach (NoteWindow window in new List<NoteWindow>(noteWindows))
                window.ForceClose();
            noteWindows.Clear();
            notifyIcon.Visible = false;
            Application.Exit();
        }

        private static void ShowError(string title, string message)
        {
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
