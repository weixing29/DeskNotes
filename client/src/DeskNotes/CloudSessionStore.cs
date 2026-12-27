using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace DeskNotes
{
    [DataContract]
    public sealed class CloudSession
    {
        [DataMember(Name = "serverUrl", EmitDefaultValue=false)] public string ServerUrl { get; set; }

        [DataMember(Name = "token")]
        public string Token { get; set; }

        [DataMember(Name = "username")]
        public string Username { get; set; }
    }

    public sealed class CloudSessionStore
    {
        private readonly string filePath;

        public CloudSessionStore(string rootDirectory)
        {
            filePath = Path.Combine(rootDirectory, "cloud-session.bin");
        }

        public string FilePath { get { return filePath; } }

        public CloudSession Load()
        {
            try
            {
                if (!File.Exists(filePath)) return null;
                byte[] encrypted = File.ReadAllBytes(filePath);
                byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                using (MemoryStream stream = new MemoryStream(plain))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(CloudSession));
                    CloudSession session = (CloudSession)serializer.ReadObject(stream);
                    if (session == null || string.IsNullOrWhiteSpace(session.Token)) return null;
                    return session;
                }
            }
            catch
            {
                return null;
            }
        }

        public void Save(CloudSession session)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (string.IsNullOrWhiteSpace(session.Token)) throw new ArgumentException("Token is required.", "session");
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            byte[] plain;
            using (MemoryStream stream = new MemoryStream())
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(CloudSession));
                serializer.WriteObject(stream, session);
                plain = stream.ToArray();
            }
            byte[] encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            string temp = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(temp, encrypted);
            if (File.Exists(filePath))
                File.Replace(temp, filePath, null);
            else
                File.Move(temp, filePath);
        }

        public void Clear()
        {
            try
            {
                if (File.Exists(filePath)) File.Delete(filePath);
            }
            catch
            {
            }
        }
    }
}
