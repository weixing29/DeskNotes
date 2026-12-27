using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DeskNotes
{
    [DataContract]
    public sealed class LoginRequest
    {
        [DataMember(Name = "username")]
        public string Username { get; set; }

        [DataMember(Name = "password")]
        public string Password { get; set; }
    }

    [DataContract]
    public sealed class CloudNote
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
        public string CreatedUtc { get; set; }

        [DataMember(Name = "modifiedUtc")]
        public string ModifiedUtc { get; set; }

        [DataMember(Name = "deleted")]
        public bool Deleted { get; set; }
    }

    [DataContract]
    public sealed class PushRequest
    {
        [DataMember(Name = "notes")]
        public List<CloudNote> Notes { get; set; }
    }

    [DataContract]
    public sealed class CloudUser
    {
        [DataMember(Name = "id")]
        public int Id { get; set; }

        [DataMember(Name = "username")]
        public string Username { get; set; }

        [DataMember(Name = "createdAt")]
        public string CreatedAt { get; set; }

        [DataMember(Name = "lastLoginAt")]
        public string LastLoginAt { get; set; }
    }

    [DataContract]
    public sealed class AuthResponse
    {
        [DataMember(Name = "token")]
        public string Token { get; set; }

        [DataMember(Name = "expiresAt")]
        public string ExpiresAt { get; set; }

        [DataMember(Name = "user")]
        public CloudUser User { get; set; }
    }

    [DataContract]
    public sealed class PullResponse
    {
        [DataMember(Name = "notes")]
        public List<CloudNote> Notes { get; set; }

        [DataMember(Name = "serverTime")]
        public string ServerTime { get; set; }
    }

    [DataContract]
    public sealed class PushResult
    {
        [DataMember(Name = "id")]
        public string Id { get; set; }

        [DataMember(Name = "changed")]
        public bool Changed { get; set; }

        [DataMember(Name = "note")]
        public CloudNote Note { get; set; }
    }

    [DataContract]
    public sealed class PushResponse
    {
        [DataMember(Name = "results")]
        public List<PushResult> Results { get; set; }

        [DataMember(Name = "serverTime")]
        public string ServerTime { get; set; }
    }

    [DataContract]
    public sealed class DeviceUpdateRequest {
        [DataMember(Name = "deviceId")] public string DeviceId { get; set; }
        [DataMember(Name = "deviceName")] public string DeviceName { get; set; }
        [DataMember(Name = "installedVersion")] public string InstalledVersion { get; set; }
        [DataMember(Name = "seenPushId")] public string SeenPushId { get; set; }
    }

    [DataContract]
    public sealed class UpdateInfo
    {
        [DataMember(Name = "version")]
        public string Version { get; set; }
        public bool DeviceRegistered { get; set; }
        [DataMember(Name = "pushId")] public string PushId { get; set; }
        [DataMember(Name = "pushedAt")] public string PushedAt { get; set; }
        [DataMember(Name = "pushedVersion")] public string PushedVersion { get; set; }

        [DataMember(Name = "url")]
        public string Url { get; set; }

        [DataMember(Name = "sha256")]
        public string Sha256 { get; set; }

        [DataMember(Name = "notes")]
        public string Notes { get; set; }
    }
}
