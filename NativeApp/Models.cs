using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MohamedDownloader
{
    public class SegmentState
    {
        public long Start { get; set; }
        public long End { get; set; }
        public long Done { get; set; }
        [ScriptIgnore]
        public bool Active { get; set; }
    }

    public class HashBundle
    {
        public string Md5 { get; set; }
        public string Sha1 { get; set; }
        public string Sha256 { get; set; }
        public string Sha512 { get; set; }
    }

    public class DownloadItem
    {
        public int Id { get; set; }
        public string Url { get; set; }
        public string FinalUrl { get; set; }
        public string Kind { get; set; } // "file", "video", "torrent"
        public string Name { get; set; }
        public string CustomName { get; set; }
        public string Title { get; set; }
        public string ThumbUrl { get; set; }
        public string SaveDir { get; set; }
        public string FilePath { get; set; }
        public long TotalSize { get; set; }
        public long DoneBytes { get; set; }
        public long Speed { get; set; }
        public long UploadSpeed { get; set; }
        public int EtaSeconds { get; set; }
        public int Connections { get; set; }
        public int ActiveConnections { get; set; }
        public bool Resumable { get; set; }
        public bool Probed { get; set; }
        public string Status { get; set; } // "downloading", "queued", "paused", "completed", "error"
        public string Stage { get; set; }
        public string ErrorMessage { get; set; }
        public string Format { get; set; } // "best", "2160", "1080", "audio-mp3", "audio-flac", etc.
        public bool EmbedSubs { get; set; }
        public bool SponsorBlock { get; set; }
        public string TrimStart { get; set; }
        public string TrimEnd { get; set; }
        public string CookiesBrowser { get; set; }
        public string TorrentBase64 { get; set; }
        public string SelectFiles { get; set; }
        public string AriaGid { get; set; }
        public int Peers { get; set; }
        public int Seeds { get; set; }
        public int QueuePos { get; set; }
        public long AddedUnixMs { get; set; }
        public long FinishedUnixMs { get; set; }
        public Dictionary<string, string> Headers { get; set; }
        public List<SegmentState> Segments { get; set; }
        public HashBundle Hashes { get; set; }
        [ScriptIgnore]
        public bool IsHashing { get; set; }

        public DownloadItem()
        {
            Kind = "file";
            Status = "queued";
            Format = "best";
            TotalSize = -1;
            EtaSeconds = -1;
            Connections = 32;
            Segments = new List<SegmentState>();
            Headers = new Dictionary<string, string>();
        }

        public double ProgressPercent
        {
            get
            {
                if (Status == "completed") return 100.0;
                if (TotalSize > 0 && DoneBytes > 0)
                    return Math.Min(100.0, (double)DoneBytes * 100.0 / (double)TotalSize);
                return 0.0;
            }
        }
    }

    public class AppSettings
    {
        public string Language { get; set; }
        public string Theme { get; set; }
        public bool CompactMode { get; set; }
        public string IconStyle { get; set; } // "liquid" or "classic"
        public string DefaultDir { get; set; }
        public bool CategoryFolders { get; set; }
        public int DefaultConnections { get; set; }
        public int MaxConcurrent { get; set; }
        public int SpeedLimitKb { get; set; }
        public bool SeedTorrents { get; set; }
        public bool ClipboardMonitor { get; set; }
        public bool SoundEffects { get; set; }
        public bool StartWithWindows { get; set; }
        public string CookiesBrowser { get; set; }
        public bool SponsorBlockDefault { get; set; }
        public bool SchedulerEnabled { get; set; }
        public string SchedulerStart { get; set; }
        public string SchedulerStop { get; set; }
        public bool AutoStartCapture { get; set; }
        public string SortBy { get; set; }

        public AppSettings()
        {
            Language = "en";
            Theme = "cyber";
            IconStyle = "liquid";
            DefaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            CategoryFolders = false;
            DefaultConnections = 64;
            MaxConcurrent = 4;
            SpeedLimitKb = 0;
            SeedTorrents = false;
            ClipboardMonitor = true;
            SoundEffects = true;
            StartWithWindows = false;
            CookiesBrowser = "";
            SponsorBlockDefault = false;
            SchedulerEnabled = false;
            SchedulerStart = "02:00";
            SchedulerStop = "08:00";
            AutoStartCapture = true;
            SortBy = "newest";
        }
    }

    public class TorrentFileEntry
    {
        public int Index { get; set; }
        public string Path { get; set; }
        public long Size { get; set; }
        public bool Selected { get; set; }
    }

    public class VideoEntryInfo
    {
        public string Url { get; set; }
        public string Title { get; set; }
        public int Duration { get; set; }
        public bool Selected { get; set; }
    }

    public class AnalyzeResult
    {
        public string Url { get; set; }
        public string Kind { get; set; } // "file", "video", "torrent", "page"
        public string Name { get; set; }
        public string Title { get; set; }
        public string Uploader { get; set; }
        public string Site { get; set; }
        public string ThumbUrl { get; set; }
        public int Duration { get; set; }
        public long Size { get; set; }
        public bool Resumable { get; set; }
        public bool IsPlaylist { get; set; }
        public string InfoHash { get; set; }
        public string Error { get; set; }
        public List<int> Heights { get; set; }
        public List<TorrentFileEntry> TorrentFiles { get; set; }
        public List<VideoEntryInfo> PlaylistEntries { get; set; }
        public List<string> MissingTools { get; set; }

        public AnalyzeResult()
        {
            Size = -1;
            Heights = new List<int>();
            TorrentFiles = new List<TorrentFileEntry>();
            PlaylistEntries = new List<VideoEntryInfo>();
            MissingTools = new List<string>();
        }
    }

    public class StudioJob
    {
        public int Id { get; set; }
        public string InputPath { get; set; }
        public string OutputPath { get; set; }
        public string Preset { get; set; }
        public string Status { get; set; } // "running", "completed", "error"
        public int Progress { get; set; }
        public string Error { get; set; }
        public long OutputSize { get; set; }
    }

    public class SpiderLink
    {
        public string Url { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public bool Selected { get; set; }
    }

    public static class AppPaths
    {
        public static readonly string AppVersion = "2.1";
        public static readonly string RepoSlug = "mohamedbadawyp2-art/mohamed-downloader";
        public static readonly string NativeHostName = "com.mohamed.downloader";
        public static readonly string ExtensionId = "gmlcicdjdhhjendpmoedgmhfhegpebkk";

        public static string DataDir
        {
            get
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MohamedDownloader");
                if (!Directory.Exists(p)) Directory.CreateDirectory(p);
                return p;
            }
        }

        public static string ToolsDir
        {
            get
            {
                string p = Path.Combine(DataDir, "tools");
                if (!Directory.Exists(p)) Directory.CreateDirectory(p);
                return p;
            }
        }

        public static string DbFile { get { return Path.Combine(DataDir, "downloads.json"); } }
        public static string SettingsFile { get { return Path.Combine(DataDir, "settings.json"); } }
        public static string ComponentsManifestFile { get { return Path.Combine(ToolsDir, "components.json"); } }
    }

    public static class FormatUtil
    {
        public static JavaScriptSerializer CreateJson()
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            return js;
        }

        public static long NowMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        public static string FmtSize(long bytes)
        {
            if (bytes < 0) return "—";
            if (bytes == 0) return "0 B";
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            double v = bytes;
            int idx = 0;
            while (v >= 1024.0 && idx < units.Length - 1) { v /= 1024.0; idx++; }
            if (idx == 0) return string.Format("{0} B", bytes);
            if (v >= 100) return string.Format("{0:0} {1}", v, units[idx]);
            if (v >= 10) return string.Format("{0:0.0} {1}", v, units[idx]);
            return string.Format("{0:0.00} {1}", v, units[idx]);
        }

        public static string FmtSpeed(long bytesPerSec)
        {
            return bytesPerSec > 0 ? FmtSize(bytesPerSec) + "/s" : "0 B/s";
        }

        public static string FmtEta(int sec)
        {
            if (sec < 0) return "";
            if (sec >= 86400) return string.Format("{0}d {1}h", sec / 86400, (sec % 86400) / 3600);
            if (sec >= 3600) return string.Format("{0}h {1:00}m", sec / 3600, (sec % 3600) / 60);
            if (sec >= 60) return string.Format("{0}m {1:00}s", sec / 60, sec % 60);
            return string.Format("{0}s", sec);
        }

        public static string FmtDuration(int sec)
        {
            if (sec <= 0) return "";
            int h = sec / 3600, m = (sec % 3600) / 60, s = sec % 60;
            return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, s) : string.Format("{0}:{1:00}", m, s);
        }

        public static string SanitizeFileName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "download.bin";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (Array.IndexOf(invalid, c) >= 0 || c < 32) sb.Append('_');
                else sb.Append(c);
            }
            string res = sb.ToString().Trim().Trim('.');
            return string.IsNullOrEmpty(res) ? "download.bin" : res;
        }

        public static string UniqueFilePath(string dir, string fileName)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string safe = SanitizeFileName(fileName);
            string ext = Path.GetExtension(safe);
            string stem = Path.GetFileNameWithoutExtension(safe);
            string candidate = Path.Combine(dir, safe);
            int n = 1;
            while (File.Exists(candidate) || File.Exists(candidate + ".mdpart"))
            {
                candidate = Path.Combine(dir, string.Format("{0} ({1}){2}", stem, n++, ext));
            }
            return candidate;
        }

        public static string GetCategoryId(DownloadItem item)
        {
            if (item.Kind == "torrent") return "torrent";
            string ext = (Path.GetExtension(item.Name ?? "") ?? "").TrimStart('.').ToLowerInvariant();
            if (Array.IndexOf(new[] { "mp4", "mkv", "avi", "mov", "wmv", "webm", "flv", "ts", "m4v" }, ext) >= 0) return "video";
            if (Array.IndexOf(new[] { "mp3", "m4a", "flac", "wav", "aac", "ogg", "opus", "wma" }, ext) >= 0) return "audio";
            if (Array.IndexOf(new[] { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "epub", "csv", "rtf" }, ext) >= 0) return "document";
            if (Array.IndexOf(new[] { "zip", "rar", "7z", "gz", "tgz", "bz2", "xz", "tar", "zst" }, ext) >= 0) return "archive";
            if (Array.IndexOf(new[] { "exe", "msi", "msix", "apk", "deb", "dmg", "pkg", "jar" }, ext) >= 0) return "program";
            if (Array.IndexOf(new[] { "iso", "img", "vhd", "vhdx", "wim" }, ext) >= 0) return "disk";
            if (Array.IndexOf(new[] { "jpg", "jpeg", "png", "gif", "webp", "bmp", "svg", "ico" }, ext) >= 0) return "image";
            if (item.Kind == "video")
                return (item.Format ?? "").StartsWith("audio-") ? "audio" : "video";
            return "other";
        }

        public static string GetCategoryFolderName(string catId)
        {
            switch (catId)
            {
                case "video": return "Videos";
                case "audio": return "Music";
                case "document": return "Documents";
                case "archive": return "Compressed";
                case "program": return "Programs";
                case "disk": return "Disk Images";
                case "image": return "Pictures";
                case "torrent": return "Torrents";
                default: return "Others";
            }
        }

        public static void WriteMarkOfTheWeb(string filePath, string sourceUrl)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
                string content = "[ZoneTransfer]\r\nZoneId=3\r\n";
                if (!string.IsNullOrEmpty(sourceUrl) && sourceUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    content += "HostUrl=" + sourceUrl + "\r\n";
                File.WriteAllText(filePath + ":Zone.Identifier", content, Encoding.ASCII);
            }
            catch { }
        }
    }

    /// <summary>
    /// Pure C# Bencode Parser for instant .torrent file inspection & SHA-1 info_hash computation.
    /// </summary>
    public static class BencodeParser
    {
        private class Node
        {
            public object Value;
            public int Next;
            public int RawStart;
            public int RawEnd;
        }

        private static Node Decode(byte[] buf, int pos)
        {
            byte b = buf[pos];
            if (b == (byte)'i')
            {
                int end = Array.IndexOf(buf, (byte)'e', pos + 1);
                long num = long.Parse(Encoding.ASCII.GetString(buf, pos + 1, end - pos - 1));
                return new Node { Value = num, Next = end + 1, RawStart = pos, RawEnd = end + 1 };
            }
            if (b == (byte)'l')
            {
                var list = new List<Node>();
                int cur = pos + 1;
                while (buf[cur] != (byte)'e')
                {
                    Node item = Decode(buf, cur);
                    list.Add(item);
                    cur = item.Next;
                }
                return new Node { Value = list, Next = cur + 1, RawStart = pos, RawEnd = cur + 1 };
            }
            if (b == (byte)'d')
            {
                var dict = new Dictionary<string, Node>();
                int cur = pos + 1;
                while (buf[cur] != (byte)'e')
                {
                    Node k = Decode(buf, cur);
                    string key = Encoding.UTF8.GetString((byte[])k.Value);
                    Node v = Decode(buf, k.Next);
                    dict[key] = v;
                    cur = v.Next;
                }
                return new Node { Value = dict, Next = cur + 1, RawStart = pos, RawEnd = cur + 1 };
            }
            if (b >= (byte)'0' && b <= (byte)'9')
            {
                int colon = Array.IndexOf(buf, (byte)':', pos);
                int len = int.Parse(Encoding.ASCII.GetString(buf, pos, colon - pos));
                int start = colon + 1;
                byte[] slice = new byte[len];
                Buffer.BlockCopy(buf, start, slice, 0, len);
                return new Node { Value = slice, Next = start + len, RawStart = pos, RawEnd = start + len };
            }
            throw new InvalidDataException("Invalid .torrent bencode data");
        }

        private static string GetStr(Dictionary<string, Node> d, string k1, string k2)
        {
            if (k1 != null && d.ContainsKey(k1) && d[k1].Value is byte[])
                return Encoding.UTF8.GetString((byte[])d[k1].Value);
            if (k2 != null && d.ContainsKey(k2) && d[k2].Value is byte[])
                return Encoding.UTF8.GetString((byte[])d[k2].Value);
            return "";
        }

        public static AnalyzeResult ParseTorrentBytes(byte[] buf)
        {
            Node root = Decode(buf, 0);
            var rootDict = (Dictionary<string, Node>)root.Value;
            if (!rootDict.ContainsKey("info")) throw new InvalidDataException("Missing info dictionary");
            Node infoNode = rootDict["info"];
            var info = (Dictionary<string, Node>)infoNode.Value;

            string infoHash = "";
            using (var sha1 = SHA1.Create())
            {
                byte[] rawInfo = new byte[infoNode.RawEnd - infoNode.RawStart];
                Buffer.BlockCopy(buf, infoNode.RawStart, rawInfo, 0, rawInfo.Length);
                byte[] hashBytes = sha1.ComputeHash(rawInfo);
                var sb = new StringBuilder(40);
                foreach (byte x in hashBytes) sb.Append(x.ToString("x2"));
                infoHash = sb.ToString();
            }

            string name = GetStr(info, "name.utf-8", "name");
            if (string.IsNullOrEmpty(name)) name = "Torrent";

            var res = new AnalyzeResult
            {
                Kind = "torrent",
                Name = name,
                Title = name,
                InfoHash = infoHash
            };

            long total = 0;
            if (info.ContainsKey("files") && info["files"].Value is List<Node>)
            {
                var flist = (List<Node>)info["files"].Value;
                int idx = 1;
                foreach (Node fn in flist)
                {
                    var fd = (Dictionary<string, Node>)fn.Value;
                    long sz = fd.ContainsKey("length") ? (long)fd["length"].Value : 0;
                    total += sz;
                    var pathParts = new List<string>();
                    string pKey = fd.ContainsKey("path.utf-8") ? "path.utf-8" : "path";
                    if (fd.ContainsKey(pKey) && fd[pKey].Value is List<Node>)
                    {
                        foreach (Node pn in (List<Node>)fd[pKey].Value)
                        {
                            if (pn.Value is byte[]) pathParts.Add(Encoding.UTF8.GetString((byte[])pn.Value));
                        }
                    }
                    res.TorrentFiles.Add(new TorrentFileEntry
                    {
                        Index = idx++,
                        Path = string.Join("/", pathParts.ToArray()),
                        Size = sz,
                        Selected = true
                    });
                }
            }
            else
            {
                total = info.ContainsKey("length") ? (long)info["length"].Value : 0;
                res.TorrentFiles.Add(new TorrentFileEntry { Index = 1, Path = name, Size = total, Selected = true });
            }
            res.Size = total;
            return res;
        }
    }
}
