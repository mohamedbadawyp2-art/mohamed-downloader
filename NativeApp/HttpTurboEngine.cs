using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MohamedDownloader
{
    public class ProbeInfo
    {
        public string FinalUrl { get; set; }
        public string FileName { get; set; }
        public long Size { get; set; }
        public bool Resumable { get; set; }
        public bool IsHtmlPage { get; set; }
        public string ContentType { get; set; }
    }

    public class HttpTurboDownloadTask
    {
        private readonly DownloadItem _item;
        private readonly Func<long> _getSpeedLimitBytes;
        private readonly Action<bool> _onUpdate;
        private readonly object _segLock = new object();
        private volatile bool _aborted;
        private readonly List<HttpWebRequest> _activeRequests = new List<HttpWebRequest>();
        private int _connCounter;
        private long _atomicDoneBytes;
        private volatile int _targetConns;
        private int _bestConnCount;
        private long _bestObservedSpeed;

        static HttpTurboDownloadTask()
        {
            ThreadPool.SetMinThreads(128, 128);
            ServicePointManager.DefaultConnectionLimit = 512;
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.UseNagleAlgorithm = false;
            ServicePointManager.CheckCertificateRevocationList = false;
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
        }

        public HttpTurboDownloadTask(DownloadItem item, Func<long> getSpeedLimitBytes, Action<bool> onUpdate)
        {
            _item = item;
            _getSpeedLimitBytes = getSpeedLimitBytes;
            _onUpdate = onUpdate;
        }

        private string PartPath { get { return _item.FilePath + ".mdpart"; } }
        private string StatePath { get { return _item.FilePath + ".mdstate"; } }

        public static ProbeInfo ProbeUrl(string url, Dictionary<string, string> headers)
        {
            string currentUrl = url;
            string origHost = "";
            try { origHost = new Uri(url).Host; } catch { }

            for (int redirect = 0; redirect < 10; redirect++)
            {
                HttpWebRequest req = CreateProbeRequest(currentUrl, headers, origHost, true);
                HttpWebResponse resp = null;
                try
                {
                    resp = (HttpWebResponse)req.GetResponse();
                }
                catch (WebException wex)
                {
                    var errResp = wex.Response as HttpWebResponse;
                    if (errResp != null && (errResp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable ||
                                            errResp.StatusCode == HttpStatusCode.Forbidden ||
                                            errResp.StatusCode == HttpStatusCode.BadRequest ||
                                            errResp.StatusCode == HttpStatusCode.NotImplemented))
                    {
                        errResp.Close();
                        // Retry without Range header (just like Badawys 1.1 fix!)
                        req = CreateProbeRequest(currentUrl, headers, origHost, false);
                        resp = (HttpWebResponse)req.GetResponse();
                    }
                    else
                    {
                        throw;
                    }
                }

                using (resp)
                {
                    int code = (int)resp.StatusCode;
                    if (code >= 300 && code < 400)
                    {
                        string loc = resp.Headers["Location"];
                        if (!string.IsNullOrEmpty(loc))
                        {
                            currentUrl = new Uri(new Uri(currentUrl), loc).AbsoluteUri;
                            continue;
                        }
                    }

                    string ct = (resp.ContentType ?? "").ToLowerInvariant();
                    string cd = resp.Headers["Content-Disposition"] ?? "";
                    long size = -1;
                    bool resumable = false;

                    string cr = resp.Headers["Content-Range"] ?? "";
                    Match mCr = Regex.Match(cr, @"bytes\s+\d+-\d+/(\d+)", RegexOptions.IgnoreCase);
                    if (mCr.Success)
                    {
                        long.TryParse(mCr.Groups[1].Value, out size);
                        resumable = true;
                    }
                    else if (resp.ContentLength >= 0)
                    {
                        size = resp.ContentLength;
                        string ar = (resp.Headers["Accept-Ranges"] ?? "").ToLowerInvariant();
                        if (ar.Contains("bytes") || resp.StatusCode == HttpStatusCode.PartialContent)
                            resumable = true;
                    }

                    string fileName = ParseContentDisposition(cd);
                    if (string.IsNullOrEmpty(fileName))
                    {
                        try
                        {
                            Uri u = new Uri(currentUrl);
                            string seg = Path.GetFileName(Uri.UnescapeDataString(u.AbsolutePath));
                            fileName = string.IsNullOrEmpty(seg) ? u.Host : seg;
                        }
                        catch { fileName = "download.bin"; }
                    }

                    bool isHtml = ct.StartsWith("text/html") && string.IsNullOrEmpty(cd);
                    req.Abort();

                    return new ProbeInfo
                    {
                        FinalUrl = currentUrl,
                        FileName = FormatUtil.SanitizeFileName(fileName),
                        Size = size,
                        Resumable = resumable,
                        IsHtmlPage = isHtml,
                        ContentType = ct
                    };
                }
            }
            throw new Exception("Too many HTTP redirects");
        }

        private static HttpWebRequest CreateProbeRequest(string url, Dictionary<string, string> headers, string origHost, bool withRange)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.AllowAutoRedirect = false;
            req.AutomaticDecompression = DecompressionMethods.None;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36";
            if (headers != null)
            {
                string curHost = new Uri(url).Host;
                foreach (var kv in headers)
                {
                    if (string.Equals(kv.Key, "User-Agent", StringComparison.OrdinalIgnoreCase)) req.UserAgent = kv.Value;
                    else if (string.Equals(kv.Key, "Referer", StringComparison.OrdinalIgnoreCase)) req.Referer = kv.Value;
                    else if (string.Equals(kv.Key, "Cookie", StringComparison.OrdinalIgnoreCase))
                    {
                        // Drop cookies on cross-domain redirect for security!
                        if (string.Equals(curHost, origHost, StringComparison.OrdinalIgnoreCase))
                            req.Headers["Cookie"] = kv.Value;
                    }
                }
            }
            if (withRange) req.AddRange(0, 0);
            return req;
        }

        private static string ParseContentDisposition(string cd)
        {
            if (string.IsNullOrEmpty(cd)) return "";
            Match mStar = Regex.Match(cd, @"filename\*\s*=\s*[^']*''([^;]+)", RegexOptions.IgnoreCase);
            if (mStar.Success)
            {
                try { return Uri.UnescapeDataString(mStar.Groups[1].Value.Trim().Trim('"')); } catch { }
            }
            Match mNorm = Regex.Match(cd, @"filename\s*=\s*""([^""]+)""|filename\s*=\s*([^;\s]+)", RegexOptions.IgnoreCase);
            if (mNorm.Success)
            {
                string v = !string.IsNullOrEmpty(mNorm.Groups[1].Value) ? mNorm.Groups[1].Value : mNorm.Groups[2].Value;
                try { return Uri.UnescapeDataString(v.Trim()); } catch { return v.Trim(); }
            }
            return "";
        }

        public void StartAsync()
        {
            Task.Run(() => RunDownload());
        }

        private void RunDownload()
        {
            _aborted = false;
            _item.Status = "downloading";
            _item.ErrorMessage = "";
            _item.Stage = "Connecting…";
            _onUpdate(true);

            Timer metricsTimer = null;
            try
            {
                ProbeInfo probe = ProbeUrl(_item.Url, _item.Headers);
                if (_aborted) return;

                _item.FinalUrl = probe.FinalUrl;
                _item.Probed = true;
                _item.Resumable = probe.Resumable;
                if (probe.Size > 0) _item.TotalSize = probe.Size;

                if (string.IsNullOrEmpty(_item.CustomName) && !string.IsNullOrEmpty(probe.FileName))
                    _item.Name = probe.FileName;

                if (string.IsNullOrEmpty(_item.FilePath))
                    _item.FilePath = FormatUtil.UniqueFilePath(_item.SaveDir, _item.Name);
                else
                {
                    string dir = Path.GetDirectoryName(_item.FilePath);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                }

                _item.Stage = "";

                bool loadedState = false;
                if (_item.Resumable && _item.TotalSize > 0 && File.Exists(PartPath) && File.Exists(StatePath))
                {
                    try
                    {
                        var js = FormatUtil.CreateJson();
                        var saved = js.Deserialize<List<SegmentState>>(File.ReadAllText(StatePath, Encoding.UTF8));
                        if (saved != null && saved.Count > 0)
                        {
                            foreach (var s in saved) s.Active = false;
                            _item.Segments = saved;
                            loadedState = true;
                        }
                    }
                    catch { }
                }

                int maxConns = Math.Max(1, Math.Min(64, _item.Connections > 0 ? _item.Connections : 64));
                _targetConns = Math.Min(maxConns, 16);
                _bestConnCount = _targetConns;
                _bestObservedSpeed = 0;
                if (!loadedState)
                {
                    _item.Segments = new List<SegmentState>();
                    if (_item.Resumable && _item.TotalSize > 256 * 1024)
                    {
                        int count = (int)Math.Min(maxConns, Math.Max(1, _item.TotalSize / (256 * 1024)));
                        long chunk = _item.TotalSize / count;
                        for (int k = 0; k < count; k++)
                        {
                            long s = k * chunk;
                            long e = (k == count - 1) ? (_item.TotalSize - 1) : ((k + 1) * chunk - 1);
                            _item.Segments.Add(new SegmentState { Start = s, End = e, Done = 0, Active = false });
                        }
                    }
                    else
                    {
                        _item.Segments.Add(new SegmentState { Start = 0, End = _item.TotalSize > 0 ? _item.TotalSize - 1 : -1, Done = 0, Active = false });
                    }
                }

                RecalculateDone();
                Interlocked.Exchange(ref _atomicDoneBytes, _item.DoneBytes);
                // Pre-allocate file size cleanly so parallel FileStreams write lock-free to disjoint byte ranges
                using (var initFs = new FileStream(PartPath, (loadedState && File.Exists(PartPath)) ? FileMode.OpenOrCreate : FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    if (!loadedState && _item.TotalSize > 0)
                    {
                        try { initFs.SetLength(_item.TotalSize); } catch { }
                    }
                }

                long lastBytes = Interlocked.Read(ref _atomicDoneBytes);
                long lastMs = FormatUtil.NowMs();
                var window = new Queue<double>();
                int tickCount = 0;

                metricsTimer = new Timer(_ =>
                {
                    if (_aborted) return;
                    long now = FormatUtil.NowMs();
                    double dt = Math.Max(0.1, (now - lastMs) / 1000.0);
                    long cur = Interlocked.Read(ref _atomicDoneBytes);
                    _item.DoneBytes = cur;
                    double inst = Math.Max(0, (cur - lastBytes) / dt);
                    lastBytes = cur;
                    lastMs = now;

                    window.Enqueue(inst);
                    while (window.Count > 5) window.Dequeue();
                    double sum = 0;
                    foreach (double v in window) sum += v;
                    _item.Speed = (long)(sum / window.Count);

                    lock (_activeRequests) { _item.ActiveConnections = _activeRequests.Count; }

                    if (_item.TotalSize > 0 && _item.Speed > 0)
                        _item.EtaSeconds = (int)Math.Max(0, (_item.TotalSize - cur) / _item.Speed);
                    else
                        _item.EtaSeconds = -1;

                    if (++tickCount % 5 == 0 && _item.Resumable && maxConns > 4)
                    {
                        // Adaptive Optimal-Connection Controller: ramp up while speed improves, fall back to best count if throttled
                        long curSpd = _item.Speed;
                        int curTarget = _targetConns;
                        if (curSpd > _bestObservedSpeed)
                        {
                            _bestObservedSpeed = curSpd;
                            _bestConnCount = curTarget;
                            if (curTarget < maxConns)
                                _targetConns = Math.Min(maxConns, curTarget * 2);
                        }
                        else if (_bestObservedSpeed > 0 && curSpd < (long)(_bestObservedSpeed * 0.78) && curTarget > _bestConnCount)
                        {
                            _targetConns = _bestConnCount;
                        }
                    }

                    if (tickCount % 8 == 0) SaveCheckpoint();
                    _onUpdate(false);
                }, null, 200, 200);

                if (_item.Resumable && _item.TotalSize > 0)
                    RunParallelPool(maxConns);
                else
                    DownloadSingleStream();

                if (metricsTimer != null) { metricsTimer.Dispose(); metricsTimer = null; }
                if (_aborted) return;

                if (File.Exists(_item.FilePath))
                    _item.FilePath = FormatUtil.UniqueFilePath(Path.GetDirectoryName(_item.FilePath), Path.GetFileName(_item.FilePath));

                File.Move(PartPath, _item.FilePath);
                try { if (File.Exists(StatePath)) File.Delete(StatePath); } catch { }

                FormatUtil.WriteMarkOfTheWeb(_item.FilePath, _item.Url);

                long finalLen = new FileInfo(_item.FilePath).Length;
                _item.TotalSize = finalLen;
                _item.DoneBytes = finalLen;
                _item.Speed = 0;
                _item.EtaSeconds = 0;
                _item.ActiveConnections = 0;
                _item.Status = "completed";
                _item.FinishedUnixMs = FormatUtil.NowMs();
                lock (_segLock)
                {
                    foreach (var s in _item.Segments)
                    {
                        s.Active = false;
                        if (s.End >= s.Start) s.Done = s.End - s.Start + 1;
                    }
                }
                _onUpdate(true);
            }
            catch (Exception ex)
            {
                if (metricsTimer != null) metricsTimer.Dispose();
                SaveCheckpoint();
                CloseFile();
                if (_aborted) return;
                _item.Speed = 0;
                _item.ActiveConnections = 0;
                _item.Stage = "";
                _item.Status = "error";
                _item.ErrorMessage = ex.Message;
                _onUpdate(true);
            }
        }

        private void RecalculateDone()
        {
            long sum = 0;
            lock (_segLock)
            {
                foreach (var s in _item.Segments) sum += s.Done;
            }
            _item.DoneBytes = sum;
        }

        private void SaveCheckpoint()
        {
            if (!_item.Resumable || _item.TotalSize <= 0) return;
            try
            {
                List<SegmentState> snap;
                lock (_segLock) { snap = new List<SegmentState>(_item.Segments); }
                var js = FormatUtil.CreateJson();
                File.WriteAllText(StatePath, js.Serialize(snap), Encoding.UTF8);
            }
            catch { }
        }

        private void CloseFile()
        {
            // Each worker manages its own FileStream with FileShare.ReadWrite
        }

        public void Pause()
        {
            _aborted = true;
            AbortAllRequests();
            lock (_segLock)
            {
                foreach (var s in _item.Segments) s.Active = false;
            }
            SaveCheckpoint();
            CloseFile();
            _item.Speed = 0;
            _item.ActiveConnections = 0;
            _item.EtaSeconds = -1;
            _item.Stage = "";
            _item.Status = "paused";
            _onUpdate(true);
        }

        public void Cancel(bool deletePartial)
        {
            _aborted = true;
            AbortAllRequests();
            CloseFile();
            if (deletePartial && !string.IsNullOrEmpty(_item.FilePath))
            {
                try { if (File.Exists(PartPath)) File.Delete(PartPath); } catch { }
                try { if (File.Exists(StatePath)) File.Delete(StatePath); } catch { }
            }
        }

        private void AbortAllRequests()
        {
            lock (_activeRequests)
            {
                foreach (var r in _activeRequests)
                {
                    try { r.Abort(); } catch { }
                }
                _activeRequests.Clear();
            }
        }

        private SegmentState PickOrStealSegment()
        {
            lock (_segLock)
            {
                foreach (var s in _item.Segments)
                {
                    long rem = (s.End - s.Start + 1) - s.Done;
                    if (!s.Active && rem > 0)
                    {
                        s.Active = true;
                        return s;
                    }
                }

                // Dynamic Work-Stealing: split the largest active segment if >= 1 MB remaining!
                SegmentState biggest = null;
                long biggestRem = 0;
                foreach (var s in _item.Segments)
                {
                    long rem = (s.End - s.Start + 1) - s.Done;
                    if (s.Active && rem > biggestRem)
                    {
                        biggestRem = rem;
                        biggest = s;
                    }
                }

                if (biggest != null && biggestRem >= 1024 * 1024 && _item.Segments.Count < 128)
                {
                    long curPos = biggest.Start + biggest.Done;
                    long mid = curPos + (biggestRem / 2);
                    long oldEnd = biggest.End;
                    biggest.End = mid - 1;
                    var stolen = new SegmentState { Start = mid, End = oldEnd, Done = 0, Active = true };
                    int idx = _item.Segments.IndexOf(biggest);
                    _item.Segments.Insert(idx + 1, stolen);
                    return stolen;
                }
                return null;
            }
        }

        private void RunParallelPool(int maxConns)
        {
            Exception fatal = null;
            var workers = new List<Task>();

            for (int w = 0; w < maxConns; w++)
            {
                int workerIdx = w;
                workers.Add(Task.Run(() =>
                {
                    while (!_aborted && fatal == null)
                    {
                        if (workerIdx >= _targetConns)
                        {
                            // Wait briefly in case adaptive controller ramps up, or exit if all work done
                            bool anyRem;
                            lock (_segLock)
                            {
                                anyRem = _item.Segments.Exists(s => !s.Active && ((s.End - s.Start + 1) - s.Done) > 0);
                            }
                            if (!anyRem) break;
                            Thread.Sleep(150);
                            continue;
                        }
                        SegmentState seg = PickOrStealSegment();
                        if (seg == null) break;
                        try
                        {
                            DownloadSegmentWithRetries(seg);
                        }
                        catch (Exception ex)
                        {
                            if (!_aborted) fatal = ex;
                            break;
                        }
                    }
                }));
            }

            Task.WaitAll(workers.ToArray());
            if (!_aborted && fatal != null) throw fatal;
        }

        private void DownloadSegmentWithRetries(SegmentState seg)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (_aborted) return;
                long startByte;
                long endByte;
                lock (_segLock)
                {
                    startByte = seg.Start + seg.Done;
                    endByte = seg.End;
                }
                if (startByte > endByte)
                {
                    lock (_segLock) { seg.Active = false; }
                    return;
                }

                HttpWebRequest req = null;
                try
                {
                    req = (HttpWebRequest)WebRequest.Create(_item.FinalUrl ?? _item.Url);
                    req.Method = "GET";
                    req.AllowAutoRedirect = true;
                    req.AllowReadStreamBuffering = false;
                    req.AutomaticDecompression = DecompressionMethods.None;
                    // Dedicated ConnectionGroupName forces an independent TCP connection per segment!
                    req.ConnectionGroupName = "md_seg_" + _item.Id + "_" + Interlocked.Increment(ref _connCounter);
                    req.KeepAlive = false;
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 20000;
                    req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0.0.0 Safari/537.36";
                    if (_item.Headers != null)
                    {
                        if (_item.Headers.ContainsKey("User-Agent")) req.UserAgent = _item.Headers["User-Agent"];
                        if (_item.Headers.ContainsKey("Referer")) req.Referer = _item.Headers["Referer"];
                        if (_item.Headers.ContainsKey("Cookie")) req.Headers["Cookie"] = _item.Headers["Cookie"];
                    }
                    req.AddRange(startByte, endByte);

                    lock (_activeRequests) { _activeRequests.Add(req); }

                    using (var segFs = new FileStream(PartPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 262144))
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var rs = resp.GetResponseStream())
                    {
                        segFs.Position = startByte;
                        byte[] buf = new byte[262144];
                        int n;
                        while (!_aborted && (n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            int toWrite;
                            bool finishedSeg = false;
                            lock (_segLock)
                            {
                                long curPos = seg.Start + seg.Done;
                                long allowed = (seg.End - curPos) + 1;
                                if (allowed <= 0)
                                {
                                    seg.Active = false;
                                    break;
                                }
                                toWrite = (int)Math.Min(n, allowed);
                                seg.Done += toWrite;
                                if (seg.Start + seg.Done > seg.End)
                                {
                                    seg.Active = false;
                                    finishedSeg = true;
                                }
                            }

                            segFs.Write(buf, 0, toWrite);
                            Interlocked.Add(ref _atomicDoneBytes, toWrite);

                            long limit = _getSpeedLimitBytes();
                            if (limit > 0 && _item.Speed > limit)
                            {
                                int active = Math.Max(1, _item.ActiveConnections);
                                int sleepMs = (int)Math.Min(200, (toWrite * 1000L) / Math.Max(1024L, limit / active));
                                if (sleepMs > 5) Thread.Sleep(sleepMs);
                            }

                            if (finishedSeg) break;
                        }
                    }

                    lock (_activeRequests) { _activeRequests.Remove(req); }

                    bool complete;
                    lock (_segLock)
                    {
                        complete = (seg.Start + seg.Done > seg.End);
                        if (complete) seg.Active = false;
                    }
                    if (complete) return;
                }
                catch (Exception)
                {
                    if (req != null) { lock (_activeRequests) { _activeRequests.Remove(req); } }
                    if (_aborted) return;
                    bool complete;
                    lock (_segLock) { complete = (seg.Start + seg.Done > seg.End); }
                    if (complete)
                    {
                        lock (_segLock) { seg.Active = false; }
                        return;
                    }
                    if (attempt == 4)
                    {
                        lock (_segLock) { seg.Active = false; }
                        throw;
                    }
                    Thread.Sleep(600 * (attempt + 1));
                }
            }
        }

        private void DownloadSingleStream()
        {
            var req = (HttpWebRequest)WebRequest.Create(_item.FinalUrl ?? _item.Url);
            req.Method = "GET";
            req.AllowAutoRedirect = true;
            req.AllowReadStreamBuffering = false;
            req.AutomaticDecompression = DecompressionMethods.None;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0.0.0 Safari/537.36";
            lock (_activeRequests) { _activeRequests.Add(req); }
            try
            {
                using (var segFs = new FileStream(PartPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 262144))
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rs = resp.GetResponseStream())
                {
                    byte[] buf = new byte[262144];
                    int n;
                    long pos = 0;
                    while (!_aborted && (n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        segFs.Write(buf, 0, n);
                        pos += n;
                        Interlocked.Exchange(ref _atomicDoneBytes, pos);
                        _item.DoneBytes = pos;
                        if (_item.Segments.Count > 0) _item.Segments[0].Done = pos;
                    }
                }
            }
            finally
            {
                lock (_activeRequests) { _activeRequests.Remove(req); }
            }
        }
    }
}
