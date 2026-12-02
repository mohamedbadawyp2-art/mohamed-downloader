using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MohamedDownloader
{
    public static class NativeMessagingAndIpc
    {
        public const string PipeName = "MohamedDownloader_NativePipe_v2";

        /// <summary>
        /// Chrome/Edge/Brave launches the native host with argument "chrome-extension://ID/"
        /// and communicates over stdin/stdout using 4-byte length-prefixed UTF-8 JSON.
        /// ZERO localhost / ZERO HTTP ports!
        /// </summary>
        public static bool IsBrowserNativeMessagingInvocation(string[] args)
        {
            if (args == null || args.Length == 0) return false;
            foreach (string a in args)
            {
                if (a.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) ||
                    a.StartsWith("moz-extension://", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static void RunStdioNativeMessagingLoop()
        {
            Stream stdin = Console.OpenStandardInput();
            Stream stdout = Console.OpenStandardOutput();
            byte[] lenBuf = new byte[4];

            while (true)
            {
                int read = ReadExact(stdin, lenBuf, 4);
                if (read < 4) break;
                int msgLen = BitConverter.ToInt32(lenBuf, 0);
                if (msgLen <= 0 || msgLen > 10 * 1024 * 1024) break;

                byte[] payload = new byte[msgLen];
                if (ReadExact(stdin, payload, msgLen) < msgLen) break;

                string json = Encoding.UTF8.GetString(payload);
                var js = FormatUtil.CreateJson();
                Dictionary<string, object> msg = null;
                try { msg = js.Deserialize<Dictionary<string, object>>(json); } catch { }

                string type = (msg != null && msg.ContainsKey("type")) ? Convert.ToString(msg["type"]) : "";
                if (type == "ping")
                {
                    WriteNativeReply(stdout, "{\"ok\":true,\"version\":\"" + AppPaths.AppVersion + "\"}");
                    continue;
                }

                // Ensure GUI app is running, then forward JSON over Named Pipe
                bool sent = SendToRunningGui(json, true);
                WriteNativeReply(stdout, sent ? "{\"ok\":true}" : "{\"ok\":false}");
            }
        }

        private static int ReadExact(Stream s, byte[] buf, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int n = s.Read(buf, offset, count - offset);
                if (n <= 0) break;
                offset += n;
            }
            return offset;
        }

        private static void WriteNativeReply(Stream stdout, string json)
        {
            byte[] data = Encoding.UTF8.GetBytes(json);
            byte[] len = BitConverter.GetBytes(data.Length);
            stdout.Write(len, 0, 4);
            stdout.Write(data, 0, data.Length);
            stdout.Flush();
        }

        public static bool SendToRunningGui(string jsonPayload, bool spawnIfNotRunning)
        {
            if (TryWritePipe(jsonPayload, 500)) return true;
            if (!spawnIfNotRunning) return false;

            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "--tray-wakeup",
                    UseShellExecute = false
                });
                for (int i = 0; i < 20; i++)
                {
                    Thread.Sleep(200);
                    if (TryWritePipe(jsonPayload, 400)) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryWritePipe(string jsonPayload, int timeoutMs)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    client.Connect(timeoutMs);
                    byte[] bytes = Encoding.UTF8.GetBytes(jsonPayload);
                    client.Write(bytes, 0, bytes.Length);
                    client.Flush();
                    return true;
                }
            }
            catch { return false; }
        }

        public static void StartPipeServer(Action<string> onMessageReceived)
        {
            Task.Run(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 10, PipeTransmissionMode.Byte))
                        {
                            server.WaitForConnection();
                            using (var sr = new StreamReader(server, Encoding.UTF8))
                            {
                                string msg = sr.ReadToEnd();
                                if (!string.IsNullOrWhiteSpace(msg) && onMessageReceived != null)
                                    onMessageReceived(msg);
                            }
                        }
                    }
                    catch { Thread.Sleep(250); }
                }
            });
        }
    }

    public static class WindowsIntegration
    {
        public static string ExtensionFolder
        {
            get
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string p1 = Path.Combine(baseDir, "browser-extension");
                if (Directory.Exists(p1)) return p1;
                string p2 = Path.Combine(baseDir, "extension");
                return p2;
            }
        }

        public static void RegisterNativeMessagingHosts()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string manifestPath = Path.Combine(AppPaths.DataDir, AppPaths.NativeHostName + ".json");
                string escapedExe = exePath.Replace("\\", "\\\\");
                string json = "{\r\n" +
                              "  \"name\": \"" + AppPaths.NativeHostName + "\",\r\n" +
                              "  \"description\": \"Mohamed Downloader Native Host\",\r\n" +
                              "  \"path\": \"" + escapedExe + "\",\r\n" +
                              "  \"type\": \"stdio\",\r\n" +
                              "  \"allowed_origins\": [\r\n" +
                              "    \"chrome-extension://" + AppPaths.ExtensionId + "/\"\r\n" +
                              "  ]\r\n" +
                              "}";
                File.WriteAllText(manifestPath, json, Encoding.UTF8);

                string[] regKeys = new[]
                {
                    @"Software\Google\Chrome\NativeMessagingHosts\" + AppPaths.NativeHostName,
                    @"Software\Microsoft\Edge\NativeMessagingHosts\" + AppPaths.NativeHostName,
                    @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts\" + AppPaths.NativeHostName
                };
                foreach (string k in regKeys)
                {
                    using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(k))
                    {
                        if (rk != null) rk.SetValue("", manifestPath, RegistryValueKind.String);
                    }
                }
            }
            catch { }
        }

        public static void RegisterMagnetAndTorrentAssociations(string exePath)
        {
            try
            {
                // magnet: URL protocol
                using (var mag = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet"))
                {
                    mag.SetValue("", "URL:Magnet Protocol");
                    mag.SetValue("URL Protocol", "");
                    using (var ic = mag.CreateSubKey("DefaultIcon")) ic.SetValue("", "\"" + exePath + "\",0");
                    using (var cmd = mag.CreateSubKey(@"shell\open\command"))
                        cmd.SetValue("", "\"" + exePath + "\" \"%1\"");
                }

                // .torrent ProgID
                using (var prog = Registry.CurrentUser.CreateSubKey(@"Software\Classes\MohamedDownloader.Torrent"))
                {
                    prog.SetValue("", "BitTorrent File (Mohamed Downloader)");
                    using (var ic = prog.CreateSubKey("DefaultIcon")) ic.SetValue("", "\"" + exePath + "\",0");
                    using (var cmd = prog.CreateSubKey(@"shell\open\command"))
                        cmd.SetValue("", "\"" + exePath + "\" \"%1\"");
                }
                using (var ext = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.torrent"))
                {
                    ext.SetValue("", "MohamedDownloader.Torrent");
                }
            }
            catch { }
        }

        public static void SetStartWithWindows(bool enable)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk == null) return;
                    if (enable) rk.SetValue("MohamedDownloader", "\"" + exePath + "\" --minimized");
                    else rk.DeleteValue("MohamedDownloader", false);
                }
            }
            catch { }
        }
    }
}
