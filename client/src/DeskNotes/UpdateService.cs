using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DeskNotes
{
    internal static class UpdateService
    {
        internal static Version CurrentVersion
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version; }
        }

        internal static UpdateInfo CheckForUpdate()
        {
            UpdateInfo info = new CloudApi().GetLatestVersion();
            if (info == null || string.IsNullOrWhiteSpace(info.Version))
                throw new InvalidOperationException("版本清单无效。");
            return info;
        }

        internal static bool IsNewer(UpdateInfo info)
        {
            Version latest;
            if (!Version.TryParse(info.Version, out latest))
                return false;
            return latest > CurrentVersion;
        }

        internal static bool HasUnseenPush(UpdateInfo info,string seenPushId)
        {
            return info!=null && IsNewer(info) && !string.IsNullOrWhiteSpace(info.PushId)
                && string.Equals(info.PushedVersion,info.Version,StringComparison.OrdinalIgnoreCase)
                && !string.Equals(info.PushId,seenPushId,StringComparison.OrdinalIgnoreCase);
        }

        internal static string DownloadAndPrepare(UpdateInfo info)
        {
            if (info == null) throw new ArgumentNullException("info");
            Uri uri;
            if (!Uri.TryCreate(info.Url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != new Uri(CloudApi.BaseUrl).Host)
                throw new InvalidOperationException("更新地址必须使用 HTTPS。");

            string tempRoot = Path.Combine(Path.GetTempPath(), "DeskNotes-Update-" + Guid.NewGuid().ToString("N"));
            string packageDir = Path.Combine(tempRoot, "package");
            Directory.CreateDirectory(packageDir);
            string zipPath = Path.Combine(tempRoot, "update.zip");

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent = "DeskNotes-Updater";
            request.Timeout = 60000;
            request.ReadWriteTimeout = 60000;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (input != null)
                    CopyStream(input, output);
            }

            if (string.IsNullOrWhiteSpace(info.Sha256) || info.Sha256.Length != 64) throw new InvalidOperationException("发布包缺少有效 SHA-256。");
            if (!string.IsNullOrWhiteSpace(info.Sha256))
            {
                string actual = ComputeSha256(zipPath);
                if (!string.Equals(actual, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("更新包 SHA-256 校验失败。");
            }

            string sourceExe = Path.Combine(packageDir, "DeskNotes.exe");
            using (ZipArchive zip=ZipFile.OpenRead(zipPath)) {
                ZipArchiveEntry candidate=null;
                foreach(ZipArchiveEntry entry in zip.Entries) {
                    if(!string.Equals(entry.Name,"DeskNotes.exe",StringComparison.OrdinalIgnoreCase))continue;
                    if(candidate!=null || entry.Length<=0 || entry.Length>128L*1024*1024)throw new InvalidOperationException("更新包中的可执行文件异常。");
                    candidate=entry;
                }
                if(candidate==null)throw new FileNotFoundException("更新包中未找到 DeskNotes.exe。");
                using(Stream input=candidate.Open())using(FileStream output=File.Create(sourceExe))CopyStream(input,output);
            }

            Version expected; if (!Version.TryParse(info.Version,out expected)) throw new InvalidOperationException("版本格式错误。");
            Version built=AssemblyName.GetAssemblyName(sourceExe).Version; if(built.Major!=expected.Major || built.Minor!=expected.Minor || Math.Max(0,built.Build)!=Math.Max(0,expected.Build)) throw new InvalidOperationException("发布包版本与清单不一致。");
            string targetExe = Process.GetCurrentProcess().MainModule.FileName;
            string scriptPath = Path.Combine(tempRoot, "Apply-Update.ps1");
            string cmdPath = Path.Combine(tempRoot, "Apply-Update.cmd");
            string script = BuildUpdaterScript(targetExe, sourceExe);
            File.WriteAllText(scriptPath, script, new UTF8Encoding(true));
            File.WriteAllText(cmdPath,
                "@echo off\r\npowershell.exe -NoProfile -ExecutionPolicy Bypass -File \"%~dp0Apply-Update.ps1\"\r\npause\r\n",
                new ASCIIEncoding());
            return scriptPath;
        }

        internal static void LaunchUpdater(string updaterPath)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + updaterPath + "\"",
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(updaterPath),
                UseShellExecute = false, CreateNoWindow = true
            });
        }

        private static string BuildUpdaterScript(string targetExe, string sourceExe)
        {
            return "$ErrorActionPreference = 'Stop'\r\n" +
                "$target = '" + targetExe.Replace("'", "''") + "'\r\n" +
                "$source = '" + sourceExe.Replace("'", "''") + "'\r\n" +
                "$deadline = (Get-Date).AddMinutes(2)\r\n" +
                "while (Get-Process -Id " + Process.GetCurrentProcess().Id + " -ErrorAction SilentlyContinue) {\r\n" +
                "  if ((Get-Date) -gt $deadline) { throw 'DeskNotes did not exit.' }\r\n" +
                "  Start-Sleep -Milliseconds 500\r\n" +
                "}\r\n" +
                "$backup = $target + '.previous-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')\r\n" +
                "$stage = $target + '.pending'\r\n" +
                "$log = Join-Path (Split-Path -Parent $target) 'update.log'\r\n" +
                "try {\r\n" +
                "  Copy-Item -LiteralPath $source -Destination $stage -Force\r\n" +
                "  [IO.File]::Replace($stage,$target,$backup)\r\n" +
                "  Add-Content -LiteralPath $log -Value ('Updated ' + (Get-Date -Format o))\r\n" +
                "  $newProc = Start-Process -FilePath $target -ArgumentList '--minimized' -WindowStyle Hidden -PassThru\r\n" +
                "  Start-Sleep -Seconds 3; if ($newProc.HasExited) { throw 'Updated client exited during startup.' }\r\n" +
                "} catch {\r\n" +
                "  Add-Content -LiteralPath $log -Value ('Update failed: ' + $_.Exception.GetType().Name)\r\n" +
                "  if (Test-Path -LiteralPath $backup) { Copy-Item -LiteralPath $backup -Destination $target -Force }\r\n" +
                "  if (Test-Path -LiteralPath $target) { Start-Process -FilePath $target -ArgumentList '--minimized' -WindowStyle Hidden }\r\n" +
                "  throw\r\n" +
                "}\r\n";
        }

        private static void CopyStream(Stream input, Stream output)
        {
            byte[] buffer = new byte[81920];
            int read; long bytes=0;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { bytes+=read; if(bytes>128L*1024*1024)throw new InvalidOperationException("更新包超过128MB限制。"); output.Write(buffer,0,read); }
        }

        private static string ComputeSha256(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash)
                    builder.Append(value.ToString("x2"));
                return builder.ToString();
            }
        }
    }
}
