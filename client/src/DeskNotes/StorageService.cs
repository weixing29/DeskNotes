using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace DeskNotes
{
    public sealed class StorageService
    {
        private readonly string root;
        private readonly string notesFile;
        private readonly string settingsFile;
        private readonly string backupDirectory;

        public StorageService(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
                throw new ArgumentException("Data directory is required.", "rootDirectory");

            root = rootDirectory;
            notesFile = Path.Combine(root, "notes.json");
            settingsFile = Path.Combine(root, "settings.json");
            backupDirectory = Path.Combine(root, "Backups");
        }

        public string Root { get { return root; } }
        public string NotesFile { get { return notesFile; } }
        public string SettingsFile { get { return settingsFile; } }
        public string BackupDirectory { get { return backupDirectory; } }

        public void EnsureDirectories()
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(backupDirectory);
        }

        public StoredData LoadData()
        {
            EnsureDirectories();
            if (!File.Exists(notesFile))
                return new StoredData();

            try
            {
                StoredData data = ReadData(notesFile);
                Normalize(data);
                return data;
            }
            catch (Exception ex)
            {
                string corruptCopy = Path.Combine(root, "notes-corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                try
                {
                    File.Copy(notesFile, corruptCopy, false);
                }
                catch
                {
                }

                string recoveryMessage;
                StoredData recovered = TryLoadLatestBackup(out recoveryMessage);
                if (recovered != null)
                {
                    SaveData(recovered);
                    LastRecoveryMessage = recoveryMessage;
                    return recovered;
                }

                throw new InvalidDataException("无法读取便笺数据，且没有可用备份。已损坏文件保存在：" + corruptCopy, ex);
            }
        }

        public static string LastRecoveryMessage { get; private set; }

        public AppSettings LoadSettings()
        {
            EnsureDirectories();
            AppSettings settings = new AppSettings();
            if (!File.Exists(settingsFile))
                return settings;

            try
            {
                settings = Read<AppSettings>(settingsFile) ?? new AppSettings();
                settings.BackupIntervalMinutes = Clamp(settings.BackupIntervalMinutes, 1, 1440);
                settings.BackupRetentionCount = Clamp(settings.BackupRetentionCount, 1, 365);
                return settings;
            }
            catch
            {
                return new AppSettings();
            }
        }

        public void SaveData(StoredData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            EnsureDirectories();
            Normalize(data);
            WriteAtomic(notesFile, data);
        }

        public void SaveSettings(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            EnsureDirectories();
            WriteAtomic(settingsFile, settings);
        }

        public string CreateBackup(StoredData data, int retentionCount)
        {
            if (data == null) throw new ArgumentNullException("data");
            EnsureDirectories();
            string path = Path.Combine(backupDirectory,
                "notes-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
            WriteAtomic(path, data);
            ApplyRetention(Clamp(retentionCount, 1, 365));
            return path;
        }

        public List<FileInfo> GetBackups()
        {
            EnsureDirectories();
            return new DirectoryInfo(backupDirectory)
                .GetFiles("notes-*.json", SearchOption.TopDirectoryOnly)
                .OrderByDescending(f => f.Name)
                .ThenByDescending(f => f.LastWriteTimeUtc)
                .ToList();
        }

        public StoredData TryLoadBackup(string path, out string error)
        {
            error = null;
            try
            {
                if (!File.Exists(path))
                    throw new FileNotFoundException("备份文件不存在。", path);

                StoredData data = ReadData(path);
                Normalize(data);
                return data;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private StoredData TryLoadLatestBackup(out string message)
        {
            message = null;
            foreach (FileInfo backup in GetBackups())
            {
                string error;
                StoredData data = TryLoadBackup(backup.FullName, out error);
                if (data != null)
                {
                    message = "已从备份恢复：" + backup.Name;
                    LastRecoveryMessage = message;
                    return data;
                }
            }
            return null;
        }

        private void ApplyRetention(int retentionCount)
        {
            List<FileInfo> backups = GetBackups();
            for (int i = retentionCount; i < backups.Count; i++)
            {
                try { backups[i].Delete(); }
                catch { }
            }
        }

        private static StoredData ReadData(string path)
        {
            StoredData data = Read<StoredData>(path);
            if (data == null)
                throw new InvalidDataException("数据文件为空。");
            return data;
        }

        private static T Read<T>(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(stream);
            }
        }

        private static void WriteAtomic<T>(string path, T value)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                    serializer.WriteObject(stream, value);
                    stream.Flush(true);
                }

                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        private static void Normalize(StoredData data)
        {
            if (data.Notes == null)
                data.Notes = new List<NoteData>();

            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<NoteData> removed = new List<NoteData>();
            foreach (NoteData note in data.Notes)
            {
                if (note == null)
                {
                    removed.Add(note);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(note.Id) || !ids.Add(note.Id))
                    note.Id = Guid.NewGuid().ToString("N");
                if (note.Text == null) note.Text = string.Empty;
                if (note.Rtf == null) note.Rtf = string.Empty;
                note.Width = Clamp(note.Width, 260, 1400);
                note.Height = Clamp(note.Height, 180, 1100);
                note.FontSize = Clamp(note.FontSize, 8f, 32f);
                if (string.IsNullOrWhiteSpace(note.Color)) note.Color = "Yellow";
            }

            foreach (NoteData note in removed)
                data.Notes.Remove(note);
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
