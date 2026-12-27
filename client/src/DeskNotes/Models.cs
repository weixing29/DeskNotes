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
        private static string selectedRoot;
        public static string BaseRoot {
            get {
                string overrideRoot=Environment.GetEnvironmentVariable("DESKNOTES_DATA_DIR");
                if(!string.IsNullOrWhiteSpace(overrideRoot)) return System.IO.Path.GetFullPath(overrideRoot);
                return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskNotes");
            }
        }
        public static bool OverrideRoot { get {return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKNOTES_DATA_DIR"));} }
        public static string ResolveProfile(string baseRoot,string id) {
            string root=System.IO.Path.GetFullPath(baseRoot);
            Guid parsed;
            if(string.IsNullOrWhiteSpace(id) || id=="default")return root;
            if(!Guid.TryParseExact(id,"N",out parsed))return root;
            return System.IO.Path.Combine(root,"Profiles",parsed.ToString("N"));
        }
        public static string Root {
            get {
                if(OverrideRoot)return BaseRoot;
                if(selectedRoot!=null)return selectedRoot;
                string id="default";
                try{string ptr=System.IO.Path.Combine(BaseRoot,"active-profile.txt");if(System.IO.File.Exists(ptr))id=System.IO.File.ReadAllText(ptr).Trim();}catch{}
                string resolved=ResolveProfile(BaseRoot,id);
                selectedRoot=System.IO.Directory.Exists(resolved)?resolved:BaseRoot;
                return selectedRoot;
            }
        }
        public static string ActiveProfileId {get {return string.Equals(Root,BaseRoot,StringComparison.OrdinalIgnoreCase)?"default":System.IO.Path.GetFileName(Root);}}
        public static void SetActiveProfile(string id) {
            if(OverrideRoot)throw new InvalidOperationException("自定义数据目录不支持切换资料库。");
            if(id!="default" && ResolveProfile(BaseRoot,id)==BaseRoot)throw new InvalidOperationException("资料库 ID 无效。");
            string ptr=System.IO.Path.Combine(BaseRoot,"active-profile.txt"),temp=ptr+"."+Guid.NewGuid().ToString("N")+".tmp";
            System.IO.File.WriteAllText(temp,id);
            if(System.IO.File.Exists(ptr))System.IO.File.Replace(temp,ptr,null);else System.IO.File.Move(temp,ptr);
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
