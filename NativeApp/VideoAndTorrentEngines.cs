using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MohamedDownloader
{
    public static class VideoEngine
    {
        private static readonly Regex VideoSiteRegex = new Regex(
            @"^https?://([a-z0-9-]+\.)*(youtube\.com/(watch|shorts/|playlist|live/)|youtu\.be/|vimeo\.com/|dailymotion\.com/|tiktok\.com/|(twitter|x)\.com/[^/]+/status|facebook\.com/|fb\.watch/|instagram\.com/(p|reel|reels|tv)/|twitch\.tv/|soundcloud\.com/|reddit\.com/r/[^/]+/comments|bilibili\.com/|rumble\.com/|streamable\.com/|ted\.com/talks)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsVideoUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            return VideoSiteRegex.IsMatch(url) || Regex.IsMatch(url, @"\.(m3u8|mpd)(\?|$)", RegexOptions.IgnoreCase);
        }

        private static string BuildCommonArgs(string cookiesBrowser)
        {
            var sb = new StringBuilder("--no-warnings --encoding utf-8 ");
            string ffmpeg = ComponentManager.ResolveToolExe("ffmpeg.exe");
            if (!string.IsNullOrEmpty(ffmpeg))
                sb.AppendFormat("--ffmpeg-location \"{0}\" ", Path.GetDirectoryName(ffmpeg));
            string deno = ComponentManager.ResolveToolExe("deno.exe");
            if (!string.IsNullOrEmpty(deno))
                sb.AppendFormat("--js-runtimes \"deno:{0}\" ", deno);
            if (!string.IsNullOrEmpty(cookiesBrowser))
                sb.AppendFormat("--cookies-from-browser {0} ", cookiesBrowser);
            return sb.ToString();
        }

        public static AnalyzeResult Analyze(string url, string cookiesBrowser)
        {
            string ytdlp = ComponentManager.ResolveToolExe("yt-dlp.exe");
            var res = new AnalyzeResult { Url = url, Kind = "video", Name = "Video" };
            if (string.IsNullOrEmpty(ytdlp))
            {
                res.MissingTools.Add("yt-dlp");
                res.MissingTools.Add("ffmpeg");
                res.Heights.AddRange(new[] { 2160, 1440, 1080, 720, 480, 360 });
                return res;
            }
            if (string.IsNullOrEmpty(ComponentManager.ResolveToolExe("ffmpeg.exe")))
                res.MissingTools.Add("ffmpeg");

            bool isPlaylist = url.IndexOf("list=", StringComparison.OrdinalIgnoreCase) >= 0 &&
                              url.IndexOf("/playlist", StringComparison.OrdinalIgnoreCase) >= 0;

            string args = BuildCommonArgs(cookiesBrowser) + "--dump-single-json " +
                          (isPlaylist ? "--flat-playlist " : "--no-playlist ") + "\"" + url + "\"";

            var psi = new ProcessStartInfo
            {
                FileName = ytdlp,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (var p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                if (string.IsNullOrWhiteSpace(stdout))
                    throw new Exception(string.IsNullOrWhiteSpace(stderr) ? "Could not analyze video link" : stderr.Trim());

                var js = FormatUtil.CreateJson();
                var dict = js.Deserialize<Dictionary<string, object>>(stdout);
                if (dict == null) throw new Exception("Invalid video metadata");

                res.Title = DictStr(dict, "title", "Video");
                res.Name = FormatUtil.SanitizeFileName(res.Title);
                res.Site = DictStr(dict, "extractor_key", "");
                res.Uploader = DictStr(dict, "uploader", DictStr(dict, "channel", ""));
                res.ThumbUrl = DictStr(dict, "thumbnail", "");
                res.Duration = DictInt(dict, "duration");
                res.Size = DictLong(dict, "filesize_approx", DictLong(dict, "filesize", -1));

                if (dict.ContainsKey("entries") && dict["entries"] is System.Collections.ArrayList)
                {
                    res.IsPlaylist = true;
                    var arr = (System.Collections.ArrayList)dict["entries"];
                    foreach (object item in arr)
                    {
                        var ed = item as Dictionary<string, object>;
                        if (ed == null) continue;
                        string eu = DictStr(ed, "webpage_url", DictStr(ed, "url", ""));
                        if (string.IsNullOrEmpty(eu)) continue;
                        res.PlaylistEntries.Add(new VideoEntryInfo
                        {
                            Url = eu,
                            Title = DictStr(ed, "title", "Video"),
                            Duration = DictInt(ed, "duration"),
                            Selected = true
                        });
                    }
                    res.Heights.AddRange(new[] { 2160, 1440, 1080, 720, 480, 360 });
                    return res;
                }

                var hSet = new HashSet<int>();
                if (dict.ContainsKey("formats") && dict["formats"] is System.Collections.ArrayList)
                {
                    foreach (object fo in (System.Collections.ArrayList)dict["formats"])
                    {
                        var fd = fo as Dictionary<string, object>;
                        if (fd == null) continue;
                        string vc = DictStr(fd, "vcodec", "none");
                        int h = DictInt(fd, "height");
                        if (h >= 144 && vc != "none") hSet.Add(h);
                    }
                }
                if (hSet.Count == 0) hSet.UnionWith(new[] { 1080, 720, 480, 360 });
                res.Heights.AddRange(hSet);
                res.Heights.Sort((a, b) => b.CompareTo(a));
                return res;
            }
        }

        private static string DictStr(Dictionary<string, object> d, string k, string defVal)
        {
            return (d != null && d.ContainsKey(k) && d[k] != null) ? Convert.ToString(d[k]) : defVal;
        }
        private static int DictInt(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return 0;
            try { return Convert.ToInt32(Convert.ToDouble(d[k], CultureInfo.InvariantCulture)); } catch { return 0; }
        }
        private static long DictLong(Dictionary<string, object> d, string k, long defVal)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return defVal;
            try { return Convert.ToInt64(Convert.ToDouble(d[k], CultureInfo.InvariantCulture)); } catch { return defVal; }
        }
    }

    public class VideoDownloadRunner
    {
        private readonly DownloadItem _item;
        private readonly Func<long> _getSpeedLimit;
        private readonly Action<bool> _onUpdate;
        private Process _proc;
        private volatile bool _aborted;

        public VideoDownloadRunner(DownloadItem item, Func<long> getSpeedLimit, Action<bool> onUpdate)
        {
            _item = item;
            _getSpeedLimit = getSpeedLimit;
            _onUpdate = onUpdate;
        }

        public void StartAsync()
        {
            Task.Run(() => Run());
        }

        private void Run()
        {
            _aborted = false;
            string ytdlp = ComponentManager.ResolveToolExe("yt-dlp.exe");
            if (string.IsNullOrEmpty(ytdlp))
            {
                _item.Status = "error";
                _item.ErrorMessage = "yt-dlp component is not installed (open Settings -> Components)";
                _onUpdate(true);
                return;
            }

            if (!Directory.Exists(_item.SaveDir)) Directory.CreateDirectory(_item.SaveDir);
            _item.Status = "downloading";
            _item.ErrorMessage = "";
            _item.Stage = "Starting video stream…";
            _onUpdate(true);

            var args = new StringBuilder("--no-warnings --encoding utf-8 --newline --continue --no-playlist --concurrent-fragments 8 ");
            string ffmpeg = ComponentManager.ResolveToolExe("ffmpeg.exe");
            if (!string.IsNullOrEmpty(ffmpeg))
                args.AppendFormat("--ffmpeg-location \"{0}\" ", Path.GetDirectoryName(ffmpeg));
            string deno = ComponentManager.ResolveToolExe("deno.exe");
            if (!string.IsNullOrEmpty(deno))
                args.AppendFormat("--js-runtimes \"deno:{0}\" ", deno);
            if (!string.IsNullOrEmpty(_item.CookiesBrowser))
                args.AppendFormat("--cookies-from-browser {0} ", _item.CookiesBrowser);

            long lim = _getSpeedLimit();
            if (lim > 0) args.AppendFormat("--limit-rate {0} ", lim);

            args.AppendFormat("-P \"{0}\" ", _item.SaveDir);
            if (!string.IsNullOrEmpty(_item.CustomName))
                args.AppendFormat("-o \"{0}.%(ext)s\" ", FormatUtil.SanitizeFileName(_item.CustomName));
            else
                args.Append("-o \"%(title).180B [%(id)s].%(ext)s\" ");

            string fmt = _item.Format ?? "best";
            if (fmt.StartsWith("audio-"))
            {
                string codec = fmt.Substring("audio-".Length);
                args.AppendFormat("-x --audio-format {0} --audio-quality 0 ", codec);
                if (!string.IsNullOrEmpty(ffmpeg) && (codec == "mp3" || codec == "m4a" || codec == "flac"))
                    args.Append("--embed-thumbnail --add-metadata ");
            }
            else
            {
                if (fmt == "best")
                    args.Append("-f \"bv*+ba/b\" --merge-output-format mp4 ");
                else
                {
                    int h = 1080;
                    int.TryParse(fmt, out h);
                    args.AppendFormat("-f \"bv*[height<={0}]+ba/b[height<={0}]/b\" --merge-output-format mp4 ", h);
                }
                if (_item.EmbedSubs)
                    args.Append("--embed-subs --sub-langs \"ar,en.*,ar.*\" ");
            }

            if (!string.IsNullOrWhiteSpace(_item.TrimStart) || !string.IsNullOrWhiteSpace(_item.TrimEnd))
            {
                string ts = string.IsNullOrWhiteSpace(_item.TrimStart) ? "00:00:00" : _item.TrimStart.Trim();
                string te = string.IsNullOrWhiteSpace(_item.TrimEnd) ? "inf" : _item.TrimEnd.Trim();
                args.AppendFormat("--download-sections \"*{0}-{1}\" --force-keyframes-at-cuts ", ts, te);
            }

            if (_item.SponsorBlock)
                args.Append("--sponsorblock-remove sponsor,selfpromo,intro,outro ");

            args.AppendFormat("--print \"after_move:FINAL_PATH:%(filepath)s\" \"{0}\"", _item.Url);

            var psi = new ProcessStartInfo
            {
                FileName = ytdlp,
                Arguments = args.ToString(),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            string lastErr = "";
            try
            {
                _proc = new Process { StartInfo = psi };
                DataReceivedEventHandler handler = (s, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;
                    string line = e.Data.Trim();
                    if (line.StartsWith("FINAL_PATH:"))
                    {
                        string fp = line.Substring("FINAL_PATH:".Length).Trim();
                        if (File.Exists(fp))
                        {
                            _item.FilePath = fp;
                            _item.Name = Path.GetFileName(fp);
                        }
                        return;
                    }
                    if (line.StartsWith("ERROR:")) lastErr = line.Substring(6).Trim();
                    if (Regex.IsMatch(line, @"^\[(Merger|ExtractAudio|ModifyChapters|EmbedSubtitle)"))
                    {
                        _item.Stage = "Finishing…";
                        _item.Speed = 0;
                        _onUpdate(false);
                        return;
                    }
                    Match m = Regex.Match(line, @"\[download\]\s+([\d.]+)%\s+of\s+~?\s*([\d.]+)([KMGTP]?i?B)(?:\s+at\s+([\d.]+)([KMGTP]?i?B)/s)?(?:\s+ETA\s+([\d:]+))?", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        _item.Stage = "";
                        double pct = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                        long sz = ParseUnit(m.Groups[2].Value, m.Groups[3].Value);
                        if (sz > 0)
                        {
                            _item.TotalSize = sz;
                            _item.DoneBytes = (long)(sz * (pct / 100.0));
                        }
                        if (m.Groups[4].Success) _item.Speed = ParseUnit(m.Groups[4].Value, m.Groups[5].Value);
                        if (m.Groups[6].Success) _item.EtaSeconds = ParseClock(m.Groups[6].Value);
                        _onUpdate(false);
                    }
                };

                _proc.OutputDataReceived += handler;
                _proc.ErrorDataReceived += handler;
                _proc.Start();
                _proc.BeginOutputReadLine();
                _proc.BeginErrorReadLine();
                _proc.WaitForExit();
                int code = _proc.ExitCode;
                _proc = null;

                if (_aborted) return;
                if (code == 0)
                {
                    if (!string.IsNullOrEmpty(_item.FilePath) && File.Exists(_item.FilePath))
                    {
                        long len = new FileInfo(_item.FilePath).Length;
                        _item.TotalSize = len;
                        _item.DoneBytes = len;
                        FormatUtil.WriteMarkOfTheWeb(_item.FilePath, _item.Url);
                    }
                    _item.Speed = 0;
                    _item.EtaSeconds = 0;
                    _item.Stage = "";
                    _item.Status = "completed";
                    _item.FinishedUnixMs = FormatUtil.NowMs();
                    _onUpdate(true);
                }
                else
                {
                    _item.Speed = 0;
                    _item.Stage = "";
                    _item.Status = "error";
                    _item.ErrorMessage = string.IsNullOrEmpty(lastErr) ? "Video download failed (code " + code + ")" : lastErr;
                    _onUpdate(true);
                }
            }
            catch (Exception ex)
            {
                if (_aborted) return;
                _item.Status = "error";
                _item.ErrorMessage = ex.Message;
                _onUpdate(true);
            }
        }

        private static long ParseUnit(string val, string unit)
        {
            double d;
            if (!double.TryParse(val, NumberStyles.Any, CultureInfo.InvariantCulture, out d)) return 0;
            string u = (unit ?? "").ToUpperInvariant();
            if (u.StartsWith("G")) return (long)(d * 1024 * 1024 * 1024);
            if (u.StartsWith("M")) return (long)(d * 1024 * 1024);
            if (u.StartsWith("K")) return (long)(d * 1024);
            return (long)d;
        }

        private static int ParseClock(string s)
        {
            string[] p = s.Split(':');
            int a, b, c;
            if (p.Length == 3 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b) && int.TryParse(p[2], out c))
                return a * 3600 + b * 60 + c;
            if (p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b))
                return a * 60 + b;
            return -1;
        }

        public void Pause()
        {
            _aborted = true;
            KillProc();
            _item.Speed = 0;
            _item.EtaSeconds = -1;
            _item.Stage = "";
            _item.Status = "paused";
            _onUpdate(true);
        }

        public void Cancel()
        {
            _aborted = true;
            KillProc();
        }

        private void KillProc()
        {
            try { if (_proc != null && !_proc.HasExited) _proc.Kill(); } catch { }
            _proc = null;
        }
    }

    /// <summary>
    /// Controls aria2c daemon securely with random RPC secret & auto-idle port shutdown.
    /// </summary>
    public class TorrentEngineManager
    {
        private static readonly string[] TurboTrackers = new[]
        {
            "udp://tracker.opentrackr.org:1337/announce",
            "udp://open.stealth.si:80/announce",
            "udp://tracker.torrent.eu.org:451/announce",
            "udp://public.popcorn-tracker.org:6969/announce",
            "udp://exodus.desync.com:6969",
            "udp://open.demonii.com:1337/announce",
            "http://tracker.openbittorrent.com:80/announce"
        };

        private Process _ariaProc;
        private int _rpcPort;
        private readonly string _secret = Guid.NewGuid().ToString("N");
        private readonly Dictionary<string, DownloadItem> _tracked = new Dictionary<string, DownloadItem>();
        private readonly Action<bool> _onUpdate;
        private Timer _pollTimer;
        private DateTime _idleSince = DateTime.UtcNow;

        public TorrentEngineManager(Action<bool> onUpdate)
        {
            _onUpdate = onUpdate;
        }

        private void EnsureStarted()
        {
            if (_ariaProc != null && !_ariaProc.HasExited && _rpcPort > 0) return;
            string bin = ComponentManager.ResolveToolExe("aria2c.exe");
            if (string.IsNullOrEmpty(bin))
                throw new Exception("aria2c is not installed (open Settings -> Components)");

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            _rpcPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            string args = string.Format(
                "--enable-rpc=true --rpc-listen-all=false --rpc-listen-port={0} --rpc-secret={1} --enable-dht=true --enable-peer-exchange=true --bt-enable-lpd=true --bt-tracker=\"{2}\" --bt-max-peers=120 --file-allocation=none --continue=true --quiet=true",
                _rpcPort, _secret, string.Join(",", TurboTrackers));

            _ariaProc = Process.Start(new ProcessStartInfo
            {
                FileName = bin,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false
            });

            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(180);
                try { RpcCall("aria2.getVersion", new object[0]); break; } catch { }
            }

            if (_pollTimer == null)
                _pollTimer = new Timer(_ => PollStatus(), null, 700, 700);
        }

        private object RpcCall(string method, object[] extraParams)
        {
            var js = FormatUtil.CreateJson();
            var paramList = new List<object> { "token:" + _secret };
            if (extraParams != null) paramList.AddRange(extraParams);
            string body = js.Serialize(new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", "md" },
                { "method", method },
                { "params", paramList }
            });

            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + _rpcPort + "/jsonrpc");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 3500;
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            req.ContentLength = bytes.Length;
            using (var st = req.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                var d = js.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                if (d != null && d.ContainsKey("result")) return d["result"];
                throw new Exception("aria2 RPC failed");
            }
        }

        public void StartTorrentAsync(DownloadItem item, bool seed, long speedLimitBytes)
        {
            Task.Run(() =>
            {
                try
                {
                    EnsureStarted();
                    item.Status = "downloading";
                    item.ErrorMessage = "";
                    item.Stage = "Connecting to DHT & Peers…";
                    _onUpdate(true);

                    var opts = new Dictionary<string, string>
                    {
                        { "dir", item.SaveDir },
                        { "seed-time", seed ? "60" : "0" }
                    };
                    if (!string.IsNullOrEmpty(item.SelectFiles)) opts["select-file"] = item.SelectFiles;
                    if (speedLimitBytes > 0) opts["max-download-limit"] = speedLimitBytes.ToString();

                    string gid;
                    if (!string.IsNullOrEmpty(item.TorrentBase64))
                        gid = Convert.ToString(RpcCall("aria2.addTorrent", new object[] { item.TorrentBase64, new string[0], opts }));
                    else
                        gid = Convert.ToString(RpcCall("aria2.addUri", new object[] { new[] { item.Url }, opts }));

                    item.AriaGid = gid;
                    lock (_tracked) { _tracked[gid] = item; }
                }
                catch (Exception ex)
                {
                    item.Status = "error";
                    item.ErrorMessage = ex.Message;
                    _onUpdate(true);
                }
            });
        }

        public void PauseTorrent(DownloadItem item)
        {
            if (!string.IsNullOrEmpty(item.AriaGid) && _ariaProc != null && !_ariaProc.HasExited)
            {
                try { RpcCall("aria2.forcePause", new object[] { item.AriaGid }); } catch { }
            }
            item.Speed = 0;
            item.UploadSpeed = 0;
            item.Status = "paused";
            _onUpdate(true);
        }

        public void RemoveTorrent(DownloadItem item)
        {
            if (!string.IsNullOrEmpty(item.AriaGid))
            {
                lock (_tracked) { _tracked.Remove(item.AriaGid); }
                if (_ariaProc != null && !_ariaProc.HasExited)
                {
                    try { RpcCall("aria2.forceRemove", new object[] { item.AriaGid }); } catch { }
                }
            }
        }

        private void PollStatus()
        {
            List<KeyValuePair<string, DownloadItem>> list;
            lock (_tracked) { list = new List<KeyValuePair<string, DownloadItem>>(_tracked); }

            if (list.Count == 0)
            {
                if ((DateTime.UtcNow - _idleSince).TotalSeconds > 120) Shutdown();
                return;
            }
            _idleSince = DateTime.UtcNow;

            bool stateChanged = false;
            foreach (var kv in list)
            {
                try
                {
                    var st = RpcCall("aria2.tellStatus", new object[] { kv.Key }) as Dictionary<string, object>;
                    if (st == null) continue;
                    DownloadItem it = kv.Value;

                    long total = long.Parse(Convert.ToString(st["totalLength"]));
                    long done = long.Parse(Convert.ToString(st["completedLength"]));
                    long down = long.Parse(Convert.ToString(st["downloadSpeed"]));
                    long up = long.Parse(Convert.ToString(st["uploadSpeed"]));
                    int peers = int.Parse(Convert.ToString(st["connections"]));
                    int seeds = st.ContainsKey("numSeeders") ? int.Parse(Convert.ToString(st["numSeeders"])) : 0;

                    if (total > 0) it.TotalSize = total;
                    it.DoneBytes = done;
                    it.Speed = down;
                    it.UploadSpeed = up;
                    it.Peers = peers;
                    it.Seeds = seeds;
                    it.EtaSeconds = (total > done && down > 0) ? (int)((total - done) / down) : -1;

                    if (st.ContainsKey("bittorrent"))
                    {
                        var bt = st["bittorrent"] as Dictionary<string, object>;
                        if (bt != null && bt.ContainsKey("info"))
                        {
                            var inf = bt["info"] as Dictionary<string, object>;
                            if (inf != null && inf.ContainsKey("name"))
                                it.Name = Convert.ToString(inf["name"]);
                        }
                    }

                    if (st.ContainsKey("followedBy") && st["followedBy"] is System.Collections.ArrayList)
                    {
                        var fb = (System.Collections.ArrayList)st["followedBy"];
                        if (fb.Count > 0)
                        {
                            string newGid = Convert.ToString(fb[0]);
                            lock (_tracked)
                            {
                                _tracked.Remove(kv.Key);
                                it.AriaGid = newGid;
                                _tracked[newGid] = it;
                            }
                            it.Stage = "";
                            stateChanged = true;
                            continue;
                        }
                    }

                    string status = Convert.ToString(st["status"]);
                    if (status == "active")
                    {
                        it.Stage = total == 0 ? "Fetching magnet metadata…" : "";
                        it.Status = "downloading";
                    }
                    else if (status == "complete")
                    {
                        it.Stage = "";
                        it.Speed = 0;
                        it.UploadSpeed = 0;
                        it.EtaSeconds = 0;
                        if (total > 0) it.DoneBytes = total;
                        it.FilePath = it.SaveDir;
                        it.Status = "completed";
                        it.FinishedUnixMs = FormatUtil.NowMs();
                        lock (_tracked) { _tracked.Remove(kv.Key); }
                        stateChanged = true;
                    }
                    else if (status == "error")
                    {
                        it.Status = "error";
                        it.ErrorMessage = st.ContainsKey("errorMessage") ? Convert.ToString(st["errorMessage"]) : "Torrent error";
                        lock (_tracked) { _tracked.Remove(kv.Key); }
                        stateChanged = true;
                    }
                }
                catch { }
            }
            _onUpdate(stateChanged);
        }

        public void Shutdown()
        {
            if (_pollTimer != null) { _pollTimer.Dispose(); _pollTimer = null; }
            try { if (_ariaProc != null && !_ariaProc.HasExited) _ariaProc.Kill(); } catch { }
            _ariaProc = null;
            _rpcPort = 0;
        }
    }

    public static class StudioAndPowerTools
    {
        public static void ComputeMultiHashesAsync(DownloadItem item, Action onDone)
        {
            Task.Run(() =>
            {
                if (string.IsNullOrEmpty(item.FilePath) || !File.Exists(item.FilePath)) return;
                item.IsHashing = true;
                onDone();
                try
                {
                    using (var md5 = MD5.Create())
                    using (var sha1 = SHA1.Create())
                    using (var sha256 = SHA256.Create())
                    using (var sha512 = SHA512.Create())
                    using (var fs = File.OpenRead(item.FilePath))
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                        {
                            md5.TransformBlock(buf, 0, n, null, 0);
                            sha1.TransformBlock(buf, 0, n, null, 0);
                            sha256.TransformBlock(buf, 0, n, null, 0);
                            sha512.TransformBlock(buf, 0, n, null, 0);
                        }
                        byte[] empty = new byte[0];
                        md5.TransformFinalBlock(empty, 0, 0);
                        sha1.TransformFinalBlock(empty, 0, 0);
                        sha256.TransformFinalBlock(empty, 0, 0);
                        sha512.TransformFinalBlock(empty, 0, 0);

                        item.Hashes = new HashBundle
                        {
                            Md5 = ToHex(md5.Hash),
                            Sha1 = ToHex(sha1.Hash),
                            Sha256 = ToHex(sha256.Hash),
                            Sha512 = ToHex(sha512.Hash)
                        };
                    }
                }
                catch { }
                item.IsHashing = false;
                onDone();
            });
        }

        private static string ToHex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        public static List<string> ExpandWildcard(string pattern)
        {
            Match m = Regex.Match(pattern ?? "", @"\[(\d+)-(\d+)\]");
            if (!m.Success) return new List<string> { pattern };
            int start = int.Parse(m.Groups[1].Value);
            int end = int.Parse(m.Groups[2].Value);
            int pad = m.Groups[1].Value.Length;
            if (Math.Abs(end - start) > 500) return new List<string> { pattern };
            var res = new List<string>();
            int step = start <= end ? 1 : -1;
            for (int i = start; step > 0 ? i <= end : i >= end; i += step)
            {
                res.Add(pattern.Replace(m.Value, i.ToString().PadLeft(pad, '0')));
            }
            return res;
        }

        public static List<SpiderLink> SpiderWebPage(string url)
        {
            if (Regex.IsMatch(url, @"\[(\d+)-(\d+)\]"))
            {
                var list = new List<SpiderLink>();
                foreach (string u in ExpandWildcard(url))
                    list.Add(new SpiderLink { Url = u, Name = Path.GetFileName(u), Category = "batch", Selected = true });
                return list;
            }

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0.0.0 Safari/537.36";
            req.Timeout = 15000;
            string html;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                html = sr.ReadToEnd();
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var outList = new List<SpiderLink>();
            Uri baseUri = new Uri(url);
            foreach (Match m in Regex.Matches(html, @"(?:href|src|data-src)\s*=\s*[""']([^""'#]+)[""']", RegexOptions.IgnoreCase))
            {
                string raw = m.Groups[1].Value.Trim();
                if (raw.StartsWith("javascript:") || raw.StartsWith("mailto:") || raw.StartsWith("data:")) continue;
                try
                {
                    string abs = raw.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)
                        ? raw
                        : new Uri(baseUri, raw).AbsoluteUri;
                    if (!seen.Add(abs)) continue;
                    string ext = (Path.GetExtension(abs.Split('?')[0]) ?? "").TrimStart('.').ToLowerInvariant();
                    string cat = abs.StartsWith("magnet:") || ext == "torrent" ? "torrent"
                        : Array.IndexOf(new[] { "mp4", "mkv", "webm", "avi", "mov", "m3u8" }, ext) >= 0 ? "video"
                        : Array.IndexOf(new[] { "mp3", "m4a", "flac", "wav", "ogg" }, ext) >= 0 ? "audio"
                        : Array.IndexOf(new[] { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "zip", "rar", "7z", "exe", "msi", "iso", "apk" }, ext) >= 0 ? "file"
                        : Array.IndexOf(new[] { "jpg", "jpeg", "png", "webp", "gif" }, ext) >= 0 ? "image" : "web";
                    if (cat == "web") continue;
                    string name = abs.StartsWith("magnet:") ? "Magnet Link" : Uri.UnescapeDataString(Path.GetFileName(new Uri(abs).AbsolutePath));
                    if (string.IsNullOrEmpty(name)) name = abs;
                    outList.Add(new SpiderLink { Url = abs, Name = name, Category = cat, Selected = true });
                }
                catch { }
            }
            return outList;
        }

        public static void RunFfmpegJobAsync(StudioJob job, string trimStart, string trimEnd, Action onProgress)
        {
            Task.Run(() =>
            {
                string ffmpeg = ComponentManager.ResolveToolExe("ffmpeg.exe");
                string ffprobe = ComponentManager.ResolveToolExe("ffprobe.exe");
                if (string.IsNullOrEmpty(ffmpeg))
                {
                    job.Status = "error";
                    job.Error = "FFmpeg is not installed";
                    onProgress();
                    return;
                }

                double durationSec = 0;
                if (!string.IsNullOrEmpty(ffprobe))
                {
                    try
                    {
                        var p = Process.Start(new ProcessStartInfo
                        {
                            FileName = ffprobe,
                            Arguments = "-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"" + job.InputPath + "\"",
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            RedirectStandardOutput = true
                        });
                        double.TryParse((p.StandardOutput.ReadToEnd() ?? "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out durationSec);
                        p.WaitForExit(4000);
                    }
                    catch { }
                }

                var args = new StringBuilder("-y -hide_banner ");
                if (!string.IsNullOrWhiteSpace(trimStart)) args.AppendFormat("-ss {0} ", trimStart.Trim());
                if (!string.IsNullOrWhiteSpace(trimEnd)) args.AppendFormat("-to {0} ", trimEnd.Trim());
                args.AppendFormat("-i \"{0}\" ", job.InputPath);

                switch (job.Preset)
                {
                    case "mp3": args.Append("-vn -c:a libmp3lame -b:a 320k "); break;
                    case "flac": args.Append("-vn -c:a flac "); break;
                    case "wav": args.Append("-vn -c:a pcm_s16le "); break;
                    case "compress": args.Append("-c:v libx264 -crf 28 -preset veryfast -c:a aac -b:a 128k "); break;
                    case "gif": args.Append("-vf \"fps=12,scale=480:-1:flags=lanczos\" -loop 0 "); break;
                    case "mute": args.Append("-c:v copy -an "); break;
                    case "trim": args.Append("-c copy "); break;
                    default: args.Append("-c:v libx264 -preset fast -crf 22 -c:a aac -b:a 192k "); break;
                }
                args.AppendFormat("-progress pipe:1 -nostats \"{0}\"", job.OutputPath);

                try
                {
                    var proc = new Process
                    {
                        StartInfo = new ProcessStartInfo
                        {
                            FileName = ffmpeg,
                            Arguments = args.ToString(),
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true
                        }
                    };
                    proc.OutputDataReceived += (s, e) =>
                    {
                        if (e.Data != null && e.Data.StartsWith("out_time_ms=") && durationSec > 0)
                        {
                            long us;
                            if (long.TryParse(e.Data.Substring(12).Trim(), out us) && us > 0)
                            {
                                job.Progress = (int)Math.Min(99, (us / 1000000.0 / durationSec) * 100.0);
                                onProgress();
                            }
                        }
                    };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.StandardError.ReadToEndAsync();
                    proc.WaitForExit();

                    if (proc.ExitCode == 0 && File.Exists(job.OutputPath))
                    {
                        job.Status = "completed";
                        job.Progress = 100;
                        job.OutputSize = new FileInfo(job.OutputPath).Length;
                    }
                    else
                    {
                        job.Status = "error";
                        job.Error = "FFmpeg exited with code " + proc.ExitCode;
                    }
                }
                catch (Exception ex)
                {
                    job.Status = "error";
                    job.Error = ex.Message;
                }
                onProgress();
            });
        }
    }
}
