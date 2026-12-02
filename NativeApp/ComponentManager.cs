using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MohamedDownloader
{
    public class ComponentStatus
    {
        public string Name { get; set; }
        public string Title { get; set; }
        public string PurposeAr { get; set; }
        public string PurposeEn { get; set; }
        public string ExeName { get; set; }
        public string FullPath { get; set; }
        public bool Installed { get; set; }
        public bool Verified { get; set; }
        public bool Tampered { get; set; }
        public bool Busy { get; set; }
        public int Progress { get; set; }
        public string Version { get; set; }
        public string Sha256 { get; set; }
        public string Error { get; set; }
        public int ApproxMb { get; set; }
    }

    public static class ComponentManager
    {
        private static readonly Dictionary<string, bool> BusyMap = new Dictionary<string, bool>();
        private static readonly Dictionary<string, int> ProgMap = new Dictionary<string, int>();
        private static readonly Dictionary<string, string> ErrMap = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> VerCache = new Dictionary<string, string>();
        private static Dictionary<string, string> RecordedHashes = new Dictionary<string, string>();

        static ComponentManager()
        {
            LoadManifest();
        }

        private static void LoadManifest()
        {
            try
            {
                if (File.Exists(AppPaths.ComponentsManifestFile))
                {
                    var js = FormatUtil.CreateJson();
                    var d = js.Deserialize<Dictionary<string, string>>(File.ReadAllText(AppPaths.ComponentsManifestFile, Encoding.UTF8));
                    if (d != null) RecordedHashes = d;
                }
            }
            catch { }
        }

        private static void SaveManifest()
        {
            try
            {
                var js = FormatUtil.CreateJson();
                File.WriteAllText(AppPaths.ComponentsManifestFile, js.Serialize(RecordedHashes), Encoding.UTF8);
            }
            catch { }
        }

        public static string ComputeFileSha256(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                using (var sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(fs);
                    var sb = new StringBuilder(64);
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        /// <summary>
        /// Resolves tool binary path in %LOCALAPPDATA%\MohamedDownloader\tools,
        /// importing/seeding from existing local tools if present, or system PATH.
        /// </summary>
        public static string ResolveToolExe(string exeName)
        {
            string own = Path.Combine(AppPaths.ToolsDir, exeName);
            if (File.Exists(own)) return own;

            // Check if already downloaded in sibling %LOCALAPPDATA%\BadawysDownloader\tools to save 450MB bandwidth
            string sibling = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BadawysDownloader", "tools", exeName);
            if (File.Exists(sibling))
            {
                try
                {
                    File.Copy(sibling, own, true);
                    string hash = ComputeFileSha256(own);
                    if (!string.IsNullOrEmpty(hash))
                    {
                        RecordedHashes[exeName.ToLowerInvariant()] = hash;
                        SaveManifest();
                    }
                    return own;
                }
                catch { return sibling; }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string c = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(c)) return c;
                }
                catch { }
            }
            return null;
        }

        private static string GetToolVersion(string path, string arg)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
            if (VerCache.ContainsKey(path)) return VerCache[path];
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = path,
                    Arguments = arg,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    string line = p.StandardOutput.ReadLine() ?? "";
                    p.WaitForExit(3000);
                    if (line.Length > 42) line = line.Substring(0, 42);
                    VerCache[path] = line.Trim();
                    return VerCache[path];
                }
            }
            catch { return "Installed"; }
        }

        public static List<ComponentStatus> GetAllStatuses()
        {
            var defs = new[]
            {
                new { Name = "yt-dlp", Title = "yt-dlp Video Engine", Exe = "yt-dlp.exe", Arg = "--version", Mb = 23,
                      Ar = "تحميل الفيديوهات وقوائم التشغيل من يوتيوب و1800+ موقع وبث HLS/DASH",
                      En = "YouTube, TikTok, X & 1,800+ video sites + HLS/DASH streams" },
                new { Name = "ffmpeg", Title = "FFmpeg & FFprobe", Exe = "ffmpeg.exe", Arg = "-version", Mb = 165,
                      Ar = "دمج الفيديو والصوت 4K/8K، قص المقاطع، واستوديو تحويل وضغط الميديا",
                      En = "4K/8K muxing, clip trimming, MP3/FLAC conversion & Media Studio" },
                new { Name = "deno", Title = "Deno Runtime", Exe = "deno.exe", Arg = "--version", Mb = 93,
                      Ar = "فك تشفير كل جودات يوتيوب العالية ومعدلات البت الكاملة",
                      En = "Unlocks all encrypted YouTube high-bitrate formats" },
                new { Name = "aria2", Title = "aria2c Torrent Engine", Exe = "aria2c.exe", Arg = "--version", Mb = 6,
                      Ar = "محرك التورنت وروابط الـ Magnet السريع مع DHT وPEX وتراكرز إضافية",
                      En = "BitTorrent & Magnet engine with DHT, PEX & Turbo Trackers" }
            };

            // Also ensure ffprobe is copied if ffmpeg gets resolved
            ResolveToolExe("ffprobe.exe");

            var list = new List<ComponentStatus>();
            foreach (var d in defs)
            {
                string full = ResolveToolExe(d.Exe);
                bool busy = BusyMap.ContainsKey(d.Name) && BusyMap[d.Name];
                int prog = ProgMap.ContainsKey(d.Name) ? ProgMap[d.Name] : 0;
                string err = ErrMap.ContainsKey(d.Name) ? ErrMap[d.Name] : "";
                string sha = "";
                bool verified = false;
                bool tampered = false;

                if (!string.IsNullOrEmpty(full) && !busy)
                {
                    sha = ComputeFileSha256(full);
                    string key = d.Exe.ToLowerInvariant();
                    if (!RecordedHashes.ContainsKey(key) && !string.IsNullOrEmpty(sha))
                    {
                        RecordedHashes[key] = sha;
                        SaveManifest();
                    }
                    if (RecordedHashes.ContainsKey(key))
                    {
                        verified = string.Equals(RecordedHashes[key], sha, StringComparison.OrdinalIgnoreCase);
                        tampered = !verified;
                    }
                }

                list.Add(new ComponentStatus
                {
                    Name = d.Name,
                    Title = d.Title,
                    PurposeAr = d.Ar,
                    PurposeEn = d.En,
                    ExeName = d.Exe,
                    FullPath = full ?? "",
                    Installed = !string.IsNullOrEmpty(full) && !tampered,
                    Verified = verified,
                    Tampered = tampered,
                    Busy = busy,
                    Progress = prog,
                    Version = (!string.IsNullOrEmpty(full) && !busy) ? GetToolVersion(full, d.Arg) : "",
                    Sha256 = sha.Length >= 16 ? sha.Substring(0, 16) + "…" : sha,
                    Error = err,
                    ApproxMb = d.Mb
                });
            }
            return list;
        }

        public static Task InstallOrUpdateAsync(string toolName, Action onProgress)
        {
            return Task.Run(() =>
            {
                BusyMap[toolName] = true;
                ProgMap[toolName] = 2;
                ErrMap[toolName] = "";
                if (onProgress != null) onProgress();

                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                    if (toolName == "yt-dlp")
                    {
                        string dest = Path.Combine(AppPaths.ToolsDir, "yt-dlp.exe");
                        DownloadDirect("https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe", dest, p =>
                        {
                            ProgMap[toolName] = p;
                            if (onProgress != null) onProgress();
                        });
                        RecordedHashes["yt-dlp.exe"] = ComputeFileSha256(dest);
                        VerCache.Remove(dest);
                        SaveManifest();
                    }
                    else if (toolName == "deno")
                    {
                        string zipPath = Path.Combine(AppPaths.ToolsDir, "deno_tmp.zip");
                        DownloadDirect("https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip", zipPath, p =>
                        {
                            ProgMap[toolName] = p;
                            if (onProgress != null) onProgress();
                        });
                        ExtractExeFromZip(zipPath, "deno.exe", Path.Combine(AppPaths.ToolsDir, "deno.exe"));
                        File.Delete(zipPath);
                        RecordedHashes["deno.exe"] = ComputeFileSha256(Path.Combine(AppPaths.ToolsDir, "deno.exe"));
                        SaveManifest();
                    }
                    else if (toolName == "aria2")
                    {
                        string zipPath = Path.Combine(AppPaths.ToolsDir, "aria2_tmp.zip");
                        DownloadDirect("https://github.com/aria2/aria2/releases/download/release-1.37.0/aria2-1.37.0-win-64bit-build1.zip", zipPath, p =>
                        {
                            ProgMap[toolName] = p;
                            if (onProgress != null) onProgress();
                        });
                        ExtractExeFromZip(zipPath, "aria2c.exe", Path.Combine(AppPaths.ToolsDir, "aria2c.exe"));
                        File.Delete(zipPath);
                        RecordedHashes["aria2c.exe"] = ComputeFileSha256(Path.Combine(AppPaths.ToolsDir, "aria2c.exe"));
                        SaveManifest();
                    }
                    else if (toolName == "ffmpeg")
                    {
                        string zipPath = Path.Combine(AppPaths.ToolsDir, "ffmpeg_tmp.zip");
                        DownloadDirect("https://github.com/BtbN/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip", zipPath, p =>
                        {
                            ProgMap[toolName] = p;
                            if (onProgress != null) onProgress();
                        });
                        ExtractExeFromZip(zipPath, "ffmpeg.exe", Path.Combine(AppPaths.ToolsDir, "ffmpeg.exe"));
                        ExtractExeFromZip(zipPath, "ffprobe.exe", Path.Combine(AppPaths.ToolsDir, "ffprobe.exe"));
                        File.Delete(zipPath);
                        RecordedHashes["ffmpeg.exe"] = ComputeFileSha256(Path.Combine(AppPaths.ToolsDir, "ffmpeg.exe"));
                        RecordedHashes["ffprobe.exe"] = ComputeFileSha256(Path.Combine(AppPaths.ToolsDir, "ffprobe.exe"));
                        SaveManifest();
                    }
                    BusyMap[toolName] = false;
                    ProgMap[toolName] = 100;
                }
                catch (Exception ex)
                {
                    BusyMap[toolName] = false;
                    ErrMap[toolName] = ex.Message;
                }
                if (onProgress != null) onProgress();
            });
        }

        private static void DownloadDirect(string url, string destPath, Action<int> onPct)
        {
            string tmp = destPath + ".dl";
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "MohamedDownloader/" + AppPaths.AppVersion;
            req.AllowAutoRedirect = true;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var rs = resp.GetResponseStream())
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long total = resp.ContentLength;
                long done = 0;
                byte[] buf = new byte[65536];
                int n;
                int lastP = -1;
                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, n);
                    done += n;
                    if (total > 0)
                    {
                        int p = (int)(done * 100 / total);
                        if (p != lastP) { lastP = p; onPct(p); }
                    }
                }
            }
            if (File.Exists(destPath)) File.Delete(destPath);
            File.Move(tmp, destPath);
        }

        private static void ExtractExeFromZip(string zipPath, string exeName, string destPath)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.Equals(entry.Name, exeName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(destPath)) File.Delete(destPath);
                        entry.ExtractToFile(destPath, true);
                        return;
                    }
                }
            }
            throw new FileNotFoundException("Could not find " + exeName + " in archive");
        }
    }
}
