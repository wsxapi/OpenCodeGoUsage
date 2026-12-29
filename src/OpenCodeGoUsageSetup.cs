// OpenCode Go 额度查询 —— 单文件安装程序（Windows 7 / 10 / 11）
//
// 来源标记
//   来源文件夹   : 脱敏复刻发布版（不包含本机路径）
//   所属应用程序 : opencode-go-usage
//   开发来源标签 : Codex开发
//   二创三创记录 : 脱敏复刻版（2026.12.27：单文件安装器，内嵌主程序与助手脚本，不含本机数据）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("OpenCode Go 额度查询 安装程序")]
[assembly: AssemblyProduct("opencode-go-usage")]
[assembly: AssemblyCompany("Codex开发")]
[assembly: AssemblyDescription("来源文件夹：脱敏复刻发布版（不包含本机路径）；所属应用程序：opencode-go-usage；开发来源标签：Codex开发；二创三创记录：脱敏复刻版（2026.12.27）")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace OpenCodeGoUsageSetup
{
    internal sealed class PayloadFile
    {
        public string Resource;
        public string FileName;
        public PayloadFile(string resource, string fileName) { Resource = resource; FileName = fileName; }
    }

    internal sealed class InstallResult
    {
        public bool Ok;
        public string Message = "";
        public string LogText = "";
        public string DestDir = "";
        public bool DesktopShortcut;
        public bool StartMenuShortcut;
        public bool AskedStartPin;
        public bool AskedTaskbarPin;
        public string StartPin = "";
        public string TaskbarPin = "";
    }

    internal static class SetupCore
    {
        public const string AppName = "OpenCode Go 额度查询";
        public const string AppExe = "OpenCodeGoUsage.exe";
        public const string UninstallExe = "Uninstall-OpenCodeGoUsage.exe";
        public const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenCodeGoUsage";
        public const string AppRegPath = @"Software\OpenCodeGoUsage";
        public const string VersionText = "1.0.0";
        public const string Publisher = "Codex开发";

        public const string RuntimeX64Resource = "payload_runtime_x64";
        public const string RuntimeX86Resource = "payload_runtime_x86";
        public const string RuntimeX64Dir = "runtime\\python38-x64";
        public const string RuntimeX86Dir = "runtime\\python38-x86";

        public static readonly PayloadFile[] Payload = new PayloadFile[]
        {
            new PayloadFile("payload_program", "OpenCodeGoUsage.exe"),
            new PayloadFile("payload_calls", "ccswitch-claude-calls.py"),
            new PayloadFile("payload_doctor", "ccswitch-doctor.py"),
            new PayloadFile("payload_findkey", "ccswitch-find-key.py"),
            new PayloadFile("payload_fixoc", "fix-opencode-session.py"),
            new PayloadFile("payload_fixcodex", "fix-codex-session.py"),
            new PayloadFile("payload_manifest", "OpenCodeGoUsage.manifest"),
            new PayloadFile("payload_readme", "README-初始状态使用说明.md"),
            new PayloadFile("payload_manual", "使用文档.md")
        };

        public static string DefaultInstallDir()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), "OpenCodeGoUsage");
        }

        public static string DesktopShortcutPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
        }

        public static string StartMenuShortcutPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
        }

        public static string LogPath()
        {
            return Path.Combine(Path.GetTempPath(), "OpenCodeGoUsage-Setup.log");
        }

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(LogPath(), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                }
            }
            catch { }
        }

        public static void CreateShortcut(string lnkPath, string targetExe, string workDir)
        {
            string parent = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) { Directory.CreateDirectory(parent); }
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) { throw new Exception("系统缺少 WScript.Shell，无法创建快捷方式"); }
            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type scType = sc.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { AppName + "（" + Publisher + "）" });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            try { Marshal.FinalReleaseComObject(sc); } catch { }
            try { Marshal.FinalReleaseComObject(shell); } catch { }
        }

        private static bool VerbMatches(string name, string kind)
        {
            if (string.IsNullOrEmpty(name)) { return false; }
            string n = name.ToLowerInvariant().Replace("&", "");
            if (n.IndexOf("取消") >= 0 || n.IndexOf("unpin") >= 0 || n.IndexOf("解除") >= 0) { return false; }
            bool isPin = n.IndexOf("固定") >= 0 || n.IndexOf("pin") >= 0 || n.IndexOf("锁定") >= 0;
            if (!isPin) { return false; }
            if (kind == "taskbar")
            {
                return n.IndexOf("任务栏") >= 0 || n.IndexOf("taskbar") >= 0 || n.IndexOf("工作列") >= 0;
            }
            return n.IndexOf("开始") >= 0 || n.IndexOf("start") >= 0 || n.IndexOf("開始") >= 0;
        }

        // 尝试通过 Shell 动词固定到任务栏 / 开始屏幕。
        // Windows 10/11 多数版本移除了第三方静默固定动词，此时返回提示文字，由用户右键手动固定。
        public static string TryPinShortcut(string lnkPath, string kind)
        {
            try
            {
                if (!File.Exists(lnkPath)) { return "快捷方式不存在，跳过自动固定"; }
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) { return "系统没有 Shell.Application，跳过自动固定"; }
                object shell = Activator.CreateInstance(shellType);
                object ns = shellType.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, new object[] { Path.GetDirectoryName(lnkPath) });
                if (ns == null) { return "无法打开快捷方式所在目录"; }
                object item = ns.GetType().InvokeMember("ParseName", BindingFlags.InvokeMethod, null, ns, new object[] { Path.GetFileName(lnkPath) });
                if (item == null) { return "找不到快捷方式"; }
                object verbs = item.GetType().InvokeMember("Verbs", BindingFlags.InvokeMethod, null, item, null);
                if (verbs == null) { return "系统没有提供固定命令"; }
                int count = Convert.ToInt32(verbs.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, verbs, null));
                string lastErr = "";
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        object verb = verbs.GetType().InvokeMember("Item", BindingFlags.InvokeMethod | BindingFlags.GetProperty, null, verbs, new object[] { i });
                        if (verb == null) { continue; }
                        string name = Convert.ToString(verb.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, verb, null));
                        if (!VerbMatches(name, kind)) { continue; }
                        verb.GetType().InvokeMember("DoIt", BindingFlags.InvokeMethod, null, verb, null);
                        return "已发送固定命令：" + name;
                    }
                    catch (Exception ex1)
                    {
                        Exception inner = ex1;
                        while (inner.InnerException != null) { inner = inner.InnerException; }
                        lastErr = inner.Message;
                    }
                }
                if (lastErr.Length > 0) { return "系统拒绝自动固定（" + lastErr + "），请右键手动固定"; }
                return "系统未提供固定命令（Windows 10/11 需右键手动固定）";
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null) { inner = inner.InnerException; }
                return "自动固定未成功（" + inner.Message + "）";
            }
        }

        public static InstallResult Install(string destDir, bool desktopShortcut, bool startMenuShortcut, bool pinStart, bool pinTaskbar, Action<string> sink)
        {
            StringBuilder sb = new StringBuilder();
            Action<string> L = delegate(string s)
            {
                sb.AppendLine(s);
                Log(s);
                if (sink != null) { sink(s); }
            };
            InstallResult r = new InstallResult();
            r.AskedStartPin = pinStart;
            r.AskedTaskbarPin = pinTaskbar;
            try
            {
                if (string.IsNullOrEmpty(destDir) || destDir.Trim().Length == 0) { throw new Exception("安装路径不能为空"); }
                string full = Path.GetFullPath(destDir.Trim());
                Directory.CreateDirectory(full);
                r.DestDir = full;
                L("安装目录：" + full);

                Assembly asm = Assembly.GetExecutingAssembly();
                foreach (PayloadFile pf in Payload)
                {
                    using (Stream s = asm.GetManifestResourceStream(pf.Resource))
                    {
                        if (s == null) { throw new Exception("安装包缺少内置文件：" + pf.Resource); }
                        string outPath = Path.Combine(full, pf.FileName);
                        try
                        {
                            if (File.Exists(outPath)) { File.SetAttributes(outPath, FileAttributes.Normal); }
                            using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                byte[] buf = new byte[81920];
                                int n;
                                while ((n = s.Read(buf, 0, buf.Length)) > 0) { fs.Write(buf, 0, n); }
                            }
                        }
                        catch (Exception ex)
                        {
                            throw new Exception("无法写入 " + outPath + "（可能程序正在运行，或该目录没有写入权限，请换一个目录或以管理员身份运行）：" + ex.Message);
                        }
                        L("已释放：" + pf.FileName);
                    }
                }

                // 按当前 Windows 架构只释放匹配的一套内置 Python 3.8.10 运行环境。
                string runtimeDirName = Environment.Is64BitOperatingSystem ? "python38-x64" : "python38-x86";
                string runtimeRes = Environment.Is64BitOperatingSystem ? RuntimeX64Resource : RuntimeX86Resource;
                string runtimeRoot = Path.Combine(full, "runtime");
                string runtimeDest = Path.Combine(runtimeRoot, runtimeDirName);
                try
                {
                    try { if (Directory.Exists(runtimeRoot)) { Directory.Delete(runtimeRoot, true); } } catch { }
                    Directory.CreateDirectory(runtimeDest);
                    Assembly rasm = Assembly.GetExecutingAssembly();
                    using (Stream rs = rasm.GetManifestResourceStream(runtimeRes))
                    {
                        if (rs == null) { throw new Exception("安装包缺少内置运行环境：" + runtimeRes); }
                        string zipTemp = Path.Combine(Path.GetTempPath(), "OpenCodeGoUsage-" + runtimeDirName + "-" + Guid.NewGuid().ToString("N") + ".zip");
                        try
                        {
                            using (FileStream fs = new FileStream(zipTemp, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                byte[] buf = new byte[81920];
                                int n;
                                while ((n = rs.Read(buf, 0, buf.Length)) > 0) { fs.Write(buf, 0, n); }
                            }
                            ZipFile.ExtractToDirectory(zipTemp, runtimeDest);
                        }
                        finally { TryDelete(zipTemp); }
                    }
                    string pyExe = Path.Combine(runtimeDest, "python.exe");
                    L("已释放内置 Python 运行环境（" + (Environment.Is64BitOperatingSystem ? "64 位" : "32 位") + "）：runtime\\" + runtimeDirName + (File.Exists(pyExe) ? "（python.exe 就绪，无需另装 Python）" : "（警告：未找到 python.exe）"));
                }
                catch (Exception ex)
                {
                    throw new Exception("释放内置 Python 运行环境失败：" + ex.Message);
                }

                string exePath = Path.Combine(full, AppExe);
                string uninstallPath = Path.Combine(full, UninstallExe);
                string self = Application.ExecutablePath;
                if (!string.Equals(self, uninstallPath, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Copy(self, uninstallPath, true); L("已写入卸载程序：" + UninstallExe); }
                    catch (Exception ex) { L("写入卸载程序失败（不影响程序使用）：" + ex.Message); }
                }

                if (desktopShortcut)
                {
                    try { CreateShortcut(DesktopShortcutPath(), exePath, full); r.DesktopShortcut = true; L("已创建桌面快捷方式：" + DesktopShortcutPath()); }
                    catch (Exception ex) { L("创建桌面快捷方式失败：" + ex.Message); }
                }
                // 固定到开始菜单 / 任务栏都以开始菜单快捷方式为基础；即使未勾选“创建开始菜单快捷方式”，只要勾选固定也会补建。
                if (startMenuShortcut || pinStart || pinTaskbar)
                {
                    try { CreateShortcut(StartMenuShortcutPath(), exePath, full); r.StartMenuShortcut = true; L("已创建开始菜单快捷方式：" + StartMenuShortcutPath()); }
                    catch (Exception ex) { L("创建开始菜单快捷方式失败：" + ex.Message); }
                }
                if (pinStart)
                {
                    if (r.StartMenuShortcut)
                    {
                        r.StartPin = TryPinShortcut(StartMenuShortcutPath(), "start");
                        L("固定到开始菜单 / 开始屏幕：" + r.StartPin);
                    }
                    else { r.StartPin = "开始菜单快捷方式创建失败，无法自动固定"; }
                }
                if (pinTaskbar)
                {
                    if (r.StartMenuShortcut)
                    {
                        r.TaskbarPin = TryPinShortcut(StartMenuShortcutPath(), "taskbar");
                        L("固定到任务栏：" + r.TaskbarPin);
                    }
                    else { r.TaskbarPin = "开始菜单快捷方式创建失败，无法自动固定"; }
                }

                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(AppRegPath))
                    {
                        k.SetValue("InstallDir", full);
                        k.SetValue("Version", VersionText);
                    }
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallRegPath))
                    {
                        k.SetValue("DisplayName", AppName);
                        k.SetValue("DisplayVersion", VersionText);
                        k.SetValue("Publisher", Publisher);
                        k.SetValue("InstallLocation", full);
                        k.SetValue("DisplayIcon", exePath);
                        k.SetValue("UninstallString", "\"" + uninstallPath + "\" --uninstall");
                        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                    L("已登记到控制面板 / 设置 → 应用（卸载项）");
                }
                catch (Exception ex)
                {
                    L("写入卸载登记项失败（不影响程序使用）：" + ex.Message);
                }

                r.Ok = true;
                r.Message = "安装完成";
                r.LogText = sb.ToString();
                return r;
            }
            catch (Exception ex)
            {
                r.Ok = false;
                r.Message = ex.Message;
                L("安装失败：" + ex.Message);
                r.LogText = sb.ToString();
                return r;
            }
        }

        public static string FindInstalledDir()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(AppRegPath))
                {
                    if (k != null)
                    {
                        string d = Convert.ToString(k.GetValue("InstallDir"));
                        if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) { return d; }
                    }
                }
            }
            catch { }
            try
            {
                string selfDir = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(selfDir) && File.Exists(Path.Combine(selfDir, AppExe))) { return selfDir; }
            }
            catch { }
            return "";
        }

        public static bool Uninstall(string installDir, out string logText)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                if (string.IsNullOrEmpty(installDir) || !Directory.Exists(installDir))
                {
                    logText = "找不到安装目录，可能已经卸载。";
                    return false;
                }
                string full = Path.GetFullPath(installDir).TrimEnd('\\');
                string self = Application.ExecutablePath;
                sb.AppendLine("卸载目录：" + full);

                string running = "";
                try
                {
                    foreach (Process p in Process.GetProcessesByName("OpenCodeGoUsage"))
                    {
                        try
                        {
                            if (p.MainModule != null && string.Equals(p.MainModule.FileName, Path.Combine(full, AppExe), StringComparison.OrdinalIgnoreCase)) { running = p.MainModule.FileName; }
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }
                if (running.Length > 0)
                {
                    logText = "程序正在运行（" + running + "），请先退出程序再卸载。";
                    return false;
                }

                TryDelete(DesktopShortcutPath());
                TryDelete(StartMenuShortcutPath());
                sb.AppendLine("已移除桌面 / 开始菜单快捷方式");

                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false); } catch { }
                try { Registry.CurrentUser.DeleteSubKeyTree(AppRegPath, false); } catch { }
                sb.AppendLine("已移除卸载登记信息");

                foreach (string f in Directory.GetFiles(full))
                {
                    if (string.Equals(f, self, StringComparison.OrdinalIgnoreCase)) { continue; }
                    try
                    {
                        File.SetAttributes(f, FileAttributes.Normal);
                        File.Delete(f);
                    }
                    catch (Exception ex) { sb.AppendLine("删除失败：" + Path.GetFileName(f) + "（" + ex.Message + "）"); }
                }

                // 延迟删除自身与安装目录
                string cmd = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + full + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmd);
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process.Start(psi);
                sb.AppendLine("卸载完成。");
                logText = sb.ToString();
                return true;
            }
            catch (Exception ex)
            {
                logText = "卸载失败：" + ex.Message;
                return false;
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        private TextBox txtDir;
        private CheckBox chkDesktop;
        private CheckBox chkStart;
        private CheckBox chkStartPin;
        private CheckBox chkTaskbarPin;
        private CheckBox chkRun;
        private TextBox txtLog;
        private Button btnInstall;
        private Button btnCancel;
        private bool busy;

        public SetupForm()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "OpenCode Go 额度查询 安装程序";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(720, 596);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei", 9F);

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = 64;
            head.BackColor = Color.FromArgb(11, 61, 46);
            Label t = new Label();
            t.Text = "OpenCode Go 额度查询 · 安装程序";
            t.ForeColor = Color.White;
            t.Font = new Font("Microsoft YaHei", 14F, FontStyle.Bold);
            t.AutoSize = true;
            t.Location = new Point(20, 10);
            head.Controls.Add(t);
            Label sub = new Label();
            sub.Text = "脱敏初始版 · 支持 Windows 7 / 10 / 11 · 不含任何本机数据与密钥";
            sub.ForeColor = Color.FromArgb(200, 230, 220);
            sub.AutoSize = true;
            sub.Location = new Point(22, 40);
            head.Controls.Add(sub);
            Controls.Add(head);

            Label l1 = new Label();
            l1.Text = "安装位置（可点击浏览选择其他文件夹）：";
            l1.AutoSize = true;
            l1.Location = new Point(22, 80);
            Controls.Add(l1);

            txtDir = new TextBox();
            txtDir.Location = new Point(22, 104);
            txtDir.Width = 560;
            txtDir.Text = SetupCore.DefaultInstallDir();
            Controls.Add(txtDir);

            Button btnBrowse = new Button();
            btnBrowse.Text = "浏览...";
            btnBrowse.Location = new Point(592, 102);
            btnBrowse.Size = new Size(100, 28);
            btnBrowse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "选择 OpenCode Go 额度查询的安装目录";
                    dlg.ShowNewFolderButton = true;
                    if (Directory.Exists(txtDir.Text)) { dlg.SelectedPath = txtDir.Text; }
                    if (dlg.ShowDialog(this) == DialogResult.OK) { txtDir.Text = dlg.SelectedPath; }
                }
            };
            Controls.Add(btnBrowse);

            chkDesktop = new CheckBox();
            chkDesktop.Text = "创建桌面快捷方式";
            chkDesktop.AutoSize = true;
            chkDesktop.Checked = true;
            chkDesktop.Location = new Point(22, 142);
            Controls.Add(chkDesktop);

            chkStart = new CheckBox();
            chkStart.Text = "创建开始菜单快捷方式";
            chkStart.AutoSize = true;
            chkStart.Checked = true;
            chkStart.Location = new Point(250, 142);
            Controls.Add(chkStart);

            chkStartPin = new CheckBox();
            chkStartPin.Text = "固定到「开始」菜单（开始屏幕）";
            chkStartPin.AutoSize = true;
            chkStartPin.Checked = true;
            chkStartPin.Location = new Point(22, 170);
            Controls.Add(chkStartPin);

            chkTaskbarPin = new CheckBox();
            chkTaskbarPin.Text = "固定到任务栏";
            chkTaskbarPin.AutoSize = true;
            chkTaskbarPin.Checked = true;
            chkTaskbarPin.Location = new Point(250, 170);
            Controls.Add(chkTaskbarPin);

            chkRun = new CheckBox();
            chkRun.Text = "安装完成后立即运行程序";
            chkRun.AutoSize = true;
            chkRun.Checked = true;
            chkRun.Location = new Point(22, 198);
            Controls.Add(chkRun);

            Label info = new Label();
            info.Text = "单文件集中封装：主程序 OpenCodeGoUsage.exe + 5 个 Python 助手脚本 + README-初始状态使用说明.md + 使用文档.md + 双架构 Python 3.8.10 运行环境（amd64 / win32）。\r\n" +
                        "选择安装目录后自动释放所需文件，并按当前 Windows 架构只释放匹配的 runtime\\python38-x64 或 runtime\\python38-x86；无需另装 Python。\r\n" +
                        "运行前提：.NET Framework 4.x（Win7 需 SP1，推荐 4.8；Win10/11 自带）；安装后输入自己的 oc_sk_ API 密钥点「一键监测」即可。\r\n" +
                        "本安装包已脱敏：不含任何 API 密钥、账号档案、日志或本机数据，首次运行为初始状态。";
            info.AutoSize = false;
            info.BorderStyle = BorderStyle.FixedSingle;
            info.BackColor = Color.FromArgb(245, 249, 247);
            info.Font = new Font("Microsoft YaHei", 8.5F);
            info.Padding = new Padding(8);
            info.Location = new Point(22, 228);
            info.Size = new Size(676, 152);
            Controls.Add(info);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.FromArgb(250, 250, 250);
            txtLog.Location = new Point(22, 388);
            txtLog.Size = new Size(676, 134);
            txtLog.Text = "等待安装…";
            Controls.Add(txtLog);

            btnInstall = new Button();
            btnInstall.Text = "开始安装";
            btnInstall.Size = new Size(130, 34);
            btnInstall.BackColor = Color.FromArgb(11, 61, 46);
            btnInstall.ForeColor = Color.White;
            btnInstall.FlatStyle = FlatStyle.Flat;
            btnInstall.Location = new Point(568, 544);
            btnInstall.Click += delegate { StartInstall(); };
            Controls.Add(btnInstall);

            btnCancel = new Button();
            btnCancel.Text = "退出";
            btnCancel.Size = new Size(90, 34);
            btnCancel.Location = new Point(456, 544);
            btnCancel.Click += delegate { if (!busy) { Close(); } };
            Controls.Add(btnCancel);
        }

        private void AppendLog(string line)
        {
            if (txtLog.InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { AppendLog(line); }); } catch { }
                return;
            }
            if (txtLog.Text == "等待安装…") { txtLog.Text = ""; }
            txtLog.AppendText(line + Environment.NewLine);
        }

        private void StartInstall()
        {
            if (busy) { return; }
            string dir = txtDir.Text.Trim();
            if (dir.Length == 0)
            {
                MessageBox.Show(this, "请先选择安装路径。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string exePath = Path.Combine(dir, SetupCore.AppExe);
            if (File.Exists(exePath))
            {
                DialogResult dr = MessageBox.Show(this, "目标目录已存在 OpenCodeGoUsage.exe，是否覆盖安装？\r\n\r\n" + dir, "确认覆盖", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) { return; }
            }
            bool d = chkDesktop.Checked;
            bool s = chkStart.Checked;
            bool ps = chkStartPin.Checked;
            bool pt = chkTaskbarPin.Checked;
            bool run = chkRun.Checked;
            busy = true;
            btnInstall.Enabled = false;
            btnCancel.Enabled = false;
            btnInstall.Text = "正在安装…";
            txtLog.Text = "";

            Thread th = new Thread(delegate()
            {
                InstallResult res = SetupCore.Install(dir, d, s, ps, pt, delegate(string line) { AppendLog(line); });
                try
                {
                    BeginInvoke((MethodInvoker)delegate { FinishInstall(res, run); });
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void FinishInstall(InstallResult res, bool runNow)
        {
            busy = false;
            btnInstall.Enabled = true;
            btnCancel.Enabled = true;
            btnInstall.Text = "开始安装";
            if (!res.Ok)
            {
                AppendLog("【失败】" + res.Message);
                MessageBox.Show(this, "安装失败：\r\n" + res.Message, "安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            AppendLog("【完成】程序已安装到：" + res.DestDir);
            string extra = "";
            if (res.DesktopShortcut || res.StartMenuShortcut)
            {
                extra += "\r\n快捷方式：" + (res.DesktopShortcut ? "桌面已创建；" : "") + (res.StartMenuShortcut ? "开始菜单已创建；" : "") + "\r\n";
            }
            bool pinStartOk = !res.AskedStartPin || res.StartPin.StartsWith("已发送固定命令");
            bool pinTaskbarOk = !res.AskedTaskbarPin || res.TaskbarPin.StartsWith("已发送固定命令");
            string pinNote = "";
            if (pinStartOk && pinTaskbarOk && (res.AskedStartPin || res.AskedTaskbarPin))
            {
                pinNote = "\r\n已发送固定命令到开始菜单 / 任务栏。\r\n";
            }
            if (!pinStartOk || !pinTaskbarOk)
            {
                pinNote = "\r\n固定到开始菜单 / 任务栏：\r\n" +
                          "Windows 10/11 默认阻止安装程序静默固定，请按下面步骤手动固定：\r\n" +
                          "1）打开开始菜单，找到「" + SetupCore.AppName + "」；\r\n" +
                          "2）右键 → 固定到「开始」屏幕（或 更多 → 固定到任务栏）；\r\n" +
                          "3）也可在程序运行时右键任务栏图标 → 固定到任务栏。\r\n" +
                          "（Windows 7 可直接右键开始菜单里的程序 → 附到「开始」菜单 / 锁定到任务栏）\r\n" +
                          "具体尝试结果已写入下方日志与 %TEMP%\\OpenCodeGoUsage-Setup.log。\r\n";
            }
            string msg = "安装完成！\r\n\r\n安装目录：" + res.DestDir + "\r\n" + extra + pinNote + "\r\n是否现在启动程序？";
            DialogResult go = MessageBox.Show(this, msg, "安装完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (runNow || go == DialogResult.Yes)
            {
                try { Process.Start(new ProcessStartInfo(Path.Combine(res.DestDir, SetupCore.AppExe)) { WorkingDirectory = res.DestDir, UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, "启动程序失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
            Close();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool silent = false, uninstall = false;
            string dir = null;
            foreach (string raw in args)
            {
                string a = (raw ?? "").Trim();
                if (a.Equals("/S", StringComparison.OrdinalIgnoreCase) || a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("/silent", StringComparison.OrdinalIgnoreCase)) { silent = true; }
                else if (a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) { uninstall = true; }
                else if (a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase)) { dir = a.Substring(3).Trim('"'); }
                else if (a.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase)) { dir = a.Substring(6).Trim('"'); }
            }

            if (uninstall)
            {
                string inst = string.IsNullOrEmpty(dir) ? SetupCore.FindInstalledDir() : dir;
                if (silent)
                {
                    string log;
                    bool ok = SetupCore.Uninstall(inst, out log);
                    SetupCore.Log(log);
                    Environment.ExitCode = ok ? 0 : 1;
                    return;
                }
                if (string.IsNullOrEmpty(inst))
                {
                    MessageBox.Show("没有找到已安装的 OpenCode Go 额度查询。", "卸载", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                DialogResult dr = MessageBox.Show("确定卸载 OpenCode Go 额度查询吗？\r\n\r\n将删除：" + inst + "（含程序文件、配置与历史数据）、桌面与开始菜单快捷方式、卸载登记项。", "卸载确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) { return; }
                string ulog;
                bool uok = SetupCore.Uninstall(inst, out ulog);
                SetupCore.Log(ulog);
                MessageBox.Show(ulog, uok ? "卸载完成" : "卸载失败", MessageBoxButtons.OK, uok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                return;
            }

            if (silent)
            {
                string target = string.IsNullOrEmpty(dir) ? SetupCore.DefaultInstallDir() : dir;
                InstallResult res = SetupCore.Install(target, true, true, true, true, null);
                Environment.ExitCode = res.Ok ? 0 : 1;
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }
}
