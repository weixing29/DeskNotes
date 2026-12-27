using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DeskNotes
{
    internal static class SelfTest
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length==2 && args[0]=="--classify") { var store=new StorageService(args[1]); var data=store.LoadData(); foreach(var note in data.Notes) NoteClassifier.Apply(note); store.SaveData(data); Console.WriteLine("CLASSIFY OK " + data.Notes.Count); foreach(var group in System.Linq.Enumerable.GroupBy(System.Linq.Enumerable.Where(data.Notes,n=>!n.Deleted),n=>n.Category)) Console.WriteLine(group.Key+" "+System.Linq.Enumerable.Count(group)); return 0; }
            string root = Path.Combine(Path.GetTempPath(), "DeskNotes-SelfTest-" + Guid.NewGuid().ToString("N"));
            try
            {
                Run(root,Array.IndexOf(args,"--headless")>=0);
                Console.WriteLine("SELF-TEST PASS");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELF-TEST FAIL: " + ex);
                return 1;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                }
                catch
                {
                }
            }
        }

        private static void Run(string root,bool headless)
        {
            Directory.CreateDirectory(root);
            Assert(CloudApi.NormalizeServerUrl("https://example.invalid/notes")=="https://example.invalid/notes/","Self-host endpoint normalization failed");
            Assert(CloudApi.NormalizeServerUrl("http://127.0.0.1:8777")=="http://127.0.0.1:8777/","Loopback self-host failed");
            bool badEndpoint=false;try{CloudApi.NormalizeServerUrl("http://example.invalid");}catch(ArgumentException){badEndpoint=true;}Assert(badEndpoint,"Insecure public endpoint accepted");
            badEndpoint=false;try{CloudApi.NormalizeServerUrl("https://user:abc@example.invalid/");}catch(ArgumentException){badEndpoint=true;}Assert(badEndpoint,"Credentials embedded in endpoint accepted");
            var next=new UpdateInfo{Version="99.1.0",PushId="test-push-a",PushedVersion="99.1.0"};
            Assert(UpdateService.HasUnseenPush(next,""),"New admin push was not recognized");
            Assert(!UpdateService.HasUnseenPush(next,"test-push-a"),"Duplicate admin push would notify twice");
            next.PushedVersion="99.0.0"; Assert(!UpdateService.HasUnseenPush(next,""),"Old push triggered for newer unpushed version");
            next.PushedVersion=next.Version;next.PushId=null; Assert(!UpdateService.HasUnseenPush(next,""),"Unpushed release should not notify");
            string profileA=AppPaths.ResolveProfile(root,Guid.NewGuid().ToString("N"));
            string profileB=AppPaths.ResolveProfile(root,Guid.NewGuid().ToString("N"));
            Assert(profileA!=profileB && AppPaths.ResolveProfile(root,"../../other")==root,"Profile ID path isolation failed");
            var storeA=new StorageService(profileA);var storeB=new StorageService(profileB);
            var a=new StoredData();a.Notes.Add(new NoteData{Id="same-note-id",Text="Synthetic account A",Width=340,Height=280,CreatedUtc=DateTime.UtcNow,ModifiedUtc=DateTime.UtcNow});
            var b=new StoredData();b.Notes.Add(new NoteData{Id="same-note-id",Text="Synthetic account B",Width=340,Height=280,CreatedUtc=DateTime.UtcNow,ModifiedUtc=DateTime.UtcNow});
            storeA.SaveData(a);storeB.SaveData(b);
            Assert(storeA.LoadData().Notes[0].Text=="Synthetic account A" && storeB.LoadData().Notes[0].Text=="Synthetic account B","Local notes crossed profile boundary");
            new CloudSessionStore(profileA).Save(new CloudSession{Token="synthetic-session-token",Username="account-a",ServerUrl=CloudApi.BaseUrl});
            File.WriteAllText(Path.Combine(profileA,"bound-account.txt"),"account-b");
            Assert(!new CloudSyncService(profileA).IsLoggedIn,"Mismatched account session accepted");
            File.WriteAllText(Path.Combine(profileA,"bound-account.txt"),"account-a");
            File.WriteAllText(Path.Combine(profileA,"bound-server.txt"),"https://example.invalid/notes/");
            Assert(!new CloudSyncService(profileA).IsLoggedIn,"Mismatched server session accepted");
            var privateNote=new NoteData{Text="example password",Title="Test",Source="Obsidian"};
            NoteClassifier.Apply(privateNote);
            Assert(privateNote.Category=="账户与安全","Private category not assigned");
            var opaque=new NoteData{Text="SampleAbc987xyzDEF123456789012345 extra",Category="开发与服务器",CategoryLocked=true};
            Assert(NoteClassifier.IsSensitive(opaque) && NoteClassifier.DisplayTitle(opaque)=="私密笔记","Opaque private title was not hidden");
            NoteClassifier.Apply(opaque); Assert(opaque.Category=="开发与服务器","Locked category overwritten");
            var solar=new NoteData{Text="OPV 光伏 薄膜",Title="新能源"};
            NoteClassifier.Apply(solar); Assert(solar.Category=="OPV光伏与新能源","Topic classification failed");
            solar.Category="项目与待办";solar.CategoryLocked=true;NoteClassifier.Apply(solar);Assert(solar.Category=="项目与待办","Manual category overwritten");
            StorageService storage = new StorageService(root);
            storage.EnsureDirectories();

            StoredData data = new StoredData();
            data.Notes.Add(new NoteData
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = "first note",
                X = 10,
                Y = 20,
                Width = 340,
                Height = 280,
                Color = "Sky",
                FontSize = 12f,
                CreatedUtc = DateTime.UtcNow,
                ModifiedUtc = DateTime.UtcNow
            });

            storage.SaveData(data);
            StoredData loaded = storage.LoadData();
            Assert(loaded.Notes.Count == 1, "Saved note count was not preserved.");
            Assert(loaded.Notes[0].Text == "first note", "Saved note text was not preserved.");
            Assert(loaded.Notes[0].Color == "Sky", "Saved note color was not preserved.");

            string firstBackup = storage.CreateBackup(data, 2);
            Thread.Sleep(30);
            data.Notes[0].Text = "second note";
            storage.SaveData(data);
            string secondBackup = storage.CreateBackup(data, 2);
            Thread.Sleep(30);
            data.Notes[0].Text = "third note";
            storage.SaveData(data);
            string thirdBackup = storage.CreateBackup(data, 2);

            Assert(File.Exists(secondBackup) && File.Exists(thirdBackup), "Expected recent backups were not created.");
            Assert(!File.Exists(firstBackup), "Oldest backup was not removed by retention.");
            Assert(storage.GetBackups().Count == 2, "Backup retention count is incorrect.");

            AppSettings settings = new AppSettings
            {
                BackupIntervalMinutes = 5,
                BackupRetentionCount = 7,
                AlwaysOnTop = false,
                RunAtStartup = true,
                ConfirmBeforeDelete = false
            };
            storage.SaveSettings(settings);
            AppSettings loadedSettings = storage.LoadSettings();
            Assert(loadedSettings.BackupIntervalMinutes == 5, "Backup interval setting was not preserved.");
            Assert(loadedSettings.BackupRetentionCount == 7, "Backup retention setting was not preserved.");
            Assert(!loadedSettings.AlwaysOnTop, "Top-most setting was not preserved.");
            Assert(loadedSettings.RunAtStartup, "Startup setting was not preserved.");
            Assert(!loadedSettings.ConfirmBeforeDelete, "Delete confirmation setting was not preserved.");

            File.WriteAllText(storage.NotesFile, "this is not valid json");
            StoredData recovered = storage.LoadData();
            Assert(recovered.Notes[0].Text == "third note", "Corrupt data was not recovered from the latest backup.");
            Assert(!string.IsNullOrEmpty(StorageService.LastRecoveryMessage), "Recovery message was not recorded.");

            string imageRtf = headless ? CreateEmbeddedImageRtf() : CreateImageRtf();
            Assert(imageRtf.Contains("pict"), "Clipboard image paste did not produce an RTF picture.");
            recovered.Notes.Add(new NoteData
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = "image note",
                Rtf = imageRtf,
                X = 40,
                Y = 50,
                Width = 340,
                Height = 280,
                Color = "Mint",
                FontSize = 11f,
                CreatedUtc = DateTime.UtcNow,
                ModifiedUtc = DateTime.UtcNow
            });
            storage.SaveData(recovered);
            StoredData imageData = storage.LoadData();
            Assert(imageData.Notes.Count == 2, "Image note was not saved.");
            Assert(imageData.Notes[1].Rtf.Contains("pict"), "Image RTF was not preserved in notes.json.");

            string imageBackup = storage.CreateBackup(imageData, 5);
            string backupError;
            StoredData restoredImageData = storage.TryLoadBackup(imageBackup, out backupError);
            Assert(restoredImageData != null, "Image backup could not be loaded: " + backupError);
            Assert(restoredImageData.Notes[1].Rtf.Contains("pict"), "Image RTF was not preserved in backup.");

            if(!headless) using (RichTextBox restoredEditor = new RichTextBox())
            {
                restoredEditor.Rtf = restoredImageData.Notes[1].Rtf;
                Assert(restoredEditor.Rtf.Contains("pict"), "Image RTF could not be rendered after restore.");
            }

            string error;
            StoredData invalid = storage.TryLoadBackup(Path.Combine(root, "missing.json"), out error);
            Assert(invalid == null && !string.IsNullOrEmpty(error), "Invalid backup handling failed.");

            string[] tempFiles = Directory.GetFiles(root, "*.tmp", SearchOption.AllDirectories);
            Assert(tempFiles.Length == 0, "Atomic-write temporary files were left behind.");

            if(!headless) using (SettingsDialog dialog = new SettingsDialog(new AppSettings()))
            {
                AppSettings dialogSettings = dialog.ResultSettings;
                Assert(dialogSettings.BackupIntervalMinutes == 15, "Settings dialog default interval is incorrect.");
                Assert(dialogSettings.BackupRetentionCount == 30, "Settings dialog default retention is incorrect.");
                Assert(dialogSettings.AlwaysOnTop, "Settings dialog default top-most value is incorrect.");
            }

            AppSettings custom = new AppSettings
            {
                BackupIntervalMinutes = 3,
                BackupRetentionCount = 9,
                AlwaysOnTop = false,
                RunAtStartup = true,
                ConfirmBeforeDelete = false
            };
            if(!headless) using (SettingsDialog dialog = new SettingsDialog(custom))
            {
                AppSettings dialogSettings = dialog.ResultSettings;
                Assert(dialogSettings.BackupIntervalMinutes == 3, "Settings dialog did not preserve interval.");
                Assert(dialogSettings.BackupRetentionCount == 9, "Settings dialog did not preserve retention.");
                Assert(!dialogSettings.AlwaysOnTop, "Settings dialog did not preserve top-most value.");
                Assert(dialogSettings.RunAtStartup, "Settings dialog did not preserve startup value.");
                Assert(!dialogSettings.ConfirmBeforeDelete, "Settings dialog did not preserve delete confirmation.");
            }

            CloudSessionStore sessionStore = new CloudSessionStore(root);
            sessionStore.Save(new CloudSession { Token = "test-token", Username = "alice" });
            CloudSession loadedSession = sessionStore.Load();
            Assert(loadedSession != null && loadedSession.Token == "test-token", "Cloud session was not preserved.");
            Assert(loadedSession.Username == "alice", "Cloud session username was not preserved.");
            sessionStore.Clear();
            Assert(sessionStore.Load() == null, "Cloud session was not cleared.");
            if(headless)return;
            string oldRoot=Environment.GetEnvironmentVariable("DESKNOTES_DATA_DIR");
            string isolated=Path.Combine(root,"close-test"); Environment.SetEnvironmentVariable("DESKNOTES_DATA_DIR",isolated);
            try {
                using(var context=new TrayApplicationContext(true)) {
                    context.NewNote();
                    var field=typeof(TrayApplicationContext).GetField("noteWindows",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    var windows=(System.Collections.Generic.List<NoteWindow>)field.GetValue(context);
                    var window=windows[0];
                    var versionLabel=(Label)typeof(NoteWindow).GetField("titleLabel",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(window);
                    Assert(versionLabel.Text.Contains(UpdateService.CurrentVersion.ToString(3)),"Sticky note version not visible");
                    var menu=(ContextMenuStrip)typeof(TrayApplicationContext).GetField("trayMenu",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(context);
                    Assert(menu.Items[0].Text.Contains(UpdateService.CurrentVersion.ToString(3)),"Tray version not visible");
                    var button=(Button)typeof(NoteWindow).GetField("deleteButton",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(window);
                    button.PerformClick();
                    Assert(!window.Visible && !window.IsDisposed && !window.Data.Deleted,"X did not hide safely");
                    window.Show();window.Close();
                    Assert(!window.Visible && !window.IsDisposed && !window.Data.Deleted,"Alt-F4/system close did not hide safely");
                    var testData=new StorageService(isolated).LoadData();
                    Assert(testData.Notes.Exists(n=>n.Id==window.Data.Id && !n.Deleted),"Hidden note not safely persisted");
                    window.ForceClose();
                }
                string idPath=Path.Combine(isolated,"device-id.txt");
                string firstId=File.ReadAllText(idPath);
                Guid parsedId;Assert(Guid.TryParse(firstId,out parsedId),"Device ID invalid");
                using(var context2=new TrayApplicationContext(true)){}
                Assert(File.ReadAllText(idPath)==firstId,"Device ID changed on restart");
                File.WriteAllText(Path.Combine(isolated,"device-owner.txt"),"qa-other-computer");
                using(var context3=new TrayApplicationContext(true)){}
                Assert(File.ReadAllText(idPath)!=firstId,"Copied device data did not generate a distinct ID");
            } finally { Environment.SetEnvironmentVariable("DESKNOTES_DATA_DIR",oldRoot); }

        }

        private static string CreateEmbeddedImageRtf()
        {
            using(var img=new Bitmap(16,16))
            using(var mem=new MemoryStream()){
                using(var g=Graphics.FromImage(img))g.Clear(Color.Gold);
                img.Save(mem,System.Drawing.Imaging.ImageFormat.Png);
                return "{\\rtf1\\ansi{\\pict\\pngblip\\picw16\\pich16 "+BitConverter.ToString(mem.ToArray()).Replace("-","")+"}}";
            }
        }

        private static string CreateImageRtf()
        {
            IDataObject original = null;
            try
            {
                original = Clipboard.GetDataObject();
                using (Bitmap bitmap = new Bitmap(32, 24))
                {
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.FromArgb(70, 160, 220));
                        using (Pen pen = new Pen(Color.White, 2))
                        {
                            graphics.DrawRectangle(pen, 3, 3, 26, 18);
                        }
                    }
                    Clipboard.SetImage(bitmap);
                    using (RichTextBox editor = new RichTextBox())
                    {
                        editor.Paste();
                        return editor.Rtf;
                    }
                }
            }
            finally
            {
                try
                {
                    if (original != null)
                        Clipboard.SetDataObject(original, true, 10, 100);
                    else
                        Clipboard.Clear();
                }
                catch
                {
                }
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
