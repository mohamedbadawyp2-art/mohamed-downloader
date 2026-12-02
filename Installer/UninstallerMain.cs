using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace MohamedDownloaderUninstaller
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            if (MessageBox.Show("Uninstall Mohamed Downloader?\n(Your downloaded files and history will be kept.)", "Mohamed Downloader Uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            foreach (var p in Process.GetProcessesByName("MohamedDownloader"))
            {
                try { p.Kill(); p.WaitForExit(2000); } catch { }
            }

            try
            {
                string startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Mohamed Downloader.lnk");
                if (File.Exists(startMenu)) File.Delete(startMenu);
                string desk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Mohamed Downloader.lnk");
                if (File.Exists(desk)) File.Delete(desk);

                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\MohamedDownloader", false);
                using (var rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk != null) rk.DeleteValue("MohamedDownloader", false);
                }
            }
            catch { }

            string appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c ping 127.0.0.1 -n 2 > nul & rmdir /s /q \"" + appDir + "\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
    }
}
