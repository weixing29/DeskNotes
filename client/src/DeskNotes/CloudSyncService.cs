using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace DeskNotes
{
    internal sealed class CloudSyncService
    {
        private readonly CloudSessionStore sessionStore;
        private readonly CloudApi api;
        private readonly SynchronizationContext uiContext;
        private readonly object syncRoot = new object();
        private readonly Dictionary<string, DateTime> lastPushed = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly List<NoteData> pending = new List<NoteData>();
        private List<NoteData> inFlight;
        private CloudSession session;
        private DateTime? lastPull;
        private bool running;
        private string status = "未登录";

        internal CloudSyncService(string rootDirectory)
        {
            sessionStore = new CloudSessionStore(rootDirectory);
            api = new CloudApi();
            uiContext = SynchronizationContext.Current;
            session = sessionStore.Load();
            if(session!=null) {
                try {
                    if(string.IsNullOrWhiteSpace(session.ServerUrl)) {
                        if(CloudApi.IsOfficialServer) {session.ServerUrl=api.Endpoint;sessionStore.Save(session);}
                        else session=null;
                    } else if(!string.Equals(CloudApi.NormalizeServerUrl(session.ServerUrl),api.Endpoint,StringComparison.OrdinalIgnoreCase)) session=null;
                } catch {session=null;}
            }
            if(session!=null) {
                try {
                    string bound=System.IO.Path.Combine(rootDirectory,"bound-account.txt");
                    string boundServer=System.IO.Path.Combine(rootDirectory,"bound-server.txt");
                    if(System.IO.File.Exists(bound) && !string.Equals(System.IO.File.ReadAllText(bound).Trim(),session.Username,StringComparison.OrdinalIgnoreCase)) session=null;
                    if(session!=null && System.IO.File.Exists(boundServer) && !string.Equals(CloudApi.NormalizeServerUrl(System.IO.File.ReadAllText(boundServer).Trim()),api.Endpoint,StringComparison.OrdinalIgnoreCase))session=null;
                    if(session!=null){System.IO.File.WriteAllText(bound,session.Username);System.IO.File.WriteAllText(boundServer,api.Endpoint);}
                }catch{session=null;}
            }
            if (session != null)
                status = "已登录：" + session.Username;
        }

        internal event Action<string> StatusChanged;
        internal event Action<List<NoteData>> NotesPulled;

        internal UpdateInfo CheckDeviceUpdate(DeviceUpdateRequest device) {
            CloudSession current=session;
            if(current==null)return api.GetLatestVersion();
            try{UpdateInfo info=api.CheckDeviceUpdate(current.Token,device);if(info!=null)info.DeviceRegistered=true;return info;}
            catch(CloudApiException ex){if(ex.StatusCode==401 || ex.StatusCode==404)return api.GetLatestVersion();throw;}
        }

        internal bool IsLoggedIn { get { return session != null; } }
        internal string Username { get { return session == null ? string.Empty : session.Username; } }
        internal string Status { get { return status; } }

        internal AuthResponse Login(string username, string password)
        {
            AuthResponse response = api.Login(username, password);
            ApplySession(response);
            return response;
        }

        internal AuthResponse Register(string username, string password)
        {
            AuthResponse response = api.Register(username, password);
            ApplySession(response);
            return response;
        }

        internal void Logout()
        {
            CloudSession current = session;
            session = null;
            sessionStore.Clear();
            lastPushed.Clear();
            lastPull = null;
            SetStatus("未登录");
            if (current != null)
            {
                try { api.Logout(current.Token); }
                catch { }
            }
        }

        internal void QueueNotes(IEnumerable<NoteData> notes)
        {
            if (session == null || notes == null) return;
            lock (syncRoot)
            {
                foreach (NoteData note in notes)
                {
                    if (note == null || string.IsNullOrWhiteSpace(note.Id)) continue;
                    DateTime pushed;
                    if (lastPushed.TryGetValue(note.Id, out pushed) && note.ModifiedUtc <= pushed)
                        continue;

                    NoteData queued = Clone(note);
                    int index = pending.FindIndex(item => string.Equals(item.Id, note.Id, StringComparison.OrdinalIgnoreCase));
                    if (index >= 0)
                    {
                        if (pending[index].ModifiedUtc <= queued.ModifiedUtc)
                            pending[index] = queued;
                    }
                    else
                    {
                        pending.Add(queued);
                    }
                }
            }
            SyncNow();
        }

        internal void QueueDelete(string noteId)
        {
            if (session == null || string.IsNullOrWhiteSpace(noteId)) return;
            QueueNotes(new[]
            {
                new NoteData
                {
                    Id = noteId,
                    Text = string.Empty,
                    Rtf = string.Empty,
                    Deleted = true,
                    ModifiedUtc = DateTime.UtcNow,
                    CreatedUtc = DateTime.UtcNow,
                    Width = 340,
                    Height = 280,
                    Color = "Yellow",
                    FontSize = 11f
                }
            });
        }

        internal void SyncNow()
        {
            if (session == null) return;
            lock (syncRoot)
            {
                if (running) return;
                running = true;
            }
            SetStatus("正在同步…");
            Task.Run((Action)SyncWorker);
        }

        private void SyncWorker()
        {
            try
            {
                while (session != null)
                {
                    List<NoteData> batch = TakePending();
                    if (batch.Count > 0)
                    {
                        PushResponse pushed = api.Push(session.Token, batch);
                        List<NoteData> serverNotes = new List<NoteData>();
                        if (pushed != null && pushed.Results != null)
                        {
                            foreach (PushResult result in pushed.Results)
                            {
                                if (result == null || result.Note == null) continue;
                                lock (syncRoot) lastPushed[result.Id] = ParseTime(result.Note.ModifiedUtc) ?? DateTime.UtcNow;
                                serverNotes.Add(FromCloudNote(result.Note));
                            }
                        }
                        if (serverNotes.Count > 0)
                            PostNotes(serverNotes);
                        lock (syncRoot)
                        {
                            inFlight = null;
                        }
                    }

                    PullResponse pulled = api.Pull(session.Token, null);
                    if (pulled != null)
                    {
                        lastPull = ParseTime(pulled.ServerTime) ?? DateTime.UtcNow;
                        if (pulled.Notes != null && pulled.Notes.Count > 0)
                        {
                            List<NoteData> pulledNotes = new List<NoteData>();
                            foreach (CloudNote note in pulled.Notes)
                            { lock(syncRoot) { DateTime value=ParseTime(note.ModifiedUtc)??DateTime.MinValue; DateTime prior; if(!lastPushed.TryGetValue(note.Id,out prior) || value>prior) lastPushed[note.Id]=value; } pulledNotes.Add(FromCloudNote(note)); }
                            PostNotes(pulledNotes);
                        }
                    }

                    SetStatus("已同步 " + DateTime.Now.ToString("HH:mm:ss"));
                    lock (syncRoot)
                    {
                        if (pending.Count == 0)
                        {
                            running = false;
                            return;
                        }
                    }
                }
            }
            catch (CloudApiException ex)
            {
                RestorePending();
                if (ex.StatusCode == 401)
                {
                    session = null;
                    sessionStore.Clear();
                    SetStatus("登录已失效，请重新登录");
                }
                else
                {
                    SetStatus("同步失败：" + ex.Message);
                }
            }
            catch (Exception ex)
            {
                RestorePending();
                SetStatus("同步失败：" + ex.Message);
            }
            finally
            {
                lock (syncRoot)
                {
                    running = false;
                }
            }
        }

        private List<NoteData> TakePending()
        {
            lock (syncRoot)
            {
                List<NoteData> batch = pending.GetRange(0, Math.Min(100, pending.Count));
                pending.RemoveRange(0, batch.Count);
                inFlight = batch;
                return batch;
            }
        }

        private void RestorePending()
        {
            lock (syncRoot)
            {
                if (inFlight == null) return;
                foreach (NoteData note in inFlight)
                {
                    int index = pending.FindIndex(item => string.Equals(item.Id, note.Id, StringComparison.OrdinalIgnoreCase));
                    if (index >= 0)
                    {
                        if (pending[index].ModifiedUtc <= note.ModifiedUtc)
                            pending[index] = note;
                    }
                    else
                    {
                        pending.Add(note);
                    }
                }
                inFlight = null;
            }
        }

        private void ApplySession(AuthResponse response)
        {
            if (response == null || string.IsNullOrWhiteSpace(response.Token))
                throw new InvalidOperationException("服务器未返回有效令牌。");
            session = new CloudSession
            {
                Token = response.Token,
                ServerUrl = api.Endpoint,
                Username = response.User == null ? string.Empty : response.User.Username
            };
            sessionStore.Save(session);
            lastPushed.Clear();
            lastPull = null;
            SetStatus("已登录：" + session.Username);
            SyncNow();
        }

        private void SetStatus(string value)
        {
            status = value;
            Action<string> handler = StatusChanged;
            if (handler == null) return;
            if (uiContext != null)
                uiContext.Post(delegate { handler(value); }, null);
            else
                handler(value);
        }

        private void PostNotes(List<NoteData> notes)
        {
            Action<List<NoteData>> handler = NotesPulled;
            if (handler == null) return;
            if (uiContext != null)
                uiContext.Post(delegate { handler(notes); }, null);
            else
                handler(notes);
        }

        private static NoteData FromCloudNote(CloudNote note)
        {
            return new NoteData
            {
                Id = note.Id,
                SourceHash = note.SourceHash, Title = note.Title, Source = note.Source, Category = note.Category, CategoryLocked = note.CategoryLocked,
                Text = note.Text ?? string.Empty,
                Rtf = note.Rtf ?? string.Empty,
                X = note.X,
                Y = note.Y,
                Width = note.Width,
                Height = note.Height,
                Color = note.Color,
                FontSize = note.FontSize,
                CreatedUtc = ParseTime(note.CreatedUtc) ?? DateTime.UtcNow,
                ModifiedUtc = ParseTime(note.ModifiedUtc) ?? DateTime.UtcNow,
                Deleted = note.Deleted
            };
        }

        private static NoteData Clone(NoteData note)
        {
            return new NoteData
            {
                Id = note.Id,
                SourceHash = note.SourceHash, Title = note.Title, Source = note.Source, Category = note.Category, CategoryLocked = note.CategoryLocked,
                Text = note.Text,
                Rtf = note.Rtf,
                X = note.X,
                Y = note.Y,
                Width = note.Width,
                Height = note.Height,
                Color = note.Color,
                FontSize = note.FontSize,
                CreatedUtc = note.CreatedUtc,
                ModifiedUtc = note.ModifiedUtc,
                Deleted = note.Deleted
            };
        }

        private static DateTime? ParseTime(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            DateTimeOffset parsed;
            if (DateTimeOffset.TryParse(value, out parsed))
                return parsed.UtcDateTime;
            return null;
        }
    }
}
