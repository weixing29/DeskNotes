using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DeskNotes
{
    [DataContract]
    public sealed class NoteData
    {
        [DataMember(Name = "id")]
        public string Id { get; set; }

        [DataMember(Name = "sourceHash", EmitDefaultValue = false)]
        public string SourceHash { get; set; }
        [DataMember(Name = "title", EmitDefaultValue = false)]
        public string Title { get; set; }
        [DataMember(Name = "source", EmitDefaultValue = false)]
        public string Source { get; set; }
        [DataMember(Name = "category", EmitDefaultValue = false)]
        public string Category { get; set; }
        [DataMember(Name = "categoryLocked")]
        public bool CategoryLocked { get; set; }

        [DataMember(Name = "text")]
        public string Text { get; set; }

        [DataMember(Name = "rtf")]
        public string Rtf { get; set; }

        [DataMember(Name = "x")]
        public int X { get; set; }

        [DataMember(Name = "y")]
        public int Y { get; set; }

        [DataMember(Name = "width")]
        public int Width { get; set; }

        [DataMember(Name = "height")]
        public int Height { get; set; }

        [DataMember(Name = "color")]
        public string Color { get; set; }

        [DataMember(Name = "fontSize")]
        public float FontSize { get; set; }

        [DataMember(Name = "createdUtc")]
        public DateTime CreatedUtc { get; set; }

        [DataMember(Name = "modifiedUtc")]
        public DateTime ModifiedUtc { get; set; }

        [DataMember(Name = "deleted")]
        public bool Deleted { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Id = Guid.NewGuid().ToString("N");
            Text = string.Empty;
            Rtf = string.Empty;
            Width = 340;
            Height = 280;
            Color = "Yellow";
            FontSize = 11f;
            CreatedUtc = DateTime.UtcNow;
            ModifiedUtc = CreatedUtc;
        }
    }

    [DataContract]
    public sealed class StoredData
    {
        [DataMember(Name = "schemaVersion")]
        public int SchemaVersion { get; set; }

        [DataMember(Name = "notes")]
        public List<NoteData> Notes { get; set; }

        public StoredData()
        {
            SchemaVersion = 2;
            Notes = new List<NoteData>();
        }
    }

    [DataContract]
    public sealed class AppSettings
    {
        public AppSettings()
        {
            BackupIntervalMinutes = 15;
            BackupRetentionCount = 30;
            AlwaysOnTop = true;
            RunAtStartup = false;
            ConfirmBeforeDelete = true;
        }

        [DataMember(Name = "backupIntervalMinutes")]
        public int BackupIntervalMinutes { get; set; }

        [DataMember(Name = "backupRetentionCount")]
        public int BackupRetentionCount { get; set; }

        [DataMember(Name = "alwaysOnTop")]
        public bool AlwaysOnTop { get; set; }

        [DataMember(Name = "runAtStartup")]
        public bool RunAtStartup { get; set; }

        [DataMember(Name = "confirmBeforeDelete")]
        public bool ConfirmBeforeDelete { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            BackupIntervalMinutes = 15;
            BackupRetentionCount = 30;
            AlwaysOnTop = true;
            RunAtStartup = false;
            ConfirmBeforeDelete = true;
        }
    }

    internal static class AppPaths
    {
        public static string Root
        {
            get
            {
                string overrideRoot = Environment.GetEnvironmentVariable("DESKNOTES_DATA_DIR");
                if (!string.IsNullOrWhiteSpace(overrideRoot))
                    return System.IO.Path.GetFullPath(overrideRoot);

                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return System.IO.Path.Combine(local, "DeskNotes");
            }
        }

        public static string NotesFile
        {
            get { return System.IO.Path.Combine(Root, "notes.json"); }
        }

        public static string SettingsFile
        {
            get { return System.IO.Path.Combine(Root, "settings.json"); }
        }

        public static string BackupDirectory
        {
            get { return System.IO.Path.Combine(Root, "Backups"); }
        }
    }
}
