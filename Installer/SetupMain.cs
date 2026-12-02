using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MohamedDownloaderSetup
{
    public class SetupWindow : Window
    {
        private CheckBox _chkDesktop;
        private CheckBox _chkStartWithWin;
        private CheckBox _chkMagnet;
        private CheckBox _chkLaunch;
        private Button _btnInstall;
        private TextBlock _lblStatus;

        public SetupWindow()
        {
            Title = "Mohamed Downloader 2.0 Setup";
            Width = 500;
            Height = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#12151E"));
            Foreground = Brushes.White;

            var border = new Border
            {
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CC2FF")),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(24)
            };

            var root = new DockPanel();

            // Header
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
            DockPanel.SetDock(head, Dock.Top);
            var closeBtn = new Button
            {
                Content = "✕",
                Width = 30,
                Height = 28,
                Background = Brushes.Transparent,
                Foreground = Brushes.LightGray,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            DockPanel.SetDock(closeBtn, Dock.Right);
            closeBtn.Click += (s, e) => Close();
            head.Children.Add(closeBtn);

            var brandRow = new StackPanel { Orientation = Orientation.Horizontal };
            var logo = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(11),
                Background = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString("#0EA5E9"),
                    (Color)ColorConverter.ConvertFromString("#4F46E5"),
                    45),
                Margin = new Thickness(0, 0, 12, 0)
            };
            logo.Child = new TextBlock { Text = "M", FontSize = 24, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            brandRow.Children.Add(logo);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock { Text = "Mohamed Downloader 2.0", FontSize = 19, FontWeight = FontWeights.ExtraBold });
            titleStack.Children.Add(new TextBlock { Text = "Native Windows 11 64x Download, Video & Torrent Manager", FontSize = 12, Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")) });
            brandRow.Children.Add(titleStack);
            head.Children.Add(brandRow);
            head.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            root.Children.Add(head);

            // Footer
            var foot = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            DockPanel.SetDock(foot, Dock.Bottom);
            _btnInstall = new Button
            {
                Content = "⬇  Install Now",
                Width = 150,
                Height = 38,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0EA5E9")),
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 13.5,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            DockPanel.SetDock(_btnInstall, Dock.Right);
            _btnInstall.Click += RunInstall;
            foot.Children.Add(_btnInstall);

            _lblStatus = new TextBlock { Text = "Installs for current user (no admin rights required).", FontSize = 12, Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")), VerticalAlignment = VerticalAlignment.Center };
            foot.Children.Add(_lblStatus);
            root.Children.Add(foot);

            // Options Body
            var opts = new StackPanel { Margin = new Thickness(4, 6, 4, 0) };
            opts.Children.Add(new TextBlock { Text = "Installation Options:", FontWeight = FontWeights.Bold, FontSize = 13.5, Margin = new Thickness(0, 0, 0, 10) });

            _chkDesktop = MakeOption("Create Desktop shortcut", true);
            _chkStartWithWin = MakeOption("Start automatically with Windows (in system tray)", true);
            _chkMagnet = MakeOption("Open magnet links, .torrent files & register Browser Extension host", true);
            _chkLaunch = MakeOption("Launch Mohamed Downloader after setup completes", true);

            opts.Children.Add(_chkDesktop);
            opts.Children.Add(_chkStartWithWin);
            opts.Children.Add(_chkMagnet);
            opts.Children.Add(_chkLaunch);

            root.Children.Add(opts);
            border.Child = root;
            Content = border;
        }

        private CheckBox MakeOption(string text, bool isChecked)
        {
            return new CheckBox
            {
                Content = text,
                IsChecked = isChecked,
                Foreground = Brushes.White,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private void RunInstall(object sender, RoutedEventArgs e)
        {
            _btnInstall.IsEnabled = false;
            _lblStatus.Text = "Installing Mohamed Downloader...";
            try
            {
                foreach (var p in Process.GetProcessesByName("MohamedDownloader"))
                {
                    try { p.Kill(); p.WaitForExit(2000); } catch { }
                }

                string localPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Mohamed Downloader");
                if (!Directory.Exists(localPrograms)) Directory.CreateDirectory(localPrograms);

                using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("MohamedDownloaderSetup.payload.zip"))
                {
                    if (res == null) throw new Exception("Embedded installer payload missing");
                    string tmpZip = Path.Combine(Path.GetTempPath(), "md_setup_" + Guid.NewGuid().ToString("N") + ".zip");
                    using (var fs = File.Create(tmpZip)) res.CopyTo(fs);
                    using (ZipArchive za = ZipFile.OpenRead(tmpZip))
                    {
                        foreach (ZipArchiveEntry entry in za.Entries)
                        {
                            string dest = Path.Combine(localPrograms, entry.FullName);
                            string dir = Path.GetDirectoryName(dest);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            if (!string.IsNullOrEmpty(entry.Name))
                                entry.ExtractToFile(dest, true);
                        }
                    }
                    try { File.Delete(tmpZip); } catch { }
                }

                string exePath = Path.Combine(localPrograms, "MohamedDownloader.exe");
                string uninstPath = Path.Combine(localPrograms, "Uninstall.exe");

                // Start Menu shortcut (always)
                string startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Mohamed Downloader.lnk");
                CreateShortcut(startMenu, exePath, localPrograms);

                if (_chkDesktop.IsChecked == true)
                {
                    string desk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Mohamed Downloader.lnk");
                    CreateShortcut(desk, exePath, localPrograms);
                }

                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null)
                    {
                        if (_chkStartWithWin.IsChecked == true)
                            runKey.SetValue("MohamedDownloader", "\"" + exePath + "\" --minimized");
                        else
                            runKey.DeleteValue("MohamedDownloader", false);
                    }
                }

                if (_chkMagnet.IsChecked == true)
                {
                    RegisterAssociationsAndNativeHost(exePath);
                }

                // Register in Windows Settings -> Apps (Uninstall)
                using (RegistryKey uk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\MohamedDownloader"))
                {
                    uk.SetValue("DisplayName", "Mohamed Downloader");
                    uk.SetValue("DisplayVersion", "2.0");
                    uk.SetValue("Publisher", "Mohamed Badawy");
                    uk.SetValue("DisplayIcon", exePath);
                    uk.SetValue("InstallLocation", localPrograms);
                    uk.SetValue("UninstallString", "\"" + uninstPath + "\"");
                    uk.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    uk.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }

                _lblStatus.Text = "✓ Installed successfully!";
                if (_chkLaunch.IsChecked == true)
                {
                    Process.Start(new ProcessStartInfo { FileName = exePath, WorkingDirectory = localPrograms, UseShellExecute = true });
                }
                Close();
            }
            catch (Exception ex)
            {
                _btnInstall.IsEnabled = true;
                _lblStatus.Text = "Error: " + ex.Message;
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string workDir)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(t);
                dynamic sc = shell.CreateShortcut(lnkPath);
                sc.TargetPath = targetPath;
                sc.WorkingDirectory = workDir;
                sc.IconLocation = targetPath + ",0";
                sc.Description = "Mohamed Downloader 2.0";
                sc.Save();
            }
            catch { }
        }

        private static void RegisterAssociationsAndNativeHost(string exePath)
        {
            string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MohamedDownloader");
            if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
            string hostJsonPath = Path.Combine(dataDir, "com.mohamed.downloader.json");
            string escaped = exePath.Replace("\\", "\\\\");
            string json = "{\r\n  \"name\": \"com.mohamed.downloader\",\r\n  \"description\": \"Mohamed Downloader\",\r\n  \"path\": \"" + escaped + "\",\r\n  \"type\": \"stdio\",\r\n  \"allowed_origins\": [\"chrome-extension://gmlcicdjdhhjendpmoedgmhfhegpebkk/\"]\r\n}";
            File.WriteAllText(hostJsonPath, json, Encoding.UTF8);

            foreach (string k in new[]
            {
                @"Software\Google\Chrome\NativeMessagingHosts\com.mohamed.downloader",
                @"Software\Microsoft\Edge\NativeMessagingHosts\com.mohamed.downloader",
                @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts\com.mohamed.downloader"
            })
            {
                using (var rk = Registry.CurrentUser.CreateSubKey(k)) rk.SetValue("", hostJsonPath);
            }

            using (var mag = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet"))
            {
                mag.SetValue("", "URL:Magnet Protocol");
                mag.SetValue("URL Protocol", "");
                using (var cmd = mag.CreateSubKey(@"shell\open\command")) cmd.SetValue("", "\"" + exePath + "\" \"%1\"");
            }
            using (var prog = Registry.CurrentUser.CreateSubKey(@"Software\Classes\MohamedDownloader.Torrent"))
            {
                prog.SetValue("", "BitTorrent File");
                using (var cmd = prog.CreateSubKey(@"shell\open\command")) cmd.SetValue("", "\"" + exePath + "\" \"%1\"");
            }
            using (var ext = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.torrent"))
            {
                ext.SetValue("", "MohamedDownloader.Torrent");
            }
        }

        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.Run(new SetupWindow());
        }
    }
}
