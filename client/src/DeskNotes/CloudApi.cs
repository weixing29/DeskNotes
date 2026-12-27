using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace DeskNotes
{
    public sealed class CloudApiException : Exception
    {
        public CloudApiException(string message, int statusCode)
            : base(message)
        {
            StatusCode = statusCode;
        }

        public int StatusCode { get; private set; }
    }

    public sealed class CloudApi
    {
        private readonly string endpoint;
        public CloudApi(){endpoint=BaseUrl;}
        public string Endpoint { get { return endpoint; } }
        public const string OfficialUrl="https://www.roxilingt.com/desknotes-api/";
        public static bool IsOfficialServer { get { return Uri.Compare(new Uri(BaseUrl),new Uri(OfficialUrl),UriComponents.HttpRequestUrl,UriFormat.SafeUnescaped,StringComparison.OrdinalIgnoreCase)==0; } }
        public static string NormalizeServerUrl(string supplied) {
            Uri uri;
            if(string.IsNullOrWhiteSpace(supplied))return OfficialUrl;
            if(!Uri.TryCreate(supplied.Trim(),UriKind.Absolute,out uri) || (uri.Scheme!=Uri.UriSchemeHttps && !(uri.Scheme==Uri.UriSchemeHttp && uri.IsLoopback)) ||
              !string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("云服务器须使用 HTTPS（本机回环开发环境可使用 HTTP），不能包含账号、查询参数或片段。");
            string url=uri.AbsoluteUri;return url.EndsWith("/")?url:url+"/";
        }
        public static string BaseUrl
        {
            get {
                string configured=Environment.GetEnvironmentVariable("DESKNOTES_API_URL");
                if(string.IsNullOrWhiteSpace(configured)) {
                    try{string path=Path.Combine(AppPaths.Root,"cloud-endpoint.txt");if(File.Exists(path))configured=File.ReadAllText(path).Trim();}catch{}
                }
                return NormalizeServerUrl(configured);
            }
        }

        public AuthResponse Login(string username, string password)
        {
            return Send<AuthResponse>("POST", "api/auth/login", new LoginRequest { Username = username, Password = password }, null);
        }

        public AuthResponse Register(string username, string password)
        {
            return Send<AuthResponse>("POST", "api/auth/register", new LoginRequest { Username = username, Password = password }, null);
        }

        public CloudUser Me(string token)
        {
            MeResponse response = Send<MeResponse>("GET", "api/auth/me", null, token);
            return response == null ? null : response.User;
        }

        public void Logout(string token)
        {
            Send<object>("POST", "api/auth/logout", null, token);
        }

        public PullResponse Pull(string token, DateTime? since)
        {
            string path = "api/sync/notes";
            if (since.HasValue)
                path += "?since=" + Uri.EscapeDataString(since.Value.ToUniversalTime().ToString("o"));
            return Send<PullResponse>("GET", path, null, token);
        }

        public PushResponse Push(string token, IEnumerable<NoteData> notes)
        {
            List<CloudNote> cloudNotes = new List<CloudNote>();
            foreach (NoteData note in notes)
                cloudNotes.Add(ToCloudNote(note));
            PushRequest request = new PushRequest { Notes = cloudNotes };
            return Send<PushResponse>("POST", "api/sync/notes", request, token);
        }

        private static CloudNote ToCloudNote(NoteData note)
        {
            return new CloudNote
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
                CreatedUtc = note.CreatedUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture),
                ModifiedUtc = note.ModifiedUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture),
                Deleted = note.Deleted
            };
        }

        public UpdateInfo GetLatestVersion()
        {
            return Send<UpdateInfo>("GET", "api/version/latest", null, null);
        }

        public UpdateInfo CheckDeviceUpdate(string token, DeviceUpdateRequest device)
        {
            return Send<UpdateInfo>("POST","api/update/check",device,token);
        }

        private T Send<T>(string method, string path, object body, string token)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(endpoint + path);
            request.Method = method;
            request.AllowAutoRedirect = false;
            request.Timeout = 20000;
            request.ReadWriteTimeout = 20000;
            request.UserAgent = "DeskNotes/1.4";
            request.Accept = "application/json";
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;

            if (body != null)
            {
                byte[] payload = Serialize(body);
                request.ContentType = "application/json; charset=utf-8";
                request.ContentLength = payload.Length;
                using (Stream stream = request.GetRequestStream())
                    stream.Write(payload, 0, payload.Length);
            }

            try
            {
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                {
                    if (stream == null) return default(T);
                    return Deserialize<T>(stream);
                }
            }
            catch (WebException ex)
            {
                string message = ex.Message;
                if (ex.Response != null)
                {
                    using (Stream stream = ex.Response.GetResponseStream())
                    {
                        if (stream != null)
                        {
                            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                            {
                                string text = reader.ReadToEnd();
                                message = ExtractError(text) ?? message;
                            }
                        }
                    }
                }
                int status = ex.Response == null ? 0 : (int)((HttpWebResponse)ex.Response).StatusCode;
                throw new CloudApiException(message, status);
            }
        }

        private static byte[] Serialize(object value)
        {
            using (MemoryStream stream = new MemoryStream())
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(value.GetType());
                serializer.WriteObject(stream, value);
                return stream.ToArray();
            }
        }

        private static T Deserialize<T>(Stream stream)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            return (T)serializer.ReadObject(stream);
        }

        private static string ExtractError(string json)
        {
            try
            {
                using (MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ErrorResponse));
                    ErrorResponse response = (ErrorResponse)serializer.ReadObject(stream);
                    return response == null ? null : response.Error;
                }
            }
            catch
            {
                return null;
            }
        }

        [DataContract]
        private sealed class ErrorResponse
        {
            [DataMember(Name = "error")]
            public string Error { get; set; }
        }

        [DataContract]
        private sealed class MeResponse
        {
            [DataMember(Name = "user")]
            public CloudUser User { get; set; }
        }
    }
}
