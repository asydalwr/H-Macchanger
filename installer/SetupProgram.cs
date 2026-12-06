using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("H-Macchanger Setup")]
[assembly: AssemblyProduct("H-Macchanger Installer")]
[assembly: AssemblyCompany("asydalwr")]
[assembly: AssemblyCopyright("Copyright © 2026 asydalwr (https://github.com/asydalwr)")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace LocalMacStudio.Setup
{
    internal static class Program
    {
        internal const string AppName = "H-Macchanger";
        internal const string AppExeName = "H-Macchanger.exe";
        internal const string AppVersion = "1.0.0";
        internal const string Publisher = "asydalwr (github.com/asydalwr)";
        internal const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\H-Macchanger";

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool silent = false;
            bool uninstall = false;
            string customDir = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? string.Empty).Trim();
                if (a.Equals("/S", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("/silent", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("-silent", StringComparison.OrdinalIgnoreCase))
                {
                    silent = true;
                }
                else if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase) ||
                         a.Equals("-uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    uninstall = true;
                }
                else if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))
                {
                    customDir = a.Substring(5).Trim('"');
                }
            }

            if (uninstall)
            {
                return InstallerEngine.RunUninstall(silent, customDir);
            }

            if (silent)
            {
                string target = string.IsNullOrEmpty(customDir) ? InstallerEngine.GetDefaultInstallDir() : customDir;
                try
                {
                    InstallerEngine.Install(target, true, true, null);
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return 1;
                }
            }

            Application.Run(new SetupWizardForm());
            return 0;
        }
    }

    internal static class InstallerEngine
    {
        public static string GetDefaultInstallDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "H-Macchanger");
        }

        public static bool IsDotNet10DesktopInstalled()
        {
            try
            {
                string baseDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "dotnet",
                    "shared",
                    "Microsoft.WindowsDesktop.App");

                if (!Directory.Exists(baseDir))
                {
                    return false;
                }

                string[] dirs = Directory.GetDirectories(baseDir, "10.*");
                return dirs.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static Icon LoadEmbeddedIcon()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("LocalMacStudio.App.ico"))
                {
                    if (s != null)
                    {
                        return new Icon(s);
                    }
                }
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        public static void Install(
            string installDir,
            bool createDesktopShortcut,
            bool createStartMenuShortcut,
            Action<int, string> progressCallback)
        {
            if (string.IsNullOrWhiteSpace(installDir))
            {
                throw new ArgumentException("Install directory cannot be empty.");
            }

            Report(progressCallback, 10, "Preparing installation directory...");
            Directory.CreateDirectory(installDir);

            string tempZip = Path.Combine(Path.GetTempPath(), "HMacchanger_Payload_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                Report(progressCallback, 25, "Extracting H-Macchanger application files...");
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream resStream = asm.GetManifestResourceStream("LocalMacStudio.Payload.zip"))
                {
                    if (resStream == null)
                    {
                        throw new InvalidOperationException("Embedded application payload was not found.");
                    }

                    using (FileStream fs = File.Create(tempZip))
                    {
                        resStream.CopyTo(fs);
                    }
                }

                Report(progressCallback, 55, "Installing binaries...");
                using (ZipArchive archive = ZipFile.OpenRead(tempZip))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string destinationPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                        if (!destinationPath.StartsWith(Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            Directory.CreateDirectory(destinationPath);
                        }
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
                            entry.ExtractToFile(destinationPath, true);
                        }
                    }
                }

                Report(progressCallback, 75, "Registering uninstaller and shortcuts...");
                string exePath = Path.Combine(installDir, Program.AppExeName);
                string uninstallerExe = Path.Combine(installDir, "uninstall.exe");
                try
                {
                    string selfPath = Assembly.GetExecutingAssembly().Location;
                    if (!string.Equals(selfPath, uninstallerExe, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(selfPath, uninstallerExe, true);
                    }
                }
                catch
                {
                }

                if (createStartMenuShortcut)
                {
                    string startMenuDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        Program.AppName);
                    Directory.CreateDirectory(startMenuDir);
                    CreateShortcut(
                        Path.Combine(startMenuDir, "H-Macchanger.lnk"),
                        exePath,
                        installDir,
                        "H-Macchanger - Windows MAC Address Manager");
                }

                if (createDesktopShortcut)
                {
                    string desktopLnk = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        "H-Macchanger.lnk");
                    CreateShortcut(
                        desktopLnk,
                        exePath,
                        installDir,
                        "H-Macchanger");
                }

                Report(progressCallback, 90, "Writing Windows uninstall metadata...");
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.UninstallRegKey))
                {
                    if (key != null)
                    {
                        key.SetValue("DisplayName", Program.AppName);
                        key.SetValue("DisplayVersion", Program.AppVersion);
                        key.SetValue("Publisher", Program.Publisher);
                        key.SetValue("URLInfoAbout", "https://github.com/asydalwr");
                        key.SetValue("InstallLocation", installDir);
                        key.SetValue("DisplayIcon", exePath + ",0");
                        key.SetValue("UninstallString", "\"" + uninstallerExe + "\" /uninstall");
                        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                }

                Report(progressCallback, 100, "Installation completed successfully.");
            }
            finally
            {
                try
                {
                    if (File.Exists(tempZip))
                    {
                        File.Delete(tempZip);
                    }
                }
                catch
                {
                }
            }
        }

        public static int RunUninstall(bool silent, string customDir)
        {
            string installDir = customDir;
            if (string.IsNullOrEmpty(installDir))
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Program.UninstallRegKey))
                    {
                        if (key != null)
                        {
                            installDir = key.GetValue("InstallLocation") as string;
                        }
                    }
                }
                catch
                {
                }
            }

            if (string.IsNullOrEmpty(installDir))
            {
                installDir = GetDefaultInstallDir();
            }

            if (!silent)
            {
                DialogResult dr = MessageBox.Show(
                    "Remove H-Macchanger from:\n" + installDir + "\n\n(Your local history database under %LocalAppData%\\H-Macchanger will be preserved.)",
                    "Uninstall H-Macchanger",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (dr != DialogResult.Yes)
                {
                    return 0;
                }
            }

            try
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Program.AppName);
                if (Directory.Exists(startMenuDir))
                {
                    Directory.Delete(startMenuDir, true);
                }

                string desktopLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "H-Macchanger.lnk");
                if (File.Exists(desktopLnk))
                {
                    File.Delete(desktopLnk);
                }

                Registry.CurrentUser.DeleteSubKeyTree(Program.UninstallRegKey, false);

                if (Directory.Exists(installDir))
                {
                    foreach (string file in Directory.GetFiles(installDir))
                    {
                        if (!file.EndsWith("uninstall.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(file); } catch { }
                        }
                    }
                    foreach (string dir in Directory.GetDirectories(installDir))
                    {
                        try { Directory.Delete(dir, true); } catch { }
                    }
                }

                if (!silent)
                {
                    MessageBox.Show("H-Macchanger has been uninstalled.", "H-Macchanger", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    MessageBox.Show("Uninstall error: " + ex.Message, "H-Macchanger", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return 1;
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetExe, string workingDir, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return;
            }

            object shell = Activator.CreateInstance(shellType);
            try
            {
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });

                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe + ",0" });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Marshal.FinalReleaseComObject(shortcut);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }

        private static void Report(Action<int, string> cb, int pct, string msg)
        {
            if (cb != null)
            {
                cb(pct, msg);
            }
        }
    }

    internal sealed class SetupWizardForm : Form
    {
        private bool _isArabic = true;
        private readonly Panel _headerPanel;
        private readonly PictureBox _iconBox;
        private readonly Label _lblTitle;
        private readonly Label _lblSubtitle;
        private readonly Button _btnLang;
        private readonly Label _lblRuntimeStatus;
        private readonly Label _lblPath;
        private readonly TextBox _txtPath;
        private readonly Button _btnBrowse;
        private readonly CheckBox _chkDesktop;
        private readonly CheckBox _chkStartMenu;
        private readonly CheckBox _chkLaunch;
        private readonly ProgressBar _progress;
        private readonly Label _lblStatus;
        private readonly Label _lblDeveloper;
        private readonly Button _btnInstall;
        private readonly Button _btnCancel;

        public SetupWizardForm()
        {
            Icon appIcon = InstallerEngine.LoadEmbeddedIcon();
            Icon = appIcon;
            Text = "H-Macchanger Setup v1.0.0";
            Size = new Size(600, 495);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 23, 42);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Segoe UI", 9.5f);

            _headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 88,
                BackColor = Color.FromArgb(17, 24, 39)
            };

            _iconBox = new PictureBox
            {
                Size = new Size(54, 54),
                Location = new Point(22, 17),
                SizeMode = PictureBoxSizeMode.StretchImage,
                Image = new Icon(appIcon, new Size(64, 64)).ToBitmap()
            };

            _lblTitle = new Label
            {
                Location = new Point(90, 16),
                Size = new Size(370, 28),
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = Color.FromArgb(96, 165, 250)
            };

            _lblSubtitle = new Label
            {
                Location = new Point(90, 46),
                Size = new Size(370, 24),
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(203, 213, 225)
            };

            _btnLang = new Button
            {
                Location = new Point(478, 26),
                Size = new Size(88, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            _btnLang.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
            _btnLang.Click += delegate { _isArabic = !_isArabic; ApplyLanguage(); };

            _headerPanel.Controls.Add(_iconBox);
            _headerPanel.Controls.Add(_lblTitle);
            _headerPanel.Controls.Add(_lblSubtitle);
            _headerPanel.Controls.Add(_btnLang);

            _lblRuntimeStatus = new Label
            {
                Location = new Point(24, 104),
                Size = new Size(536, 26),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            _lblPath = new Label
            {
                Location = new Point(24, 142),
                Size = new Size(536, 22),
                ForeColor = Color.FromArgb(203, 213, 225)
            };

            _txtPath = new TextBox
            {
                Location = new Point(24, 168),
                Size = new Size(432, 28),
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Text = InstallerEngine.GetDefaultInstallDir()
            };

            _btnBrowse = new Button
            {
                Location = new Point(466, 167),
                Size = new Size(94, 29),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            _btnBrowse.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
            _btnBrowse.Click += OnBrowseClick;

            _chkStartMenu = new CheckBox
            {
                Location = new Point(24, 214),
                Size = new Size(536, 24),
                Checked = true,
                ForeColor = Color.FromArgb(248, 250, 252)
            };

            _chkDesktop = new CheckBox
            {
                Location = new Point(24, 244),
                Size = new Size(536, 24),
                Checked = true,
                ForeColor = Color.FromArgb(248, 250, 252)
            };

            _chkLaunch = new CheckBox
            {
                Location = new Point(24, 274),
                Size = new Size(536, 24),
                Checked = true,
                ForeColor = Color.FromArgb(248, 250, 252)
            };

            _progress = new ProgressBar
            {
                Location = new Point(24, 314),
                Size = new Size(536, 18),
                Minimum = 0,
                Maximum = 100
            };

            _lblStatus = new Label
            {
                Location = new Point(24, 338),
                Size = new Size(536, 22),
                ForeColor = Color.FromArgb(148, 163, 184)
            };

            _lblDeveloper = new Label
            {
                Location = new Point(24, 366),
                Size = new Size(536, 22),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(148, 163, 184),
                Text = "Developer: github.com/asydalwr  |  Tel: +967776797221  |  IG/FB: riv.m4  |  TG: @riv_m4"
            };

            _btnInstall = new Button
            {
                Location = new Point(316, 404),
                Size = new Size(134, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnInstall.Click += OnInstallClick;

            _btnCancel = new Button
            {
                Location = new Point(460, 404),
                Size = new Size(100, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
            _btnCancel.Click += delegate { Close(); };

            Controls.Add(_headerPanel);
            Controls.Add(_lblRuntimeStatus);
            Controls.Add(_lblPath);
            Controls.Add(_txtPath);
            Controls.Add(_btnBrowse);
            Controls.Add(_chkStartMenu);
            Controls.Add(_chkDesktop);
            Controls.Add(_chkLaunch);
            Controls.Add(_progress);
            Controls.Add(_lblStatus);
            Controls.Add(_lblDeveloper);
            Controls.Add(_btnInstall);
            Controls.Add(_btnCancel);

            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            bool hasNet10 = InstallerEngine.IsDotNet10DesktopInstalled();
            RightToLeft = _isArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = _isArabic;

            if (_isArabic)
            {
                _lblTitle.Text = "مثبت H-Macchanger v1.0.0";
                _lblSubtitle.Text = "أداة إدارة وتغيير عناوين MAC لبطاقات الشبكة في Windows";
                _btnLang.Text = "English";
                _lblRuntimeStatus.Text = hasNet10
                    ? "✓ بيئة التشغيل .NET 10 Desktop Runtime متوفرة وجاهزة."
                    : "⚠ تنبيه: يلزم توفر .NET 10 Desktop Runtime (x64) لتشغيل التطبيق.";
                _lblRuntimeStatus.ForeColor = hasNet10 ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 191, 36);
                _lblPath.Text = "مجلد التثبيت:";
                _btnBrowse.Text = "استعراض...";
                _chkStartMenu.Text = "إنشاء اختصار في قائمة ابدأ (Start Menu)";
                _chkDesktop.Text = "إنشاء اختصار على سطح المكتب";
                _chkLaunch.Text = "تشغيل H-Macchanger بعد اكتمال التثبيت";
                _btnInstall.Text = "تثبيت الآن";
                _btnCancel.Text = "إغلاق";
                _lblStatus.Text = "جاهز للتثبيت.";
            }
            else
            {
                _lblTitle.Text = "H-Macchanger Setup v1.0.0";
                _lblSubtitle.Text = "Windows Network Adapter & MAC Address Manager";
                _btnLang.Text = "العربية";
                _lblRuntimeStatus.Text = hasNet10
                    ? "✓ .NET 10 Windows Desktop Runtime detected."
                    : "⚠ Warning: .NET 10 Windows Desktop Runtime (x64) is required to run the app.";
                _lblRuntimeStatus.ForeColor = hasNet10 ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 191, 36);
                _lblPath.Text = "Installation Folder:";
                _btnBrowse.Text = "Browse...";
                _chkStartMenu.Text = "Create Start Menu shortcut";
                _chkDesktop.Text = "Create Desktop shortcut";
                _chkLaunch.Text = "Launch H-Macchanger after installation";
                _btnInstall.Text = "Install Now";
                _btnCancel.Text = "Close";
                _lblStatus.Text = "Ready to install.";
            }
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.SelectedPath = _txtPath.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtPath.Text = Path.Combine(dlg.SelectedPath, "H-Macchanger");
                }
            }
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            _btnInstall.Enabled = false;
            _btnBrowse.Enabled = false;
            _txtPath.Enabled = false;

            string targetDir = _txtPath.Text.Trim();
            bool desktop = _chkDesktop.Checked;
            bool startMenu = _chkStartMenu.Checked;
            bool launch = _chkLaunch.Checked;

            try
            {
                InstallerEngine.Install(targetDir, desktop, startMenu, delegate(int pct, string msg)
                {
                    _progress.Value = Math.Min(100, Math.Max(0, pct));
                    _lblStatus.Text = msg;
                    Application.DoEvents();
                });

                _lblStatus.ForeColor = Color.FromArgb(74, 222, 128);
                _lblStatus.Text = _isArabic ? "تم التثبيت بنجاح!" : "Installation completed successfully!";

                if (launch)
                {
                    string exePath = Path.Combine(targetDir, Program.AppExeName);
                    if (File.Exists(exePath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = exePath,
                            WorkingDirectory = targetDir,
                            UseShellExecute = true
                        });
                    }
                }

                MessageBox.Show(
                    _isArabic ? "تم تثبيت H-Macchanger بنجاح في:\n" + targetDir : "H-Macchanger was installed successfully to:\n" + targetDir,
                    "H-Macchanger Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                Close();
            }
            catch (Exception ex)
            {
                _lblStatus.ForeColor = Color.FromArgb(248, 113, 113);
                _lblStatus.Text = ex.Message;
                _btnInstall.Enabled = true;
                _btnBrowse.Enabled = true;
                _txtPath.Enabled = true;
                MessageBox.Show(ex.Message, "Installation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
