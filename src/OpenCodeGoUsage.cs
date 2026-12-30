// OpenCode Go 额度查询 —— Windows 桌面程序（WinForms）
//
// 来源标记
//   来源文件夹   : 脱敏复刻发布版（不包含本机路径）
//   所属应用程序 : opencode-go-usage
//   开发来源标签 : Codex开发
//   二创三创记录 : 脱敏复刻版（2026.12.27 首版；2026.12.29 更新：事件警告/事件风控、新手引导补全、Image 400 引导、单文件安装包内置双架构 Python 运行环境）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using Microsoft.Win32;

[assembly: AssemblyTitle("OpenCode Go 额度查询")]
[assembly: AssemblyProduct("opencode-go-usage")]
[assembly: AssemblyCompany("Codex开发")]
[assembly: AssemblyDescription("来源文件夹：脱敏复刻发布版（不包含本机路径）；所属应用程序：opencode-go-usage；开发来源标签：Codex开发；二创三创记录：脱敏复刻版（2026.12.27 首版；2026.12.29 更新事件警告与内置运行环境）")]
[assembly: AssemblyVersion("1.0.7.0")]
[assembly: AssemblyFileVersion("1.0.7.0")]

namespace OpenCodeGoUsage
{
    internal static class NativeMethods
    {
        public const int SW_RESTORE = 9;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int max);
    }

    internal static class Program
    {
        private const string MutexName = "OpenCodeGoUsage_SingleInstance_v1";

        [STAThread]
        private static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    ActivateExisting();
                    return;
                }

                try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072; } catch { }
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(e.Exception.ToString(), "程序错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    MessageBox.Show(Convert.ToString(e.ExceptionObject), "程序错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                ClientPaths.ExportEnv();
                Application.Run(new MainForm());
            }
        }

        private static void ActivateExisting()
        {
            string self = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == Process.GetCurrentProcess().Id) { continue; }
                    if (!string.Equals(p.ProcessName, self, StringComparison.OrdinalIgnoreCase)) { continue; }
                    IntPtr handle = p.MainWindowHandle;
                    if (handle == IntPtr.Zero)
                    {
                        uint targetPid = (uint)p.Id;
                        NativeMethods.EnumWindows(delegate(IntPtr h, IntPtr l)
                        {
                            uint wp;
                            NativeMethods.GetWindowThreadProcessId(h, out wp);
                            if (wp != targetPid) { return true; }
                            StringBuilder sb = new StringBuilder(512);
                            NativeMethods.GetWindowTextW(h, sb, 512);
                            string title = sb.ToString();
                            if (title.StartsWith("OpenCode Go", StringComparison.OrdinalIgnoreCase)) { handle = h; return false; }
                            return true;
                        }, IntPtr.Zero);
                    }
                    if (handle == IntPtr.Zero) { continue; }
                    NativeMethods.ShowWindow(handle, NativeMethods.SW_RESTORE);
                    NativeMethods.SetForegroundWindow(handle);
                    return;
                }
                catch
                {
                }
                finally
                {
                    p.Dispose();
                }
            }
        }
    }
    internal sealed class QuotaPeriod
    {
        public string Label;
        public string Status;
        public double Percent;
        public string ResetText;
        public long ResetEpoch;
    }

    internal sealed class QuotaModelRow
    {
        public string Model = "";
        public long Tokens;
        public double Cost;
        public double MonthlyLimit;
    }

    internal sealed class QuotaTokenInfo
    {
        public string Label = "";
        public long Tokens;
        public long In;
        public long Out;
        public long CacheRead;
        public long CacheCreate;
        public long Requests;
        public long ExclTokens;    // 切号前（非当前账号）在窗口内的 token，不计入本账号
        public double Cost;
        public bool UnknownPrice;
        public bool FromOfficial;   // 无 CC S 记录时由官方用量导出 CSV 按日汇总生成（近似）
        public List<QuotaModelRow> Top = new List<QuotaModelRow>();
    }

    internal sealed class LimitRow
    {
        public string Model = "";
        public double BaseUsd;
        public double EffectiveUsd;
        public long Est5;
        public long EstWeek;
        public long EstMonth;
        public long Eff5;
        public long EffWeek;
        public long EffMonth;
    }

    internal sealed class OfficialModelRow
    {
        public string Model = "";
        public long Requests;
        public long In;
        public long Out;
        public long CacheRead;
        public long CacheWrite;
        public long Total;
        public double Cost;
    }

    internal sealed class OfficialDayRow
    {
        public string Day = "";
        public long Requests;
        public long Total;
        public long CacheRead;
        public double Cost;
    }

    internal sealed class ConsoleLogRow
    {
        public string Stamp = "";
        public string Endpoint = "";
        public string Agent = "";
        public string FirstToken = "";
        public string Duration = "";
        public string Model = "";
        public string Input = "";
        public string Output = "";
        public string Status = "";
        public long Epoch;
        public long CacheRead = -1;
        public long CacheWrite;
    }

    internal sealed class CodexDur
    {
        public long Ms;
        public string Effort = "";
    }

    internal sealed class ThinkSample
    {
        public long Epoch;
        public string Model = "";
        public string Effort = "";
        public long Reasoning;
        public long Input;
        public long Output;
        public long CacheRead;
    }

    internal sealed class CallRow
    {
        public string AppType;
        public string AppLabel;
        public string RequestModel;
        public string ActualModel;
        public int Count;
        public int Ok;
        public int Fail;
        public long InTokens;
        public long OutTokens;
        public long CacheRead;
        public long CacheCreate;
        public string Last;
        public string Match;
    }

    internal sealed class HourItem
    {
        public string Bucket;
        public string AppType;
        public string Model;
        public int Calls;
        public long InTokens;
        public long OutTokens;
        public long CacheRead;
        public long CacheCreate;
        public long BandRed;      // 该桶内 <90% 命中率请求的 token 合计
        public long BandWhite;    // 90%~95%
        public long BandBlue;     // 95%~99%
        public long BandOrange;   // 99%~99.9%
        public long BandPurple;   // >=99.9%
    }

    internal sealed class ConnRow
    {
        public string Stamp = "";
        public string AppType = "";
        public string AppLabel = "";
        public string RequestModel = "";
        public string ActualModel = "";
        public string Endpoint = "";
        public string Status = "";
        public long Latency;
        public long FirstToken;
        public bool Streaming;
        public string ErrorHead = "";
        public string Session = "";
        public string SessionId = "";
        public long InTokens;
        public long OutTokens;
        public long CacheRead;
        public string Think = "";
        public string LogEffort = "";
        public int ThinkTier;
        public bool LatencyApprox;
        public bool Ok
        {
            get
            {
                int code;
                return int.TryParse(Status, out code) && code >= 200 && code < 300;
            }
        }
    }

    internal sealed class Snapshot
    {
        public string Stamp = "";
        public string KeyMasked = "";
        public string SinceText = "";
        public string ExpectedModel = "";
        public string RawBody = "";
        public List<QuotaPeriod> Quota = new List<QuotaPeriod>();
        public List<QuotaTokenInfo> QuotaTokens = new List<QuotaTokenInfo>();
        public List<LimitRow> Limits = new List<LimitRow>();
        public long GoModelsAt;             // 官方 /v1/models 月额度表最近同步时间（epoch）
        public int GoModelsCount;           // 同步到的模型数（0 = 未同步，回退本地表）
        public bool PromoActive;
        public double BaseMonthlyUsd = 15.0;
        public double PromoMultiplier = 1.0;
        public string PromoEndLocal = "";
        public long ZeroMissCount;          // 今日「整段未命中」条数（cache_read=0 且请求体 ≥20K）
        public long ZeroMissTokens;         // 这些条的未命中输入合计
        public double ZeroMissWasted;       // 多花金额（按未命中价 − 缓存价 折算，含 Peak ×2）
        public int ZeroMissRecentZero;      // 最近 10 条大请求里整段未命中的条数
        public long Rate429Count;           // 最近 60 分钟 429 次数（CC S 代理 + Codex 直连会话日志）
        public long Rate429LastEpoch;       // 最近一次 429 的时间（epoch 秒）
        public long Rate429Ccs;             // 其中 CC S 代理表命中条数
        public long Rate429Log;             // 其中 Codex 会话日志命中条数
        public string Rate429Ray = "";      // 最近一次的 Cloudflare Ray ID（形如 ...-LAX）
        public int ZeroMissRecentBig;
        public string OfficialTotals = "";
        public long AllTimeTokens;          // 所有账号口径：本机全部记录（全部时间）累计 token
        public long AllTimeRequests;
        public double AllTimeCost;
        public string OfficialTotalsTip = "";
        public string PromoModels = "";
        public List<CallRow> Calls = new List<CallRow>();
        public List<HourItem> Hourly = new List<HourItem>();
        public List<HourItem> Daily = new List<HourItem>();
        public List<string> Warnings = new List<string>();
        public int TotalCalls;
        public int Days;                 // 本次取数使用的统计天数（图表标题/筛选以此为准，避免与当前下拉框不同步）
        public string CodexSummary = "";
        public int BadRows;
        public string CsvPath = "";
        public int CsvRows;
        public string CsvError = "";
        public List<WindowRow> Windows = new List<WindowRow>();
        public List<RejectRow> Rejects = new List<RejectRow>();
        public List<ConnRow> Conn = new List<ConnRow>();
        public int WindowRequests;
        public long WindowMax;
        public int WindowOver95;
        public int WindowFail32K;
        public int WindowFail64K;
        public int WindowFail128K;
    }

    internal sealed class WindowRow
    {
        public string Stamp = "";
        public string AppType = "";
        public string AppLabel = "";
        public string RequestModel = "";
        public string ActualModel = "";
        public long Occupancy;
        public long Remain;
        public long OutTokens;
        public long Input;
        public long CacheRead;
        public long CacheCreate;
        public string Status = "";
        public string Session = "";
        public long Delta = -1;
    }

    internal sealed class RejectRow
    {
        public string Stamp = "";
        public string AppType = "";
        public string AppLabel = "";
        public string Model = "";
        public long Limit;
        public long Total;
        public long Input;
        public long Completion;
        public long Over;
        public string Raw = "";
        public string Session = "";
    }

    internal static class Proc
    {
        public static int Run(string fileName, string arguments, out string stdout, out string stderr)
        {
            stdout = string.Empty;
            stderr = string.Empty;

            var psi = new ProcessStartInfo(fileName, arguments);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try { psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8"; } catch { }

            using (Process p = Process.Start(psi))
            {
                string outText = p.StandardOutput.ReadToEnd();
                string errText = p.StandardError.ReadToEnd();
                p.WaitForExit(60000);
                stdout = outText;
                stderr = errText;
                return p.HasExited ? p.ExitCode : -1;
            }
        }

        private static string _pythonResolvedPath;
        private static DateTime _pythonResolvedAt = DateTime.MinValue;
        private static readonly Dictionary<string, string> _pythonVersionCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void ResetPythonCache()
        {
            _pythonResolvedPath = null;
            _pythonResolvedAt = DateTime.MinValue;
        }

        private static string EnvValue(string name)
        {
            try { return (Environment.GetEnvironmentVariable(name) ?? "").Trim(); }
            catch { return ""; }
        }

        private static string FindOnPath(string exeName)
        {
            string path = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(path)) { return null; }
            foreach (string dir in path.Split(';'))
            {
                string d = (dir ?? "").Trim().Trim('"');
                if (d.Length == 0) { continue; }
                try
                {
                    string candidate = Path.Combine(d, exeName);
                    if (File.Exists(candidate)) { return candidate; }
                }
                catch { }
            }
            return null;
        }

        private static string RunQuick(string fileName, string arguments, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(fileName, arguments);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) { return ""; }
                    string output = p.StandardOutput.ReadToEnd();
                    string err = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return "";
                    }
                    return (output + "\n" + err).Trim();
                }
            }
            catch { return ""; }
        }

        private static string AskPyLauncher(string pyExe)
        {
            string output = RunQuick(pyExe, "-3 -c \"import sys; print(sys.executable)\"", 5000);
            foreach (string line in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = line.Trim();
                if (t.Length > 3 && File.Exists(t)) { return t; }
            }
            return "";
        }

        private static void AddRegisteredAndCommonPythons(List<string> candidates)
        {
            string[] roots = new string[]
            {
                "SOFTWARE\\Python\\PythonCore",
                "SOFTWARE\\WOW6432Node\\Python\\PythonCore"
            };
            RegistryHive[] hives = new RegistryHive[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine };
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (RegistryHive hive in hives)
            {
                foreach (RegistryView view in views)
                {
                    foreach (string root in roots)
                    {
                        try
                        {
                            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                            using (RegistryKey core = baseKey.OpenSubKey(root))
                            {
                                if (core == null) { continue; }
                                foreach (string tag in core.GetSubKeyNames())
                                {
                                    try
                                    {
                                        using (RegistryKey ip = core.OpenSubKey(tag + "\\InstallPath"))
                                        {
                                            if (ip == null) { continue; }
                                            string dir = Convert.ToString(ip.GetValue("InstallPath") ?? ip.GetValue("ExecutablePath") ?? "");
                                            if (dir.Length == 0) { continue; }
                                            if (dir.EndsWith("python.exe", StringComparison.OrdinalIgnoreCase)) { candidates.Add(dir); }
                                            else { candidates.Add(Path.Combine(dir, "python.exe")); }
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            string local = "";
            string pf = "";
            string pf86 = "";
            try { local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } catch { }
            try { pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); } catch { }
            try { pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86); } catch { }
            string[] bases = new string[]
            {
                string.IsNullOrEmpty(local) ? "" : Path.Combine(local, "Programs", "Python"),
                string.IsNullOrEmpty(pf) ? "" : Path.Combine(pf, "Python"),
                string.IsNullOrEmpty(pf86) ? "" : Path.Combine(pf86, "Python"),
                "C:\\Python38",
                "C:\\Python39",
                "C:\\Python310",
                "C:\\Python311",
                "C:\\Python312"
            };
            foreach (string b in bases)
            {
                if (string.IsNullOrEmpty(b)) { continue; }
                try
                {
                    candidates.Add(Path.Combine(b, "python.exe"));
                    if (!Directory.Exists(b)) { continue; }
                    foreach (string d in Directory.GetDirectories(b, "Python*"))
                    {
                        candidates.Add(Path.Combine(d, "python.exe"));
                    }
                }
                catch { }
            }
        }

        public static string PythonVersionOf(string exe)
        {
            if (string.IsNullOrEmpty(exe)) { return ""; }
            string cached;
            if (_pythonVersionCache.TryGetValue(exe, out cached)) { return cached; }
            string output = RunQuick(exe, "--version", 3500);
            string version = "";
            foreach (string line in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = line.Trim();
                if (t.StartsWith("Python ", StringComparison.OrdinalIgnoreCase)) { version = t; break; }
            }
            _pythonVersionCache[exe] = version;
            return version;
        }

        private static bool LooksLikePython(string exe)
        {
            string version = PythonVersionOf(exe);
            return version.StartsWith("Python 3.", StringComparison.OrdinalIgnoreCase);
        }

        public static string FindPython()
        {
            if (!string.IsNullOrEmpty(_pythonResolvedPath) && File.Exists(_pythonResolvedPath)) { return _pythonResolvedPath; }
            if (_pythonResolvedAt != DateTime.MinValue && (DateTime.Now - _pythonResolvedAt).TotalSeconds < 5) { return null; }
            _pythonResolvedAt = DateTime.Now;

            var candidates = new List<string>();
            string env = EnvValue("OCG_PYTHON");
            if (env.Length > 0) { candidates.Add(env); }

            string baseDir = "";
            try { baseDir = AppDomain.CurrentDomain.BaseDirectory; } catch { }
            if (baseDir.Length == 0) { try { baseDir = Path.GetDirectoryName(Application.ExecutablePath); } catch { } }
            if (!string.IsNullOrEmpty(baseDir))
            {
                bool os64 = Environment.Is64BitOperatingSystem;
                // 单文件安装包会按系统架构只释放匹配的一份内置 Python 3.8.10。
                candidates.Add(Path.Combine(baseDir, Path.Combine("runtime", os64 ? "python38-x64" : "python38-x86"), "python.exe"));
                candidates.Add(Path.Combine(baseDir, Path.Combine("runtime", os64 ? "python38-x86" : "python38-x64"), "python.exe"));
                candidates.Add(Path.Combine(baseDir, Path.Combine("runtime", "python"), "python.exe"));
                candidates.Add(Path.Combine(baseDir, "python.exe"));
            }

            string path = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(path))
            {
                foreach (string dir in path.Split(';'))
                {
                    if (dir.Trim().Length == 0) { continue; }
                    try
                    {
                        candidates.Add(Path.Combine(dir.Trim(), "python.exe"));
                        candidates.Add(Path.Combine(dir.Trim(), "python3.exe"));
                    }
                    catch { }
                }
            }
            string pyLauncher = FindOnPath("py.exe");
            if (pyLauncher != null)
            {
                string fromPy = AskPyLauncher(pyLauncher);
                if (fromPy.Length > 0) { candidates.Add(fromPy); }
            }
            AddRegisteredAndCommonPythons(candidates);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                string c = (candidate ?? "").Trim().Trim('"');
                if (c.Length == 0 || !File.Exists(c) || !seen.Add(c)) { continue; }
                if (LooksLikePython(c))
                {
                    _pythonResolvedPath = c;
                    _pythonResolvedAt = DateTime.Now;
                    return c;
                }
            }
            return null;
        }

        public static string Quote(string value)
        {
            return "\"" + value + "\"";
        }
    }

    // 本机运行环境 / 助手脚本自动适配：只读检查，不修改任何客户端配置。
    internal static class RuntimeProfile
    {
        public static readonly string[] ScriptFiles = new string[]
        {
            "ccswitch-claude-calls.py",
            "ccswitch-doctor.py",
            "ccswitch-find-key.py",
            "fix-opencode-session.py",
            "fix-codex-session.py"
        };

        public static string OsLabel()
        {
            string ver = "";
            try { ver = Environment.OSVersion.Version.Major + "." + Environment.OSVersion.Version.Minor; } catch { ver = "?"; }
            return "Windows " + ver + (Environment.Is64BitOperatingSystem ? " 64 位" : " 32 位");
        }

        public static string PythonState()
        {
            string py = Proc.FindPython();
            if (py == null) { return "未找到 Python（助手脚本暂不可用；额度接口仍由主程序直接调用）"; }
            string ver = Proc.PythonVersionOf(py);
            bool bundled = py.IndexOf(Path.Combine("runtime", "python38-"), StringComparison.OrdinalIgnoreCase) >= 0;
            return (ver.Length > 0 ? ver : "Python 3") + (bundled ? "（单文件安装包内置，自动匹配架构）" : "（系统已安装）") + "：" + py;
        }

        public static bool HasClaude()
        {
            try
            {
                string cli = "";
                string dir = "";
                try { cli = ClientPaths.ClaudeCli(); } catch { }
                try { dir = ClientPaths.Claude3pDir(); } catch { }
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return (!string.IsNullOrEmpty(cli) && File.Exists(cli))
                    || (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    || (!string.IsNullOrEmpty(profile) && Directory.Exists(Path.Combine(profile, ".claude")));
            }
            catch { return false; }
        }

        public static bool HasCodex()
        {
            try
            {
                string cli = "";
                string home = "";
                try { cli = ClientPaths.CodexCli(); } catch { }
                try { home = ClientPaths.CodexHome(); } catch { }
                return (!string.IsNullOrEmpty(cli) && File.Exists(cli))
                    || (!string.IsNullOrEmpty(home) && Directory.Exists(home));
            }
            catch { return false; }
        }

        public static bool HasOpenCode()
        {
            try
            {
                string cli = "";
                string db = "";
                try { cli = ClientPaths.OpenCodeCli(); } catch { }
                try { db = ClientPaths.OpenCodeDb(); } catch { }
                if (!string.IsNullOrEmpty(cli) && File.Exists(cli)) { return true; }
                if (!string.IsNullOrEmpty(db) && File.Exists(db)) { return true; }
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return !string.IsNullOrEmpty(local) && (Directory.Exists(Path.Combine(local, "Programs", "OpenCode")) || Directory.Exists(Path.Combine(local, "Programs", "opencode")));
            }
            catch { return false; }
        }

        public static bool HasCcSwitch()
        {
            try { return File.Exists(Loader.DbPath()); } catch { return false; }
        }

        public static List<string> ActiveScripts()
        {
            var list = new List<string>();
            list.Add("ccswitch-claude-calls.py");
            list.Add("ccswitch-doctor.py");
            list.Add("ccswitch-find-key.py");
            if (HasClaude() || HasOpenCode()) { list.Add("fix-opencode-session.py"); }
            if (HasCodex()) { list.Add("fix-codex-session.py"); }
            return list;
        }

        public static List<string> MissingScripts()
        {
            var list = new List<string>();
            try
            {
                string dir = Loader.ToolsDir();
                foreach (string name in ScriptFiles)
                {
                    if (!File.Exists(Path.Combine(dir, name))) { list.Add(name); }
                }
            }
            catch { }
            return list;
        }

        public static string Summary()
        {
            List<string> active = ActiveScripts();
            List<string> missing = MissingScripts();
            string state = string.Format("系统 {0}；{1}；客户端 Claude={2}，Codex={3}，OpenCode={4}，CC Switch={5}；本机启用脚本 {6}/5（{7}）；安装目录脚本完整 {8}/5",
                OsLabel(), PythonState(),
                HasClaude() ? "有" : "未检测到",
                HasCodex() ? "有" : "未检测到",
                HasOpenCode() ? "有" : "未检测到",
                HasCcSwitch() ? "有" : "未检测到",
                active.Count, string.Join("、", active.ToArray()), (5 - missing.Count));
            if (missing.Count > 0) { state += "；缺少：" + string.Join("、", missing.ToArray()); }
            return state;
        }
    }
    // 客户端路径发现（多电脑 / 多位置）
    //   顺序：程序配置 → 程序传入环境变量 OCG_* → 客户端自身环境变量 → 默认位置 → 固定盘受限扫描
    //   找到的数据路径通过 OCG_* 进程环境变量传给 Python 助手（ccswitch-claude-calls.py 等）。
    internal static class ClientPaths
    {
        private static readonly string[] SkipDirNames = new string[]
        {
            "windows", "program files", "program files (x86)", "programdata", "appdata",
            "$recycle.bin", "system volume information", ".git", "node_modules", "venv",
            "__pycache__", "temp", "tmp"
        };

        private static string _codexHome, _codexHomeSrc;
        private static string _claude3p, _claude3pSrc;
        private static string _openCodeDb, _openCodeDbSrc;
        private static string _claudeExe, _codexInstall, _openCodeExe;
        private static bool _installProbed;

        private static string HomeDir()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        private static bool IsSkippedName(string name)
        {
            if (string.IsNullOrEmpty(name)) { return false; }
            string low = name.ToLowerInvariant();
            for (int i = 0; i < SkipDirNames.Length; i++) { if (SkipDirNames[i] == low) { return true; } }
            return false;
        }

        private static string Env(string name)
        {
            try { return (Environment.GetEnvironmentVariable(name) ?? "").Trim(); }
            catch { return ""; }
        }

        private static string[] FixedDrives()
        {
            var list = new List<string>();
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try { if (d.DriveType == DriveType.Fixed && d.IsReady) { list.Add(d.RootDirectory.FullName); } }
                    catch { }
                }
            }
            catch { }
            list.Sort(delegate (string a, string b)
            {
                bool ac = a.StartsWith("C:", StringComparison.OrdinalIgnoreCase);
                bool bc = b.StartsWith("C:", StringComparison.OrdinalIgnoreCase);
                if (ac != bc) { return ac ? 1 : -1; }
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
            return list.ToArray();
        }

        // 受限深度扫描目录：match(path) 为真即返回该目录
        private static string ScanDirs(int maxDepth, Predicate<string> match)
        {
            foreach (string root in FixedDrives())
            {
                if (!Directory.Exists(root)) { continue; }
                var queue = new Queue<string[]>();
                queue.Enqueue(new string[] { root, "0" });
                int guard = 0;
                while (queue.Count > 0 && guard < 12000)
                {
                    guard++;
                    string[] item = queue.Dequeue();
                    string cur = item[0];
                    int depth = Int32.Parse(item[1], CultureInfo.InvariantCulture);
                    string[] subDirs;
                    try { subDirs = Directory.GetDirectories(cur); }
                    catch { continue; }
                    foreach (string path in subDirs)
                    {
                        string name = Path.GetFileName(path);
                        if (IsSkippedName(name)) { continue; }
                        bool hit = false;
                        try { hit = match(path); }
                        catch { }
                        if (hit) { return path; }
                        if (depth + 1 < maxDepth)
                        {
                            queue.Enqueue(new string[] { path, (depth + 1).ToString(CultureInfo.InvariantCulture) });
                        }
                    }
                }
            }
            return "";
        }

        // 受限深度扫描文件（例如 opencode.db 被挪到其它盘的自定义目录）
        private static string ScanFile(string fileName, int maxDepth)
        {
            foreach (string root in FixedDrives())
            {
                if (!Directory.Exists(root)) { continue; }
                var queue = new Queue<string[]>();
                queue.Enqueue(new string[] { root, "0" });
                int guard = 0;
                while (queue.Count > 0 && guard < 12000)
                {
                    guard++;
                    string[] item = queue.Dequeue();
                    string cur = item[0];
                    int depth = Int32.Parse(item[1], CultureInfo.InvariantCulture);
                    try
                    {
                        string direct = Path.Combine(cur, fileName);
                        if (File.Exists(direct)) { return direct; }
                    }
                    catch { }
                    string[] subDirs;
                    try { subDirs = Directory.GetDirectories(cur); }
                    catch { continue; }
                    foreach (string path in subDirs)
                    {
                        string name = Path.GetFileName(path);
                        if (IsSkippedName(name)) { continue; }
                        if (depth + 1 < maxDepth)
                        {
                            queue.Enqueue(new string[] { path, (depth + 1).ToString(CultureInfo.InvariantCulture) });
                        }
                    }
                }
            }
            return "";
        }

        public static string CodexHome()
        {
            if (_codexHome != null) { return _codexHome; }
            string found = "";
            string src = "";
            string cfg = Loader.ConfigValue("codexHome");
            if (!string.IsNullOrEmpty(cfg) && Directory.Exists(cfg)
                && (Directory.Exists(Path.Combine(cfg, "sessions")) || File.Exists(Path.Combine(cfg, "config.toml"))))
            {
                found = cfg; src = "程序配置 codexHome";
            }
            string ocg = Env("OCG_CODEX_HOME");
            if (found.Length == 0 && ocg.Length > 0 && Directory.Exists(ocg)) { found = ocg; src = "环境变量 OCG_CODEX_HOME"; }
            string envHome = Env("CODEX_HOME");
            if (found.Length == 0 && envHome.Length > 0 && Directory.Exists(envHome)) { found = envHome; src = "环境变量 CODEX_HOME"; }
            string def = Path.Combine(HomeDir(), ".codex");
            if (found.Length == 0 && Directory.Exists(def)
                && (Directory.Exists(Path.Combine(def, "sessions")) || File.Exists(Path.Combine(def, "config.toml"))))
            {
                found = def; src = "默认位置";
            }
            if (found.Length == 0)
            {
                found = ScanDirs(3, delegate (string q)
                {
                    return string.Equals(Path.GetFileName(q), ".codex", StringComparison.OrdinalIgnoreCase)
                        && Directory.Exists(Path.Combine(q, "sessions"));
                });
                if (found.Length > 0) { src = "其它盘自动发现"; }
            }
            if (found.Length == 0) { found = def; src = "未找到（使用默认路径）"; }
            _codexHome = found; _codexHomeSrc = src;
            return _codexHome;
        }

        public static string CodexHomeSource() { CodexHome(); return _codexHomeSrc; }

        public static string Claude3pDir()
        {
            if (_claude3p != null) { return _claude3p; }
            string found = "";
            string src = "";
            string cfg = Loader.ConfigValue("claude3pDir");
            if (!string.IsNullOrEmpty(cfg) && Directory.Exists(cfg)) { found = cfg; src = "程序配置 claude3pDir"; }
            string ocg = Env("OCG_CLAUDE_3P");
            if (found.Length == 0 && ocg.Length > 0 && Directory.Exists(ocg)) { found = ocg; src = "环境变量 OCG_CLAUDE_3P"; }
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string def = Path.Combine(local, "Claude-3p");
            if (found.Length == 0 && Directory.Exists(def)) { found = def; src = "默认位置"; }
            if (found.Length == 0)
            {
                found = ScanDirs(3, delegate (string q)
                {
                    return string.Equals(Path.GetFileName(q), "Claude-3p", StringComparison.OrdinalIgnoreCase);
                });
                if (found.Length > 0) { src = "其它盘自动发现"; }
            }
            if (found.Length == 0) { found = def; src = "未找到（使用默认路径）"; }
            _claude3p = found; _claude3pSrc = src;
            return _claude3p;
        }

        public static string Claude3pSource() { Claude3pDir(); return _claude3pSrc; }

        public static string ClaudeConfigDir()
        {
            string cfg = Loader.ConfigValue("claudeConfigDir");
            if (!string.IsNullOrEmpty(cfg) && Directory.Exists(cfg)) { return cfg; }
            return Path.Combine(HomeDir(), ".claude");
        }

        public static string OpenCodeDb()
        {
            if (_openCodeDb != null) { return _openCodeDb; }
            string found = "";
            string src = "";
            string cfg = Loader.ConfigValue("opencodeDbPath");
            if (!string.IsNullOrEmpty(cfg) && File.Exists(cfg)) { found = cfg; src = "程序配置 opencodeDbPath"; }
            string ocg = Env("OCG_OPENCODE_DB");
            if (found.Length == 0 && ocg.Length > 0 && File.Exists(ocg)) { found = ocg; src = "环境变量 OCG_OPENCODE_DB"; }
            string dataDir = Env("OPENCODE_DATA_DIR");
            if (found.Length == 0 && dataDir.Length > 0)
            {
                string p2 = Path.Combine(dataDir, "opencode.db");
                if (File.Exists(p2)) { found = p2; src = "环境变量 OPENCODE_DATA_DIR"; }
            }
            string xdg = Env("XDG_DATA_HOME");
            if (found.Length == 0 && xdg.Length > 0)
            {
                string p2 = Path.Combine(Path.Combine(xdg, "opencode"), "opencode.db");
                if (File.Exists(p2)) { found = p2; src = "环境变量 XDG_DATA_HOME"; }
            }
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (found.Length == 0 && localApp.Length > 0)
            {
                string p3 = Path.Combine(Path.Combine(localApp, "opencode"), "opencode.db");
                if (File.Exists(p3)) { found = p3; src = "本地应用数据目录"; }
            }
            string roamApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (found.Length == 0 && roamApp.Length > 0)
            {
                string p4 = Path.Combine(Path.Combine(roamApp, "opencode"), "opencode.db");
                if (File.Exists(p4)) { found = p4; src = "漫游应用数据目录"; }
            }
            string def = Path.Combine(Path.Combine(Path.Combine(Path.Combine(HomeDir(), ".local"), "share"), "opencode"), "opencode.db");
            if (found.Length == 0 && File.Exists(def)) { found = def; src = "默认位置"; }
            if (found.Length == 0)
            {
                found = ScanFile("opencode.db", 4);
                if (found.Length > 0) { src = "其它盘自动发现"; }
            }
            if (found.Length == 0) { found = def; src = "未找到（使用默认路径）"; }
            _openCodeDb = found; _openCodeDbSrc = src;
            return _openCodeDb;
        }

        public static string OpenCodeDbSource() { OpenCodeDb(); return _openCodeDbSrc; }

        private static string ProcPath(string processName)
        {
            return ProcPath(processName, null);
        }

        private static string ProcPath(string processName, string[] excludeParts)
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName(processName))
                {
                    try
                    {
                        string path = p.MainModule.FileName;
                        if (string.IsNullOrEmpty(path) || !File.Exists(path)) { continue; }
                        bool skip = false;
                        if (excludeParts != null)
                        {
                            foreach (string part in excludeParts)
                            {
                                if (path.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) { skip = true; break; }
                            }
                        }
                        if (!skip) { return path; }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return "";
        }

        private static string RegInstallDir(string[] displayKeywords)
        {
            string[] roots = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            foreach (RegistryKey hive in new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                foreach (string sub in roots)
                {
                    try
                    {
                        using (RegistryKey key = hive.OpenSubKey(sub))
                        {
                            if (key == null) { continue; }
                            foreach (string child in key.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey item = key.OpenSubKey(child))
                                    {
                                        if (item == null) { continue; }
                                        string name = Convert.ToString(item.GetValue("DisplayName") ?? "");
                                        if (name.Length == 0) { continue; }
                                        bool hit = false;
                                        foreach (string kw in displayKeywords)
                                        {
                                            if (name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) { hit = true; break; }
                                        }
                                        if (!hit) { continue; }
                                        string loc = Convert.ToString(item.GetValue("InstallLocation") ?? "").Trim().Trim('"');
                                        if (loc.Length > 0 && Directory.Exists(loc)) { return loc; }
                                        string icon = Convert.ToString(item.GetValue("DisplayIcon") ?? "").Trim();
                                        int comma = icon.LastIndexOf(',');
                                        if (comma > 0) { icon = icon.Substring(0, comma); }
                                        icon = icon.Trim('"');
                                        if (icon.Length > 0 && File.Exists(icon)) { return Path.GetDirectoryName(icon); }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            return "";
        }

        private static void ProbeInstalls()
        {
            if (_installProbed) { return; }
            _installProbed = true;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            // Claude 桌面版（排除 Claude Code CLI 的 claude.exe，只要桌面版 Claude.exe）
            string c = ProcPath("Claude", new string[] { "Claude-3p", "claude-code" });
            if (c.Length == 0)
            {
                string[] cands = new string[]
                {
                    Path.Combine(Path.Combine(Path.Combine(local, "Programs"), "Claude"), "Claude.exe"),
                    Path.Combine(Path.Combine(local, "AnthropicClaude"), "Claude.exe")
                };
                foreach (string item in cands) { if (File.Exists(item)) { c = item; break; } }
            }
            if (c.Length == 0)
            {
                string dir = RegInstallDir(new string[] { "Claude" });
                if (dir.Length > 0)
                {
                    string guess = Path.Combine(Path.Combine(dir, "app"), "Claude.exe");
                    if (File.Exists(guess)) { c = guess; }
                    else
                    {
                        string guess2 = Path.Combine(dir, "Claude.exe");
                        if (File.Exists(guess2)) { c = guess2; }
                    }
                }
            }
            if (c.Length == 0)
            {
                string hit = ScanFile("Claude.exe", 4);
                if (hit.Length > 0) { c = hit; }
            }
            _claudeExe = c;

            // Codex 桌面版
            string x = ProcPath("codex");
            if (x.Length == 0)
            {
                string[] cands = new string[]
                {
                    Path.Combine(Path.Combine(Path.Combine(local, "OpenAI"), "Codex"), "Codex.exe"),
                    Path.Combine(Path.Combine(Path.Combine(local, "Programs"), "Codex"), "Codex.exe")
                };
                foreach (string item in cands) { if (File.Exists(item)) { x = item; break; } }
            }
            if (x.Length == 0)
            {
                string dir = RegInstallDir(new string[] { "Codex" });
                if (dir.Length > 0)
                {
                    string guess = Path.Combine(dir, "Codex.exe");
                    if (File.Exists(guess)) { x = guess; }
                }
            }
            if (x.Length == 0)
            {
                string hit = ScanFile("Codex.exe", 4);
                if (hit.Length > 0) { x = hit; }
            }
            if (x.Length == 0) { x = ProcPath2("codex.exe"); }
            _codexInstall = x;

            // OpenCode 桌面版
            string o = ProcPath("opencode-desktop");
            if (o.Length == 0)
            {
                string[] cands = new string[]
                {
                    Path.Combine(Path.Combine(Path.Combine(local, "Programs"), "opencode-desktop"), "opencode-desktop.exe"),
                    Path.Combine(Path.Combine(Path.Combine(local, "Programs"), "OpenCode"), "opencode-desktop.exe")
                };
                foreach (string item in cands) { if (File.Exists(item)) { o = item; break; } }
            }
            if (o.Length == 0)
            {
                string dir = RegInstallDir(new string[] { "OpenCode" });
                if (dir.Length > 0)
                {
                    string guess = Path.Combine(dir, "opencode-desktop.exe");
                    if (File.Exists(guess)) { o = guess; }
                }
            }
            if (o.Length == 0)
            {
                string hit = ScanFile("opencode-desktop.exe", 4);
                if (hit.Length > 0) { o = hit; }
            }
            _openCodeExe = o;
        }

        private static string ProcPath2(string exeName)
        {
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        if (!string.Equals(Path.GetFileName(p.MainModule.FileName), exeName, StringComparison.OrdinalIgnoreCase)) { continue; }
                        string path = p.MainModule.FileName;
                        if (File.Exists(path)) { return path; }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return "";
        }

        private static string FindOnPath(string exeName)
        {
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string dir in path.Split(';'))
                {
                    string d = (dir ?? "").Trim().Trim('"');
                    if (d.Length == 0) { continue; }
                    try { string c = Path.Combine(d, exeName); if (File.Exists(c)) { return c; } }
                    catch { }
                }
            }
            catch { }
            return "";
        }

        public static string OpenCodeCli()
        {
            try
            {
                string env = Env("OCG_OPENCODE_CLI");
                if (env.Length > 0 && File.Exists(env)) { return env; }
                ProbeInstalls();
                if (!string.IsNullOrEmpty(_openCodeExe))
                {
                    string dir = Path.GetDirectoryName(_openCodeExe);
                    string c1 = Path.Combine(dir, "opencode-cli.exe");
                    if (File.Exists(c1)) { return c1; }
                }
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string stable = Path.Combine(Path.Combine(app, "rune-opencode.stable"), "cli");
                if (Directory.Exists(stable))
                {
                    string best = ""; DateTime bestT = DateTime.MinValue;
                    foreach (string d in Directory.GetDirectories(stable))
                    {
                        string cand = Path.Combine(d, "opencode-cli.exe");
                        if (File.Exists(cand))
                        {
                            DateTime t = File.GetLastWriteTimeUtc(cand);
                            if (best.Length == 0 || t > bestT) { best = cand; bestT = t; }
                        }
                    }
                    if (best.Length > 0) { return best; }
                }
                string p1 = FindOnPath("opencode-cli.exe");
                if (p1.Length > 0) { return p1; }
                if (!string.IsNullOrEmpty(_openCodeExe))
                {
                    string hit = ScanFile("opencode-cli.exe", 4);
                    if (hit.Length > 0) { return hit; }
                }
            }
            catch { }
            return "";
        }

        public static string CodexCli()
        {
            try
            {
                string env = Env("OCG_CODEX_CLI");
                if (env.Length > 0 && File.Exists(env)) { return env; }
                ProbeInstalls();
                if (!string.IsNullOrEmpty(_codexInstall) && File.Exists(_codexInstall)) { return _codexInstall; }
                string p1 = FindOnPath("codex.exe");
                if (p1.Length > 0) { return p1; }
            }
            catch { }
            return "";
        }

        public static string ClaudeCli()
        {
            try
            {
                string env = Env("OCG_CLAUDE_CLI");
                if (env.Length > 0 && File.Exists(env)) { return env; }
                string p1 = FindOnPath("claude.exe");
                if (p1.Length > 0) { return p1; }
                string p2 = FindOnPath("claude.cmd");
                if (p2.Length > 0) { return p2; }
                string home = HomeDir();
                string[] cands = new string[]
                {
                    Path.Combine(Path.Combine(Path.Combine(home, ".local"), "bin"), "claude.exe"),
                    Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"), "claude.cmd")
                };
                foreach (string c in cands) { if (File.Exists(c)) { return c; } }
            }
            catch { }
            return "";
        }

        public static void ExportEnv()
        {
            try
            {
                string h = CodexHome();
                if (Directory.Exists(h)) { Environment.SetEnvironmentVariable("OCG_CODEX_HOME", h); }
                string c = Claude3pDir();
                if (Directory.Exists(c)) { Environment.SetEnvironmentVariable("OCG_CLAUDE_3P", c); }
                string db = OpenCodeDb();
                if (File.Exists(db)) { Environment.SetEnvironmentVariable("OCG_OPENCODE_DB", db); }
            }
            catch { }
        }

        public static List<string[]> DoctorRows()
        {
            var rows = new List<string[]>();
            ProbeInstalls();

            bool claudeData = Directory.Exists(Claude3pDir());
            rows.Add(new string[]
            {
                "Claude 桌面版路径",
                (claudeData || _claudeExe.Length > 0) ? "OK" : "SKIP",
                "数据：" + Claude3pDir() + "（" + Claude3pSource() + "）；程序：" + (_claudeExe.Length > 0 ? _claudeExe : "未找到（可能未运行/未安装）"),
                "默认位置找不到时程序会自动扫描固定盘；也可在 opencode-go-usage.config.json 用 claude3pDir 指定数据目录"
            });

            bool codexData = Directory.Exists(CodexHome());
            rows.Add(new string[]
            {
                "Codex 桌面版路径",
                (codexData || _codexInstall.Length > 0) ? "OK" : "SKIP",
                "数据：" + CodexHome() + "（" + CodexHomeSource() + "）；程序：" + (_codexInstall.Length > 0 ? _codexInstall : "未找到（可能未运行/未安装）"),
                "默认位置找不到时程序会自动扫描固定盘；也可在 opencode-go-usage.config.json 用 codexHome 指定数据目录"
            });

            bool ocData = File.Exists(OpenCodeDb());
            rows.Add(new string[]
            {
                "OpenCode 桌面版路径",
                (ocData || _openCodeExe.Length > 0) ? "OK" : "SKIP",
                "数据：" + OpenCodeDb() + "（" + OpenCodeDbSource() + "）；程序：" + (_openCodeExe.Length > 0 ? _openCodeExe : "未找到（可能未运行/未安装）"),
                "默认位置找不到时程序会自动扫描固定盘；也可在 opencode-go-usage.config.json 用 opencodeDbPath 指定 opencode.db"
            });

            return rows;
        }
    }

    // Token 曲线页：多指标复合分布图（GDI+ 自绘，样式参考 2026-12-26 的 24 小时多指标复合分布图）
    internal sealed class TokenCompositeChart : Control
    {
        public sealed class Bucket
        {
            public string Label = "";
            public string XLabel = "";
            public string HoverName = "";
            public bool HasData;
            public double Tokens;
            public double InTokens;
            public double OutTokens;
            public double CacheRead;
            public double Rate;
            public double BWhite;    // 90%~95%
            public double BOrange;   // 95%~99%
            public double BPink;     // 99%~99.9%
            public double BPurple;   // >=99.9%
            public double BRed;      // <90%
        }

        public List<Bucket> Buckets = new List<Bucket>();
        public string Title = "";
        public bool TierAxis = false;    // true：按小时视图，左侧 9 档 token 刻度（1M … 100M+）
        public Action<string> HoverChanged = null;

        private static readonly Color CYellow = Color.FromArgb(244, 196, 48);
        private static readonly Color COrange = Color.FromArgb(243, 156, 18);
        private static readonly Color CPink = Color.FromArgb(255, 105, 180);
        private static readonly Color CPurple = Color.FromArgb(142, 68, 173);
        private static readonly Color CRed = Color.FromArgb(255, 26, 26);
        private static readonly Color CGreen = Color.FromArgb(0, 176, 80);
        private static readonly Color CCurve = Color.FromArgb(0, 102, 255);
        private static readonly Color CGray = Color.FromArgb(158, 158, 158);
        private static readonly Color CTextYellow = Color.FromArgb(63, 45, 0);
        private static readonly Color CTextUp = Color.FromArgb(11, 78, 162);

        private float _plotLeft;
        private float _slotW;
        private int _hoverIndex = -1;

        public TokenCompositeChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        private static string ShortTokens(double tokens)
        {
            if (tokens >= 100000000.0) { return (tokens / 100000000.0).ToString("0.##", CultureInfo.InvariantCulture) + "亿"; }
            double m = tokens / 1000000.0;
            if (m >= 10.0) { return Math.Round(m).ToString("0", CultureInfo.InvariantCulture) + "M"; }
            if (m >= 1.0) { return m.ToString("0.##", CultureInfo.InvariantCulture) + "M"; }
            double k = tokens / 1000.0;
            if (k >= 100.0) { return Math.Round(k).ToString("0", CultureInfo.InvariantCulture) + "K"; }
            if (k >= 1.0) { return k.ToString("0.#", CultureInfo.InvariantCulture) + "K"; }
            return tokens.ToString("0", CultureInfo.InvariantCulture);
        }

        private static string DescribeBucket(Bucket b)
        {
            if (b == null) { return ""; }
            if (!b.HasData) { return b.HoverName + "：暂无数据"; }
            return string.Format(CultureInfo.InvariantCulture,
                "{0}：合计 token {1}（含缓存读；柱高按左轴 token 档位，蓝点在柱顶）｜平均缓存命中率 {2:0.0}%｜输入 {3}（未命中 {4} + 缓存读 {5}）｜输出 {6}｜档位 token：<90 {7}、90~95 {8}、95~99 {9}、99~99.9 {10}、≥99.9 {11}",
                b.HoverName, ShortTokens(b.Tokens), b.Rate,
                ShortTokens(b.InTokens + b.CacheRead), ShortTokens(b.InTokens), ShortTokens(b.CacheRead), ShortTokens(b.OutTokens),
                ShortTokens(b.BRed), ShortTokens(b.BWhite), ShortTokens(b.BOrange), ShortTokens(b.BPink), ShortTokens(b.BPurple));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = -1;
            if (_slotW > 0 && Buckets.Count > 0)
            {
                idx = (int)((e.X - _plotLeft) / _slotW);
                if (idx < 0 || idx >= Buckets.Count) { idx = -1; }
            }
            if (idx == _hoverIndex) { return; }
            _hoverIndex = idx;
            Invalidate();
            if (HoverChanged != null)
            {
                if (idx < 0) { HoverChanged(""); }
                else { HoverChanged(DescribeBucket(Buckets[idx])); }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
                if (HoverChanged != null) { HoverChanged(""); }
            }
        }

        private static void FillBand(Graphics g, float x, float w, float yBottomPx, float hPx, Color color, bool outline)
        {
            if (hPx < 0.8f) { return; }
            float gap = hPx > 4f ? 1f : 0f;
            float y = yBottomPx - hPx;
            using (var br = new SolidBrush(color))
            {
                g.FillRectangle(br, x, y, w, hPx - gap);
            }
            if (outline)
            {
                using (var pen = new Pen(Color.FromArgb(158, 158, 158), 1f))
                {
                    g.DrawRectangle(pen, x, y, w - 1f, hPx - gap - 1f);
                }
            }
        }

        private static void DrawLegendMark(Graphics g, int index, float x, float cy)
        {
            if (index == 0)
            {
                // 五色堆叠柱示意
                using (var b1 = new SolidBrush(CYellow)) { g.FillRectangle(b1, x - 6f, cy + 2f, 12f, 3f); }
                using (var b2 = new SolidBrush(COrange)) { g.FillRectangle(b2, x - 6f, cy - 1f, 12f, 3f); }
                using (var b3 = new SolidBrush(CPink)) { g.FillRectangle(b3, x - 6f, cy - 4f, 12f, 3f); }
                return;
            }
            if (index == 1)
            {
                // 蓝色圆点（柱顶平均命中率点）
                using (var bW = new SolidBrush(Color.White)) { g.FillEllipse(bW, x - 6f, cy - 6f, 12f, 12f); }
                using (var pen = new Pen(CCurve, 2.4f)) { g.DrawEllipse(pen, x - 6f, cy - 6f, 12f, 12f); }
                using (var bB = new SolidBrush(CCurve)) { g.FillEllipse(bB, x - 2.2f, cy - 2.2f, 4.4f, 4.4f); }
                return;
            }
            Color col = index == 2 ? CGreen : CRed;
            using (var br = new SolidBrush(col)) { g.FillRectangle(br, x - 6f, cy - 5f, 12f, 10f); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);

            int W = Width, H = Height;
            if (W < 240 || H < 240) { return; }

            using (var fTitle = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold))
            using (var fLegend = new Font("Microsoft YaHei UI", 8.5f))
            using (var fSmall = new Font("Microsoft YaHei UI", 8f))
            using (var fBold = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
            using (var fX = new Font("Microsoft YaHei UI", 8.8f))
            using (var fNote = new Font("Microsoft YaHei UI", 8f))
            using (var fTick = new Font("Microsoft YaHei UI", 7.8f))
            using (var fLg = new Font("Microsoft YaHei UI", 7.2f))
            using (var sfCenter = new StringFormat())
            using (var sfRight = new StringFormat())
            using (var sfLeft = new StringFormat())
            {
                sfCenter.Alignment = StringAlignment.Center;
                sfCenter.LineAlignment = StringAlignment.Center;
                sfRight.Alignment = StringAlignment.Far;
                sfRight.LineAlignment = StringAlignment.Center;
                sfLeft.Alignment = StringAlignment.Near;
                sfLeft.LineAlignment = StringAlignment.Center;

                // ----- 标题 -----
                float titleY = 4f;
                if (!string.IsNullOrEmpty(Title))
                {
                    SizeF ts = g.MeasureString(Title, fTitle);
                    g.DrawString(Title, fTitle, Brushes.Black, (W - ts.Width) / 2f, titleY);
                    titleY += ts.Height + 2f;
                }

                // ----- 顶部图例（自动换行）-----
                string[] legTexts = new string[]
                {
                    "五色堆叠柱：柱高=合计 token（左轴九档 1M→100M+）；柱内颜色=该段 token 实际命中率档位（对应右侧颜色图例）",
                    "蓝色曲线+圆点：圆点在柱顶，上方标合计 token（含缓存读）、下方标该时段平均缓存命中率%",
                    "绿：输出占比（红绿柱下段）",
                    "红：输入占比（红绿柱上段，含缓存读）"
                };
                float legendY = titleY + 4f;
                float lx = 54f;
                float legendRight = W - 20f;
                for (int li = 0; li < legTexts.Length; li++)
                {
                    SizeF ls = g.MeasureString(legTexts[li], fLegend);
                    float itemW = 16f + ls.Width + 14f;
                    if (lx + itemW > legendRight && lx > 54f)
                    {
                        lx = 54f;
                        legendY += 19f;
                    }
                    float my = legendY + ls.Height / 2f;
                    DrawLegendMark(g, li, lx + 5f, my);
                    g.DrawString(legTexts[li], fLegend, Brushes.Black, lx + 16f, legendY);
                    lx += itemW;
                }
                float plotTop = legendY + 28f;

                // ----- 底部说明：按实际换行高度自适应 -----
                const string noteText = "说明：上方 1/5 红绿柱 = 输出（绿，下段）/ 输入（红，上段，含缓存读 + 未命中输入）token 占比。下方 4/5 = token 复合柱：柱高 = 该时段合计 token（左轴九档 1M、5M、10M、20M、30M、50M、80M、100M、100M+，≥100M 归 100M+ 档）；柱内五色 = 该时段 token 的实际缓存命中率档位构成（黄 <90%、灰 90%–95%、橙 95%–99%、粉 99%–99.9%、紫 ≥99.9%，各段高度 = 该档 token 占比），颜色档位见右侧图例。蓝色曲线 + 圆点在柱顶：点上方标合计 token（含缓存读），点下方标该时段平均缓存命中率%（按档位着色）；平均命中率是均值，可能高于 90% 但仍含少量黄段（该时段部分请求 <90%）。";
                float noteW = W - 60f;
                SizeF noteSz = g.MeasureString(noteText, fNote, (int)noteW);
                float noteH = Math.Max(18f, noteSz.Height + 6f);
                float noteTop = H - noteH - 4f;
                using (var noteBrush = new SolidBrush(Color.FromArgb(68, 68, 68)))
                {
                    g.DrawString(noteText, fNote, noteBrush, new RectangleF(30f, noteTop, noteW, noteH), sfCenter);
                }

                float plotLeft = 62f;
                float legendReserve = W >= 820f ? 170f : 0f;   // 右侧给「颜色=缓存命中率档位」图例留白
                float plotRight = W - 16f - legendReserve;
                float plotW = plotRight - plotLeft;
                float plotBottom = noteTop - 24f;
                if (plotBottom - plotTop < 150f) { plotBottom = plotTop + 150f; }
                float plotH = plotBottom - plotTop;

                int N = Buckets.Count;
                if (N <= 0)
                {
                    g.DrawString("暂无统计数据", fX, Brushes.Gray, new RectangleF(plotLeft, plotTop, plotW, plotH), sfCenter);
                    return;
                }

                // ----- 纵向分区：上 1/5 红绿柱区；下 4/5 token 复合柱（柱高=token，柱内颜色=命中率档位）-----
                float zoneAEnd = plotTop + plotH / 5f;
                string[] tierLabels = new string[] { "1M", "5M", "10M", "20M", "30M", "50M", "80M", "100M", "100M+" };
                double[] tierAnchor = new double[] { 1000000.0, 5000000.0, 10000000.0, 20000000.0, 30000000.0, 50000000.0, 80000000.0, 100000000.0 };

                double maxTok = 0;
                for (int i = 0; i < N; i++)
                {
                    if (Buckets[i].HasData && Buckets[i].Tokens > maxTok) { maxTok = Buckets[i].Tokens; }
                }

                // 左轴九档 token 刻度：1M 在底（留出蓝点下方平均命中率标签位置），100M+ 在顶
                float yTierTop = zoneAEnd + 22f;
                float yTierBot = plotBottom - 27f;
                if (yTierBot - yTierTop < 40f) { yTierTop = yTierBot - 40f; }
                float tierSpan = yTierBot - yTierTop;

                float slotW = plotW / N;
                _plotLeft = plotLeft;
                _slotW = slotW;
                float barW = slotW * 0.58f;
                if (barW > 74f) { barW = 74f; }
                if (barW < 2f) { barW = 2f; }
                int labelStep = 1;
                if (N > 18) { labelStep = (int)Math.Ceiling(N / 18.0); }
                bool dense = slotW < 44f;   // 点位过密时只画柱/曲线/圆点，悬停时再显示该点标签

                // 悬停列高亮
                if (_hoverIndex >= 0 && _hoverIndex < N)
                {
                    using (var hl = new SolidBrush(Color.FromArgb(16, 0, 0, 0)))
                    {
                        g.FillRectangle(hl, plotLeft + slotW * _hoverIndex, plotTop, slotW, plotBottom - plotTop);
                    }
                }

                // 分区线 + token 九档浅灰参考线
                using (var sepPen = new Pen(Color.FromArgb(225, 225, 225), 1f))
                {
                    sepPen.DashStyle = DashStyle.Dash;
                    g.DrawLine(sepPen, plotLeft, zoneAEnd, plotRight, zoneAEnd);
                }
                if (TierAxis)
                {
                    using (var gridPen = new Pen(Color.FromArgb(236, 236, 236), 1f))
                    {
                        gridPen.DashStyle = DashStyle.Dash;
                        for (int ti = 0; ti < tierLabels.Length; ti++)
                        {
                            float gy = yTierBot - (ti / 8f) * tierSpan;
                            g.DrawLine(gridPen, plotLeft, gy, plotRight, gy);
                        }
                    }
                }

                // 每个点位的柱顶位置（蓝点高度 = 该时段合计 token 所在档位）
                float[] dotYArr = new float[N];
                for (int i = 0; i < N; i++)
                {
                    Bucket b = Buckets[i];
                    dotYArr[i] = float.NaN;
                    if (!b.HasData || b.Tokens <= 0) { continue; }
                    float frac;
                    if (TierAxis)
                    {
                        double v = b.Tokens;
                        if (v <= 1000000.0) { frac = 0f; }
                        else if (v >= 100000000.0) { frac = 1f; }
                        else
                        {
                            int ti = 0;
                            while (ti < 8 && v > tierAnchor[ti]) { ti++; }
                            double lo = tierAnchor[ti - 1], hi = tierAnchor[ti];
                            frac = (float)((ti - 1 + (v - lo) / (hi - lo)) / 8.0);
                        }
                    }
                    else
                    {
                        frac = maxTok > 0 ? (float)(b.Tokens / maxTok) : 0f;
                    }
                    dotYArr[i] = yTierBot - frac * tierSpan;
                }

                // ----- 红绿柱 + token 五色堆叠柱 + 柱顶蓝点的上下标签 -----
                using (var bUp = new SolidBrush(CTextUp))
                for (int i = 0; i < N; i++)
                {
                    Bucket b = Buckets[i];
                    if (float.IsNaN(dotYArr[i])) { continue; }
                    double total = b.Tokens;
                    float cx = plotLeft + slotW * (i + 0.5f);
                    float xL = cx - barW / 2f;
                    float dotY = dotYArr[i];

                    // 顶部 1/5：红绿柱（按输入/输出占比）
                    float zTop = plotTop + 2f;
                    float zBot = zoneAEnd - 3f;
                    float zH = zBot - zTop;
                    if (zH > 4f)
                    {
                        float outShare = (float)(b.OutTokens / total);
                        if (outShare < 0f) { outShare = 0f; }
                        if (outShare > 1f) { outShare = 1f; }
                        float outH = zH * outShare;
                        if (outShare > 0f && outH < 2.5f) { outH = 2.5f; }
                        if (outH > zH - 3f) { outH = zH - 3f; }
                        float redH = zH - outH;
                        float sep = outH > 0.6f ? 1f : 0f;
                        if (outH > 0.6f)
                        {
                            using (var bG = new SolidBrush(CGreen)) { g.FillRectangle(bG, xL, zBot - outH, barW, outH); }
                        }
                        if (redH - sep > 0.6f)
                        {
                            using (var bR = new SolidBrush(CRed)) { g.FillRectangle(bR, xL, zTop, barW, redH - sep); }
                        }
                    }

                    // 柱身：自下而上 黄<90、灰90-95、橙95-99、粉99-99.9、紫≥99.9（各段高度 = 该档 token 占比）
                    float colTop = dotY;
                    float colH = yTierBot - colTop;
                    if (colH < 2.5f) { colTop = yTierBot - 2.5f; colH = 2.5f; }
                    double sumBands = b.BRed + b.BWhite + b.BOrange + b.BPink + b.BPurple;
                    if (sumBands <= 0.0)
                    {
                        using (var bGray = new SolidBrush(Color.FromArgb(226, 230, 234)))
                        {
                            g.FillRectangle(bGray, xL, colTop, barW, colH);
                        }
                    }
                    else
                    {
                        float yCur = yTierBot;
                        float h;
                        h = (float)(b.BRed / sumBands) * colH;
                        FillBand(g, xL, barW, yCur, h, CYellow, false);
                        yCur -= h;
                        h = (float)(b.BWhite / sumBands) * colH;
                        FillBand(g, xL, barW, yCur, h, CGray, false);
                        yCur -= h;
                        h = (float)(b.BOrange / sumBands) * colH;
                        FillBand(g, xL, barW, yCur, h, COrange, false);
                        yCur -= h;
                        h = (float)(b.BPink / sumBands) * colH;
                        FillBand(g, xL, barW, yCur, h, CPink, false);
                        yCur -= h;
                        h = (float)(b.BPurple / sumBands) * colH;
                        FillBand(g, xL, barW, yCur, h, CPurple, false);
                    }

                    if (!dense || i == _hoverIndex)
                    {
                        // 点上方：合计 token（含缓存读）
                        string tokText = ShortTokens(b.Tokens);
                        SizeF kSize = g.MeasureString(tokText, fBold);
                        float tokLabelY = dotY - 14f;
                        if (tokLabelY - kSize.Height / 2f < plotTop + 1f) { tokLabelY = plotTop + 1f + kSize.Height / 2f; }
                        using (var tokBg = new SolidBrush(Color.FromArgb(228, 255, 255, 255)))
                        {
                            g.FillRectangle(tokBg, cx - kSize.Width / 2f - 1f, tokLabelY - kSize.Height / 2f, kSize.Width + 2f, kSize.Height);
                        }
                        g.DrawString(tokText, fBold, bUp, cx, tokLabelY, sfCenter);

                        // 点下方：该时段平均缓存命中率%（按档位着色）
                        string tText = b.Rate.ToString("0.0", CultureInfo.InvariantCulture) + "%";
                        Color tColor;
                        if (b.Rate >= 99.9) { tColor = Color.FromArgb(106, 44, 145); }
                        else if (b.Rate >= 99.0) { tColor = Color.FromArgb(194, 24, 91); }
                        else if (b.Rate >= 95.0) { tColor = Color.FromArgb(179, 95, 0); }
                        else { tColor = Color.FromArgb(160, 40, 20); }
                        SizeF tSize = g.MeasureString(tText, fBold);
                        float chipH = tSize.Height + 2f;
                        float chipCy = dotY + 15f;
                        if (chipCy + chipH / 2f > plotBottom - 1f) { chipCy = dotY - 15f; }
                        RectangleF chip = new RectangleF(cx - tSize.Width / 2f - 2f, chipCy - chipH / 2f, tSize.Width + 4f, chipH);
                        using (var chipBrush = new SolidBrush(Color.FromArgb(242, 255, 255, 255)))
                        {
                            g.FillRectangle(chipBrush, chip);
                        }
                        using (var chipPen = new Pen(Color.FromArgb(190, 190, 190), 0.8f))
                        {
                            g.DrawRectangle(chipPen, chip.X, chip.Y, chip.Width, chip.Height);
                        }
                        using (var tb = new SolidBrush(tColor))
                        {
                            g.DrawString(tText, fBold, tb, cx, chip.Y + chip.Height / 2f, sfCenter);
                        }
                    }
                }

                // ----- 蓝色曲线（连接各柱顶圆点 = 合计 token 走势）-----
                var pts = new List<PointF>();
                for (int i = 0; i < N; i++)
                {
                    if (!float.IsNaN(dotYArr[i])) { pts.Add(new PointF(plotLeft + slotW * (i + 0.5f), dotYArr[i])); }
                }
                if (pts.Count >= 2)
                {
                    using (var penCurve = new Pen(CCurve, 2.6f))
                    {
                        penCurve.LineJoin = LineJoin.Round;
                        g.DrawLines(penCurve, pts.ToArray());
                    }
                }
                for (int i = 0; i < N; i++)
                {
                    if (float.IsNaN(dotYArr[i])) { continue; }
                    float cx = plotLeft + slotW * (i + 0.5f);
                    float cy = dotYArr[i];
                    using (var bw = new SolidBrush(Color.White)) { g.FillEllipse(bw, cx - 6.0f, cy - 6.0f, 12f, 12f); }
                    using (var penB = new Pen(CCurve, 2.1f)) { g.DrawEllipse(penB, cx - 4.8f, cy - 4.8f, 9.6f, 9.6f); }
                    using (var bb = new SolidBrush(CCurve)) { g.FillEllipse(bb, cx - 2.0f, cy - 2.0f, 4f, 4f); }
                }

                // ----- 边框 / 左侧 token 九档刻度 / X 轴刻度 -----
                using (var penFrame = new Pen(Color.Black, 1.6f))
                {
                    g.DrawLine(penFrame, plotLeft, plotTop - 4f, plotLeft, plotBottom);
                    g.DrawLine(penFrame, plotLeft, plotBottom, plotRight, plotBottom);
                }
                if (TierAxis && tierSpan > 20f)
                {
                    using (var penTick = new Pen(Color.Black, 1.4f))
                    {
                        for (int ti = 0; ti < tierLabels.Length; ti++)
                        {
                            float ty = yTierBot - (ti / 8f) * tierSpan;
                            g.DrawLine(penTick, plotLeft - 4f, ty, plotLeft, ty);
                            g.DrawString(tierLabels[ti], fTick, Brushes.Black, plotLeft - 7f, ty, sfRight);
                        }
                    }
                }
                for (int i = 0; i < N; i++)
                {
                    if (i % labelStep != 0) { continue; }
                    float cx = plotLeft + slotW * (i + 0.5f);
                    g.DrawString(Buckets[i].XLabel, fX, Buckets[i].HasData ? Brushes.Black : Brushes.Gray, cx, plotBottom + 12f, sfCenter);
                }

                // ----- 右侧：颜色 = 缓存命中率档位图例（取代原右侧百分比刻度）-----
                if (legendReserve > 0f)
                {
                    float lgX = plotRight + 10f;
                    float avail = plotBottom - zoneAEnd;
                    float itemH = avail >= 215f ? 20f : 16f;
                    float blockH = 38f + 5f * itemH + 34f;
                    float lgTop = zoneAEnd + Math.Max(2f, (avail - blockH) / 2f);
                    using (var lgBrush = new SolidBrush(Color.FromArgb(17, 17, 17)))
                    using (var lgNoteBrush = new SolidBrush(Color.FromArgb(80, 80, 80)))
                    {
                        g.DrawString("缓存命中率档位", fBold, lgBrush, lgX, lgTop);
                        g.DrawString("颜色 = 该段 token 命中率", fLg, lgNoteBrush, lgX, lgTop + 17f);
                        string[] lgNames = new string[] { "紫 ≥99.9%", "粉 99%–99.9%", "橙 95%–99%", "灰 90%–95%", "黄 <90%（掉缓存）" };
                        Color[] lgCols = new Color[] { CPurple, CPink, COrange, CGray, CYellow };
                        float ly = lgTop + 38f;
                        for (int k = 0; k < lgNames.Length; k++)
                        {
                            using (var sw = new SolidBrush(lgCols[k])) { g.FillRectangle(sw, lgX, ly, 13f, 12f); }
                            using (var penSw = new Pen(Color.FromArgb(140, 140, 140), 0.8f)) { g.DrawRectangle(penSw, lgX, ly, 13f, 12f); }
                            g.DrawString(lgNames[k], fLg, lgBrush, new RectangleF(lgX + 18f, ly - 2f, 116f, 16f), sfLeft);
                            ly += itemH;
                        }
                        g.DrawString("黄/灰分界 = 90% 标准线", fLg, lgNoteBrush, lgX, ly + 4f);
                        g.DrawString("平均命中率见蓝点下方标签", fLg, lgNoteBrush, lgX, ly + 19f);
                    }
                }
            }
        }

    }

    internal sealed class HourlyRow
    {
        public string TimeLabel = "";
        public int BarWidth;
        public string Rest = "";
    }

    // 按小时分布的次数条画布：24 格圆角小柱（青绿 = 已点亮，浅灰 = 空格），柱间留间隔
    internal sealed class HourlyBarsCanvas : Control
    {
        private string header = "";
        private List<HourlyRow> rows = new List<HourlyRow>();
        private const int PadLeft = 8;
        private const int TimeW = 52;
        private const int PillW = 7;
        private const int PillH = 14;
        private const int PillGap = 3;
        private const int SlotCount = 24;
        private const int BarBlockW = SlotCount * (PillW + PillGap);
        private const int RowH = 23;
        private const int HeaderH = 30;
        private int contentWidth = 500;
        private int contentHeight = 60;

        private static readonly Color PillGreen = Color.FromArgb(49, 183, 149);
        private static readonly Color PillEmpty = Color.FromArgb(233, 240, 238);

        public HourlyBarsCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        private static void FillPill(Graphics g, RectangleF rect, Color color)
        {
            using (var path = new GraphicsPath())
            {
                float r = 2.6f;
                if (r * 2 > rect.Width) { r = rect.Width / 2f; }
                if (r * 2 > rect.Height) { r = rect.Height / 2f; }
                path.AddArc(rect.X, rect.Y, r * 2f, r * 2f, 180f, 90f);
                path.AddArc(rect.Right - r * 2f, rect.Y, r * 2f, r * 2f, 270f, 90f);
                path.AddArc(rect.Right - r * 2f, rect.Bottom - r * 2f, r * 2f, r * 2f, 0f, 90f);
                path.AddArc(rect.X, rect.Bottom - r * 2f, r * 2f, r * 2f, 90f, 90f);
                path.CloseFigure();
                using (var br = new SolidBrush(color)) { g.FillPath(br, path); }
            }
        }

        public void SetData(string headerText, List<HourlyRow> rowsIn)
        {
            header = headerText == null ? "" : headerText;
            rows = rowsIn == null ? new List<HourlyRow>() : rowsIn;
            int restX = PadLeft + TimeW + BarBlockW + 10;
            using (var g = CreateGraphics())
            using (var f = new Font("Microsoft YaHei UI", 9f))
            using (var fh = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold))
            {
                int w = restX + 220;
                w = Math.Max(w, restX + (int)Math.Ceiling(g.MeasureString(header, fh).Width) + 20);
                foreach (HourlyRow r in rows)
                {
                    int rw = restX + (int)Math.Ceiling(g.MeasureString(r.Rest, f).Width) + 24;
                    if (rw > w) { w = rw; }
                }
                contentWidth = w;
            }
            contentHeight = HeaderH + rows.Count * RowH + 12;
        }

        public int ContentWidth { get { return contentWidth; } }
        public int ContentHeight { get { return contentHeight; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);
            using (var f = new Font("Microsoft YaHei UI", 9f))
            using (var fh = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold))
            using (var sfLeft = new StringFormat())
            using (var brHead = new SolidBrush(Color.FromArgb(70, 70, 70)))
            using (var brText = new SolidBrush(Color.FromArgb(17, 17, 17)))
            {
                sfLeft.Alignment = StringAlignment.Near;
                sfLeft.LineAlignment = StringAlignment.Center;
                g.DrawString(header, fh, brHead, new RectangleF(PadLeft, 2f, contentWidth - PadLeft - 4f, HeaderH - 4f), sfLeft);
                int barsX = PadLeft + TimeW;
                int restX = barsX + BarBlockW + 10;
                for (int i = 0; i < rows.Count; i++)
                {
                    HourlyRow r = rows[i];
                    float y = HeaderH + i * RowH;
                    g.DrawString(r.TimeLabel, f, brText, new RectangleF(PadLeft, y, TimeW, RowH), sfLeft);
                    for (int s = 0; s < SlotCount; s++)
                    {
                        float px = barsX + s * (PillW + PillGap);
                        float py = y + (RowH - PillH) / 2f;
                        FillPill(g, new RectangleF(px, py, PillW, PillH), s < r.BarWidth ? PillGreen : PillEmpty);
                    }
                    g.DrawString(r.Rest, f, brText, new RectangleF(restX, y, contentWidth - restX - 4f, RowH), sfLeft);
                }
            }
        }
    }

    // 外层容器：上下 / 左右自动滚动
    internal sealed class HourlyBarsView : Panel
    {
        private readonly HourlyBarsCanvas canvas = new HourlyBarsCanvas();

        public HourlyBarsView()
        {
            AutoScroll = true;
            BackColor = Color.White;
            BorderStyle = BorderStyle.FixedSingle;
            canvas.Location = new Point(0, 0);
            Controls.Add(canvas);
        }

        private void SyncCanvasSize()
        {
            int w = Math.Max(canvas.ContentWidth, ClientSize.Width - 2);
            int h = Math.Max(canvas.ContentHeight, ClientSize.Height - 2);
            if (canvas.Width != w || canvas.Height != h) { canvas.Size = new Size(w, h); }
        }

        public void SetData(string header, List<HourlyRow> rows)
        {
            canvas.SetData(header, rows);
            SyncCanvasSize();
            canvas.Invalidate();
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            SyncCanvasSize();
        }
    }

    // 模型能力识别：Claude（model-catalog 的 runtime.max_input_tokens）与 OpenCode Go（/v1/models 的 limit.context）
    internal static class ModelCaps
    {
        private static bool _claudeLoaded;
        private static readonly Dictionary<string, long> _claudeCtx = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _claudeAlias1M = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, long> _goCtx = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, long> _goCtxIn = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public static void SetGoContext(string model, long ctx, long ctxIn)
        {
            if (!string.IsNullOrEmpty(model) && ctx > 0) { _goCtx[model.Trim()] = ctx; }
            if (!string.IsNullOrEmpty(model) && ctxIn > 0) { _goCtxIn[model.Trim()] = ctxIn; }
        }

        public static bool HasGoContext(string model)
        {
            return !string.IsNullOrEmpty(model) && _goCtx.ContainsKey(model.Trim());
        }

        public static long GoContext(string model)
        {
            long v;
            if (!string.IsNullOrEmpty(model) && _goCtx.TryGetValue(model.Trim(), out v)) { return v; }
            return 0;
        }

        // opencode 文档：窗口 = limit.input（若有）且不超过 limit.context
        public static long GoWindow(string model)
        {
            long c = GoContext(model); long ci = 0;
            if (!string.IsNullOrEmpty(model)) { _goCtxIn.TryGetValue(model.Trim(), out ci); }
            if (ci > 0 && (c <= 0 || ci < c)) { return ci; }
            return c;
        }

        public static bool OpenCodeIs1M(string model)
        {
            return GoWindow(model) >= 1000000;
        }

        private static void LoadClaude()
        {
            if (_claudeLoaded) { return; }
            _claudeLoaded = true;
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string[] cands = new string[]
                {
                    Path.Combine(Path.Combine(Path.Combine(local, "Claude-3p"), "model-catalog"), "catalog.json"),
                    Path.Combine(Path.Combine(Path.Combine(roaming, "Claude"), "model-catalog"), "catalog.json"),
                    Path.Combine(Path.Combine(Path.Combine(home, ".claude"), "model-catalog"), "catalog.json")
                };
                foreach (string file in cands)
                {
                    if (!File.Exists(file)) { continue; }
                    string raw = File.ReadAllText(file, Encoding.UTF8);
                    // 找 "runtime" 所在的模型对象：括号栈追踪对象起点，再取该对象第一个 "id"（避免取到 thinking 里的 low/high/max）
                    var runtimeIdxs = new List<int>();
                    int rp = 0;
                    while (rp < raw.Length)
                    {
                        int f = raw.IndexOf("\"runtime\"", rp, StringComparison.Ordinal);
                        if (f < 0) { break; }
                        runtimeIdxs.Add(f);
                        rp = f + 9;
                    }
                    var enclosing = new Dictionary<int, int>();
                    var stack = new Stack<int>();
                    bool inStr = false;
                    int ri = 0;
                    for (int i = 0; i < raw.Length; i++)
                    {
                        char ch = raw[i];
                        if (inStr)
                        {
                            if (ch == '\\') { i++; continue; }
                            if (ch == '"') { inStr = false; }
                            continue;
                        }
                        if (ch == '"')
                        {
                            if (ri < runtimeIdxs.Count && i == runtimeIdxs[ri])
                            {
                                if (stack.Count > 0) { enclosing[runtimeIdxs[ri]] = stack.Peek(); }
                                ri++;
                            }
                            inStr = true;
                            continue;
                        }
                        if (ch == '{') { stack.Push(i); }
                        else if (ch == '}' && stack.Count > 0) { stack.Pop(); }
                    }
                    foreach (int ridx in runtimeIdxs)
                    {
                        int objStart;
                        if (!enclosing.TryGetValue(ridx, out objStart)) { continue; }
                        string rt = raw.Substring(ridx, Math.Min(260, raw.Length - ridx));
                        Match mv = Regex.Match(rt, "\"max_input_tokens\"\\s*:\\s*(\\d+)");
                        if (!mv.Success) { continue; }
                        long v;
                        if (!long.TryParse(mv.Groups[1].Value, out v)) { continue; }
                        string head = raw.Substring(objStart, Math.Min(400, raw.Length - objStart));
                        Match idm = Regex.Match(head, "\"[a-z_]*id\"\\s*:\\s*\"([^\"]+)\"");
                        if (!idm.Success) { continue; }
                        string id = idm.Groups[1].Value.Trim();
                        if (id.Length == 0 || id == "runtime") { continue; }
                        long cur;
                        if (!_claudeCtx.TryGetValue(id, out cur) || v > cur) { _claudeCtx[id] = v; }
                    }
                    break;
                }
            }
            catch { }
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string settings = Path.Combine(Path.Combine(home, ".claude"), "settings.json");
                if (File.Exists(settings))
                {
                    string raw = File.ReadAllText(settings, Encoding.UTF8);
                    foreach (Match m in Regex.Matches(raw, "\"([A-Za-z0-9_]+)\"\\s*:\\s*\"([^\"]*\\[1[mM]\\])\""))
                    {
                        string val = m.Groups[2].Value.Trim();
                        int idx = val.LastIndexOf('[');
                        if (idx > 0) { _claudeAlias1M.Add(val.Substring(0, idx).Trim()); }
                    }
                }
            }
            catch { }
        }

        public static long ClaudeContext(string model)
        {
            if (string.IsNullOrEmpty(model)) { return 0; }
            string m = model.Trim();
            if (m.Length == 0 || m == "--") { return 0; }
            if (m.IndexOf("[1m", StringComparison.OrdinalIgnoreCase) >= 0) { return 1000000; }
            LoadClaude();
            if (_claudeAlias1M.Contains(m)) { return 1000000; }
            long v;
            if (_claudeCtx.TryGetValue(m, out v)) { return v; }
            string low = m.ToLowerInvariant();
            string best = "";
            foreach (string id in _claudeCtx.Keys)
            {
                string lid = id.ToLowerInvariant();
                if (low == lid || low.StartsWith(lid) || lid.StartsWith(low))
                {
                    if (id.Length > best.Length) { best = id; }
                }
            }
            if (best.Length > 0 && _claudeCtx.TryGetValue(best, out v)) { return v; }
            return 0;
        }

        public static bool ClaudeIs1M(string model)
        {
            return ClaudeContext(model) >= 1000000;
        }

        // 统一解析模型上下文窗口：OpenCode 家族（Go /v1/models、opencode 桌面版内嵌目录、
        // Codex 自定义模型目录）优先，其次 Claude 模型目录。
        public static long KnownContext(string model)
        {
            if (string.IsNullOrEmpty(model)) { return 0; }
            string m = model.Trim();
            if (m.Length == 0 || m == "--") { return 0; }
            long w = GoWindow(m);
            if (w > 0) { return w; }
            return ClaudeContext(m);
        }

        public static bool HasKnownContext(string model)
        {
            return KnownContext(model) > 0;
        }

        public static bool Is1M(string model)
        {
            return KnownContext(model) >= 1000000;
        }

        public static List<string> Claude1MModels()
        {
            LoadClaude();
            var list = new List<string>();
            foreach (var kv in _claudeCtx)
            {
                if (kv.Value >= 1000000) { list.Add(kv.Key); }
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static List<string> ClaudeNon1MModels()
        {
            LoadClaude();
            var list = new List<string>();
            foreach (var kv in _claudeCtx)
            {
                if (kv.Value < 1000000) { list.Add(kv.Key); }
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
    }

    internal static class Loader
    {
        public const string ExpectedDefault = "deepseek-v4.1-flash";
        private const string DefaultEndpoint = "https://opencode.ai/zen/go/v1/usage";

        // 取数步骤回调：让界面显示“当前正在做哪一步”，避免长时间无反馈看起来像卡死
        public static Action<string> StepSink = null;

        private static void Step(string text)
        {
            Action<string> sink = StepSink;
            if (sink == null) { return; }
            try { sink(text); }
            catch { }
        }

        private static readonly string[] ModelPatterns = new string[]
        {
            "\"(?<name>rolling|weekly|monthly)\"\\s*:\\s*\\{\\s*\"status\"\\s*:\\s*\"(?<status>[^\"]*)\"\\s*,\\s*\"percent\"\\s*:\\s*(?<percent>[0-9.]+)\\s*,\\s*\"resetsAt\"\\s*:\\s*\"(?<reset>[^\"]*)\"",
            "\"(?<name>rolling|weekly|monthly)\"\\s*:\\s*\\{[^}]*?\"percent\"\\s*:\\s*(?<percent>[0-9.]+)[^}]*?\"resetsAt\"\\s*:\\s*\"(?<reset>[^\"]*)\""
        };

        public static string ExePath()
        {
            return Application.ExecutablePath;
        }

        public static string ToolsDir()
        {
            string exeDir = Path.GetDirectoryName(ExePath());
            string dir = exeDir;
            for (int i = 0; i < 4 && dir != null; i++)
            {
                try
                {
                    if (File.Exists(Path.Combine(dir, "ccswitch-claude-calls.py"))) { return dir; }
                }
                catch
                {
                }
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null) { break; }
                dir = parent.FullName;
            }
            return exeDir;
        }

        public static string ConfigPath()
        {
            return Path.Combine(ToolsDir(), "opencode-go-usage.config.json");
        }

        // 配置读写：崩溃/断电时普通 WriteAllText 会把文件截成 0 字节（2026-11-12 就出现过一次全 0），
        // 这里改成“写临时文件 → File.Replace 留 .bak”，读失败时自动从 .bak 恢复。
        private static bool LooksLikeConfig(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('\0') >= 0) { return false; }
            return text.IndexOf('{') >= 0 && text.IndexOf('}') > text.IndexOf('{');
        }

        private static string ReadConfigText()
        {
            string path = ConfigPath();
            string text = "";
            try
            {
                if (File.Exists(path)) { text = File.ReadAllText(path, Encoding.UTF8); }
            }
            catch
            {
                text = "";
            }
            if (LooksLikeConfig(text)) { return text; }
            string bak = path + ".bak";
            try
            {
                if (File.Exists(bak))
                {
                    string alt = File.ReadAllText(bak, Encoding.UTF8);
                    if (LooksLikeConfig(alt))
                    {
                        try { File.WriteAllText(path, alt, new UTF8Encoding(false)); } catch { }
                        return alt;
                    }
                }
            }
            catch
            {
            }
            return "";
        }

        private static void WriteConfigAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tmp, path, path + ".bak");
                    return;
                }
                catch
                {
                }
                try { File.Copy(path, path + ".bak", true); } catch { }
                try { File.Delete(path); } catch { }
            }
            File.Move(tmp, path);
        }

        public static string ConfigValue(string name)
        {
            try
            {
                string text = ReadConfigText();
                if (text.Length == 0) { return ""; }
                Match match = Regex.Match(text, "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"([^\"]*)\"");
                if (match.Success) { return match.Groups[1].Value.Trim(); }
            }
            catch
            {
            }
            return "";
        }

        public static void SaveConfig(string apiKey, string dbPath, string endpoint, string serviceKey,
            string promoEnd, string promoMultiplier, string baseUsd, string promoModels, string normalCacheShare, string serviceAccountId,
            bool autoRefresh, string autoRefreshSeconds)
        {
            var text = new StringBuilder();
            text.AppendLine("{");
            text.AppendLine("  \"apiKey\": " + JsonQuote(apiKey) + ",");
            text.AppendLine("  \"dbPath\": " + JsonQuote(dbPath) + ",");
            text.AppendLine("  \"serviceKey\": " + JsonQuote(serviceKey) + ",");
            text.AppendLine("  \"promoEnd\": " + JsonQuote(promoEnd) + ",");
            text.AppendLine("  \"promoMultiplier\": " + JsonQuote(promoMultiplier) + ",");
            text.AppendLine("  \"baseMonthlyUsd\": " + JsonQuote(baseUsd) + ",");
            text.AppendLine("  \"promoModels\": " + JsonQuote(promoModels) + ",");
            text.AppendLine("  \"normalCacheShare\": " + JsonQuote(normalCacheShare) + ",");
            text.AppendLine("  \"serviceAccountId\": " + JsonQuote(serviceAccountId) + ",");
            text.AppendLine("  \"accountLabel\": " + JsonQuote(ConfigValue("accountLabel")) + ",");
            text.AppendLine("  \"autoRefresh\": " + JsonQuote(autoRefresh ? "1" : "0") + ",");
            text.AppendLine("  \"autoRefreshSeconds\": " + JsonQuote(autoRefreshSeconds) + ",");
            text.AppendLine("  \"endpoint\": " + JsonQuote(endpoint));
            text.AppendLine("}");
            WriteConfigAtomic(ConfigPath(), text.ToString());
        }

        public static string Quote(string value)
        {
            return JsonQuote(value);
        }

        /// <summary>把单个键写进 opencode-go-usage.config.json（存在则替换，不存在则追加）。</summary>
        public static void SaveConfigValue(string name, string value)
        {
            try
            {
                string path = ConfigPath();
                string text = ReadConfigText();
                if (text.Length == 0) { text = "{}"; }
                string quoted = JsonQuote(value ?? "");
                string token = "\"" + name + "\"";
                if (text.IndexOf(token, StringComparison.Ordinal) >= 0)
                {
                    text = System.Text.RegularExpressions.Regex.Replace(text,
                        token + "\\s*:\\s*\"[^\"]*\"", token + ": " + quoted);
                }
                else
                {
                    int brace = text.LastIndexOf('}');
                    if (brace < 0) { return; }
                    string head = text.Substring(0, brace).TrimEnd();
                    string tail = text.Substring(brace);
                    bool needComma = head.Length > 1 && !head.EndsWith(",");
                    text = head + (needComma ? "," : "") + Environment.NewLine + "  " + token + ": " + quoted + Environment.NewLine + tail;
                }
                WriteConfigAtomic(path, text);
            }
            catch
            {
            }
        }

        private static string JsonQuote(string value)
        {
            if (value == null) { value = ""; }
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        public static string UsageEndpoint
        {
            get
            {
                string value = ConfigValue("endpoint");
                return string.IsNullOrEmpty(value) ? DefaultEndpoint : value;
            }
        }

        public static string DefaultEndpointText
        {
            get { return DefaultEndpoint; }
        }

        public static string DbPath()
        {
            string value = ConfigValue("dbPath");
            if (!string.IsNullOrEmpty(value)) { return value; }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cc-switch", "cc-switch.db");
        }

        public static string KeySource = "";

        public static string FindKey(List<string> warnings)
        {
            string fromConfig = ConfigValue("apiKey");
            if (!string.IsNullOrEmpty(fromConfig))
            {
                KeySource = "本程序设置";
                return fromConfig;
            }
            string fromEnv = Environment.GetEnvironmentVariable("OPENCODE_GO_API_KEY");
            if (!string.IsNullOrEmpty(fromEnv))
            {
                KeySource = "环境变量 OPENCODE_GO_API_KEY";
                return fromEnv.Trim();
            }
            KeySource = "CC Switch 数据库";
            return FindKeyFromDb(warnings);
        }

        private static string FindKeyFromDb(List<string> warnings)
        {
            string fromEnv = Environment.GetEnvironmentVariable("OPENCODE_GO_API_KEY");
            if (!string.IsNullOrEmpty(fromEnv)) { return fromEnv.Trim(); }

            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-find-key.py");
            string db = DbPath();

            if (python == null)
            {
                warnings.Add("没有找到 python.exe，无法从 CC Switch 数据库里取 API Key。");
                return null;
            }
            if (!File.Exists(helper))
            {
                warnings.Add("缺少 ccswitch-find-key.py：" + helper);
                return null;
            }
            if (!File.Exists(db))
            {
                warnings.Add("没有找到 CC Switch 数据库：" + db);
                return null;
            }

            string stdout, stderr;
            try
            {
                Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(db), out stdout, out stderr);
            }
            catch (Exception ex)
            {
                warnings.Add("读取 API Key 失败：" + ex.Message);
                return null;
            }

            foreach (string line in stdout.Split(new char[] { '\n', '\r' }))
            {
                string text = line.Trim();
                if (text.Length > 0) { return text; }
            }
            return null;
        }

        public static string MaskKey(string key)
        {
            if (string.IsNullOrEmpty(key)) { return "(未找到)"; }
            if (key.Length <= 12) { return key; }
            return key.Substring(0, 6) + "..." + key.Substring(key.Length - 4);
        }

        public static string FetchQuota(string key)
        {
            try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072; } catch { }

            Exception last = null;
            int lastCode = 0;
            int[] backoff = new int[] { 1000, 2500, 5000, 9000 };
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                try
                {
                    var request = (HttpWebRequest)WebRequest.Create(UsageEndpoint);
                    request.Method = "GET";
                    request.UserAgent = "opencode-go-usage/1.1";
                    request.Headers["Authorization"] = "Bearer " + key;
                    request.Timeout = 30000;
                    request.ReadWriteTimeout = 30000;

                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
                catch (WebException ex)
                {
                    last = ex;
                    var http = ex.Response as HttpWebResponse;
                    if (http != null)
                    {
                        lastCode = (int)http.StatusCode;
                        if (lastCode == 401 || lastCode == 403 || lastCode == 404)
                        {
                            throw new InvalidOperationException("额度接口返回 HTTP " + lastCode + "（" + ex.Message + "）", ex);
                        }
                    }
                    if (attempt <= backoff.Length) { Thread.Sleep(backoff[attempt - 1]); }
                }
            }
            string reason = (last == null) ? "未知错误" : last.Message;
            string hint = (lastCode >= 500 || lastCode == 0)
                ? "（OpenCode Go 上游临时故障，已自动重试 5 次仍失败；界面保留上一次数据，可稍后点“刷新查询”重试）"
                : "";
            throw new InvalidOperationException("请求额度接口失败：" + reason + hint, last);
        }

        public static void ParseQuota(string body, Snapshot snap)
        {
            var periods = new List<KeyValuePair<string, string>>();
            periods.Add(new KeyValuePair<string, string>("rolling", "5 小时"));
            periods.Add(new KeyValuePair<string, string>("weekly", "每周"));
            periods.Add(new KeyValuePair<string, string>("monthly", "每月"));

            var matches = new Dictionary<string, Match>();
            foreach (string pattern in ModelPatterns)
            {
                foreach (Match m in Regex.Matches(body, pattern))
                {
                    string name = m.Groups["name"].Value;
                    if (!matches.ContainsKey(name)) { matches[name] = m; }
                }
                if (matches.Count >= 3) { break; }
            }

            foreach (var pair in periods)
            {
                if (!matches.ContainsKey(pair.Key)) { continue; }
                Match m = matches[pair.Key];
                double percent = 0;
                double.TryParse(m.Groups["percent"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out percent);

                var item = new QuotaPeriod();
                item.Label = pair.Value;
                item.Percent = percent;
                item.Status = m.Groups["status"].Success ? m.Groups["status"].Value : "ok";
                item.ResetText = ToLocalText(m.Groups["reset"].Value);
                item.ResetEpoch = ToEpochSeconds(m.Groups["reset"].Value);
                snap.Quota.Add(item);
            }
        }

        public static long ToEpochSeconds(string iso)
        {
            if (string.IsNullOrEmpty(iso)) { return 0; }
            DateTimeOffset value;
            if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
            {
                return value.ToUnixTimeSeconds();
            }
            return 0;
        }

        public static long QuotaWindowSeconds(int index)
        {
            if (index == 0) { return 5L * 3600L; }
            if (index == 1) { return 7L * 24L * 3600L; }
            return 30L * 24L * 3600L;
        }

        public static double QuotaWindowElapsedDays(QuotaPeriod period, int index)
        {
            if (period == null || period.ResetEpoch <= 0) { return -1.0; }
            long start = index == 2
                ? DateTimeOffset.FromUnixTimeSeconds(period.ResetEpoch).ToLocalTime().AddMonths(-1).ToUnixTimeSeconds()
                : period.ResetEpoch - QuotaWindowSeconds(index);
            double days = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - start) / 86400.0;
            if (days < 0) { days = 0; }
            return days;
        }

        public static string ToLocalText(string iso)
        {
            if (string.IsNullOrEmpty(iso)) { return ""; }
            DateTimeOffset value;
            if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
            {
                return value.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss");
            }
            return iso;
        }
        public static void LoadQuotaTokens(Snapshot snap, List<string> warnings)
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            string db = DbPath();
            if (python == null || !File.Exists(helper) || !File.Exists(db)) { return; }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long rolling = now - 5 * 3600L;
            long weekly = now - 7 * 86400L;
            long monthly = now - 30 * 86400L;
            foreach (QuotaPeriod q in snap.Quota)
            {
                if (q.ResetEpoch <= 0) { continue; }
                if (q.Label == "5 小时") { rolling = q.ResetEpoch - 5 * 3600L; }
                else if (q.Label == "每周") { weekly = q.ResetEpoch - 7 * 86400L; }
                else if (q.Label == "每月")
                {
                    // 月窗口按“日历月”回推（原来按 30 天算，遇到 31 天的月份会落到未来 → 显示 --）
                    monthly = DateTimeOffset.FromUnixTimeSeconds(q.ResetEpoch).ToLocalTime().AddMonths(-1).ToUnixTimeSeconds();
                }
            }

            string args = Proc.Quote(helper) + " " + Proc.Quote(db) + " "
                + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " quota "
                + rolling.ToString(CultureInfo.InvariantCulture) + " "
                + weekly.ToString(CultureInfo.InvariantCulture) + " "
                + monthly.ToString(CultureInfo.InvariantCulture) + " "
                + "0";   // 不再按“切号前历史”拆分：同一个账号的用量统一归本账号（与网页一致）

            string stdout, stderr;
            try
            {
                Proc.Run(python, args, out stdout, out stderr);
            }
            catch (Exception ex)
            {
                warnings.Add("读取套餐 token 用量失败：" + ex.Message);
                return;
            }

            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string text = line.TrimEnd('\r');
                if (!text.StartsWith("QUOTA\t")) { continue; }
                string[] f = text.Split('\t');
                if (f.Length < 10) { continue; }

                var info = new QuotaTokenInfo();
                info.Label = QuotaLabelOf(f[1]);
                long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.Tokens);
                long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.In);
                long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.Out);
                long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.CacheRead);
                long.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.CacheCreate);
                double.TryParse(f[7], NumberStyles.Float, CultureInfo.InvariantCulture, out info.Cost);
                info.UnknownPrice = f[8] == "1";
                if (f.Length > 10)
                {
                    long.TryParse(f[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.Requests);
                }
                if (f.Length > 11)
                {
                    long.TryParse(f[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out info.ExclTokens);
                }

                if (f[9].Length > 0)
                {
                    foreach (string part in f[9].Split(';'))
                    {
                        string[] g = part.Split('~');
                        if (g.Length < 3) { continue; }
                        var row = new QuotaModelRow();
                        row.Model = g[0];
                        long.TryParse(g[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.Tokens);
                        double.TryParse(g[2], NumberStyles.Float, CultureInfo.InvariantCulture, out row.Cost);
                        if (g.Length > 3)
                        {
                            double.TryParse(g[3], NumberStyles.Float, CultureInfo.InvariantCulture, out row.MonthlyLimit);
                        }
                        info.Top.Add(row);
                    }
                }
                info.Top.Sort(delegate(QuotaModelRow a, QuotaModelRow b) { return b.Tokens.CompareTo(a.Tokens); });
                snap.QuotaTokens.Add(info);
            }

            // 所有账号口径：本机全部记录（全部时间）累计 —— 额度页「所有账号用量」切换用
            try
            {
                string allOut, allErr;
                Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(db) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " quota 0 0 0 0 0", out allOut, out allErr);
                foreach (string line in allOut.Split(new char[] { '\n' }))
                {
                    string text = line.TrimEnd('\r');
                    if (!text.StartsWith("QUOTA\trolling\t")) { continue; }
                    string[] f = text.Split('\t');
                    if (f.Length < 8) { continue; }
                    long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.AllTimeTokens);
                    double.TryParse(f[7], NumberStyles.Float, CultureInfo.InvariantCulture, out snap.AllTimeCost);
                    if (f.Length > 10) { long.TryParse(f[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.AllTimeRequests); }
                    break;
                }
            }
            catch
            {
            }
        }

        // 当前账号的“开卡时间”（accounts.txt 第 6 列 = epoch 秒）
        public static long CurrentAccountSince()
        {
            try
            {
                string path = Path.Combine(ToolsDir(), "accounts.txt");
                if (!File.Exists(path)) { return 0; }
                string cur = "";
                var lines = new List<string>();
                foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) { continue; }
                    if (line.StartsWith("current=")) { cur = line.Substring(8).Trim(); continue; }
                    lines.Add(line);
                }
                foreach (string line in lines)
                {
                    string[] f = line.Split('|');
                    if (f.Length >= 2 && f[0] == cur)
                    {
                        if (f.Length >= 6)
                        {
                            long v;
                            if (long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) { return v; }
                        }
                        return 0;
                    }
                }
            }
            catch { }
            return 0;
        }

        // Claude 是否在指定时间之后启动过（用于“修完等重启再自动复查”）
        // Claude 桌面版主进程的启动时间（= 最近一次重启时间）；只看带主窗口的进程，避免辅助进程重启造成误判
        public static DateTime ClaudeNewestStart()
        {
            DateTime newest = DateTime.MinValue;
            try
            {
                foreach (Process p in Process.GetProcessesByName("claude"))
                {
                    try
                    {
                        if (p.MainWindowHandle == IntPtr.Zero) { continue; }
                        DateTime t = p.StartTime;
                        if (t > newest) { newest = t; }
                    }
                    catch { }
                }
            }
            catch { }
            return newest;
        }

        public static bool ClaudeRestartedAfter(DateTime when)
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName("claude"))
                {
                    try { if (p.StartTime > when) { return true; } } catch { }
                }
            }
            catch { }
            return false;
        }

        // 今日「整段未命中」：cache_read=0 且请求体 ≥20K 的请求（上游偶发抖动 / 被路由到无缓存后端）
        public static void LoadZeroMiss(Snapshot snap, List<string> warnings)
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            string db = DbPath();
            if (python == null || !File.Exists(helper) || !File.Exists(db)) { return; }
            long since = new DateTimeOffset(DateTime.Today).ToUnixTimeSeconds();
            string args = Proc.Quote(helper) + " " + Proc.Quote(db) + " "
                + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + " zeromiss " + since.ToString(CultureInfo.InvariantCulture);
            string stdout, stderr;
            try { Proc.Run(python, args, out stdout, out stderr); }
            catch (Exception ex) { warnings.Add("读取整段未命中统计失败：" + ex.Message); return; }
            foreach (string line in stdout.Split(new char[] { (char)10 }))
            {
                string text = line.TrimEnd((char)13);
                if (!text.StartsWith("ZEROMISS" + (char)9)) { continue; }
                string[] f = text.Split((char)9);
                if (f.Length < 6) { continue; }
                long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.ZeroMissCount);
                long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.ZeroMissTokens);
                double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out snap.ZeroMissWasted);
                int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.ZeroMissRecentZero);
                int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.ZeroMissRecentBig);
            }
        }

        // 429 限流提示：Codex 直连 opencode 时不会进 CC S 代理表，所以代理表 + 会话日志两边一起看。
        public static void LoadRate429(Snapshot snap, List<string> warnings)
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            string db = DbPath();
            if (python == null || !File.Exists(helper)) { return; }
            string args = Proc.Quote(helper) + " " + Proc.Quote(db) + " "
                + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + " rate429 60";
            string stdout, stderr;
            try { Proc.Run(python, args, out stdout, out stderr); }
            catch (Exception ex) { warnings.Add("读取 429 限流统计失败：" + ex.Message); return; }
            foreach (string line in stdout.Split(new char[] { (char)10 }))
            {
                string text = line.TrimEnd((char)13);
                if (!text.StartsWith("RATE429" + (char)9)) { continue; }
                string[] f = text.Split((char)9);
                if (f.Length < 5) { continue; }
                long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.Rate429Count);
                long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.Rate429LastEpoch);
                long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.Rate429Ccs);
                long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.Rate429Log);
                if (f.Length >= 6) { snap.Rate429Ray = f[5]; }
            }
        }

        public static string OfficialTotalsLine(out string tip)
        {
            tip = "";
            try
            {
                string dir = Path.Combine(ToolsDir(), "history");
                if (!Directory.Exists(dir)) { tip = "还没有官方用量 CSV：先在「官方用量」页点一次「拉取官方用量」。"; return ""; }
                List<string> archives = ListArchivesNewestFirst(dir);
                string newest = archives.Count > 0 ? archives[0] : "";
                if (newest.Length == 0) { tip = "还没有官方用量 CSV：先在「官方用量」页点一次「拉取官方用量」。"; return ""; }

                string python = Proc.FindPython();
                string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
                if (python == null || !File.Exists(helper)) { tip = "缺少 python.exe 或助手脚本，无法汇总官方 CSV。"; return ""; }
                string stdout, stderr;
                Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(DbPath()) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " official " + Proc.Quote(newest), out stdout, out stderr);
                foreach (string line in stdout.Split(new char[] { '\n' }))
                {
                    string body = line.TrimEnd('\r');
                    if (!body.StartsWith("OFFTOT\t")) { continue; }
                    string[] f = body.Split('\t');
                    if (f.Length < 12) { continue; }
                    long rows = 0, inTok = 0, outTok = 0, reason = 0, cr = 0, cw = 0, total = 0, unknown = 0, first = 0, last = 0;
                    double price = 0;
                    long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out rows);
                    long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out inTok);
                    long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out outTok);
                    long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out reason);
                    long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out cr);
                    long.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out cw);
                    long.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out total);
                    double.TryParse(f[8], NumberStyles.Float, CultureInfo.InvariantCulture, out price);
                    long.TryParse(f[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out unknown);
                    long.TryParse(f[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out first);
                    long.TryParse(f[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out last);

                    string span = "";
                    if (first > 0 && last > 0)
                    {
                        DateTime startLocal = DateTimeOffset.FromUnixTimeSeconds(first).ToLocalTime().DateTime;
                        DateTime endLocal = DateTimeOffset.FromUnixTimeSeconds(last).ToLocalTime().DateTime;
                        span = string.Format("｜数据覆盖 {0:MM.dd HH:mm} ~ {1:MM.dd HH:mm}（本机时间）", startLocal, endLocal);
                    }
                    tip = "来源：" + Path.GetFileName(newest) + "（OC 服务密钥导出的官方用量，v2 接口上限 90 天，覆盖本套餐开订至今）";
                    return string.Format("OC 服务密钥查询 · OpenCode 套餐全部时间 token 使用量：{0} token（输入 {1} · 输出 {2} · 缓存读取 {3} · 缓存写入 {4}）｜请求 {5} 次｜按官方价目折算 ${6:N2}{7}",
                        TokenUnit(total), TokenUnit(inTok), TokenUnit(outTok), TokenUnit(cr), TokenUnit(cw), rows, price, span);
                }
                string errHead = (stderr ?? "").Trim();
                int errNl = errHead.IndexOf('\n');
                if (errNl > 0) { errHead = errHead.Substring(0, errNl).Trim(); }
                if (errHead.Length > 0) { tip = "助手脚本没有返回 OFFTOT 行（" + errHead + "）。"; }
                else { tip = "助手脚本没有返回 OFFTOT 行（请确认「官方用量」页已成功拉取 CSV 且格式正常）。"; }
            }
            catch (Exception ex)
            {
                tip = ex.Message;
            }
            return "";
        }

        public static void LoadLimits(Snapshot snap, List<string> warnings)
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            if (python == null || !File.Exists(helper)) { return; }
            string stdout, stderr;
            try
            {
                Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(DbPath()) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " limits", out stdout, out stderr);
            }
            catch (Exception ex)
            {
                warnings.Add("读取官方额度表失败：" + ex.Message);
                return;
            }
            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string text = line.TrimEnd('\r');
                string[] f = text.Split('\t');
                if (f.Length < 2) { continue; }

                if (f[0] == "CFG" && f.Length >= 11)
                {
                    double value;
                    if (double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out value)) { snap.BaseMonthlyUsd = value; }
                    if (double.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out value)) { snap.PromoMultiplier = value; }
                    snap.PromoActive = f[6] == "1";
                    snap.PromoEndLocal = f[8];
                    snap.PromoModels = f[10];
                    continue;
                }
                if (f[0] == "GOMODELS" && f.Length >= 3)
                {
                    long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.GoModelsAt);
                    int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out snap.GoModelsCount);
                    continue;
                }
                if (f[0] == "CTX" && f.Length >= 3)
                {
                    long ctx, ctxIn = 0;
                    if (long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ctx))
                    {
                        if (f.Length >= 4) { long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ctxIn); }
                        ModelCaps.SetGoContext(f[1], ctx, ctxIn);
                    }
                    continue;
                }
                if (f[0] == "LIMIT" && f.Length >= 10)
                {
                    var row = new LimitRow();
                    row.Model = f[1];
                    double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out row.BaseUsd);
                    double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out row.EffectiveUsd);
                    long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.Est5);
                    long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.EstWeek);
                    long.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.EstMonth);
                    long.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.Eff5);
                    long.TryParse(f[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.EffWeek);
                    long.TryParse(f[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out row.EffMonth);
                    snap.Limits.Add(row);
                    continue;
                }
            }
        }

        private static string QuotaLabelOf(string key)
        {
            if (key == "rolling") { return "5 小时"; }
            if (key == "weekly") { return "每周"; }
            if (key == "monthly") { return "每月"; }
            return key;
        }

        private sealed class HelperResult
        {
            public string Out = "";
            public string Err = "";
        }

        private static HelperResult RunHelper(string python, string args)
        {
            var r = new HelperResult();
            try
            {
                string so, se;
                Proc.Run(python, args, out so, out se);
                r.Out = so ?? "";
                r.Err = se ?? "";
            }
            catch (Exception ex)
            {
                r.Err = ex.Message;
            }
            return r;
        }

        public static void LoadCalls(Snapshot snap, int days, List<string> warnings)
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            string db = DbPath();

            DateTime since = DateTime.Today.AddDays(-1 * (Math.Max(days, 1) - 1));
            snap.SinceText = since.ToString("yyyy.MM.dd");

            if (python == null)
            {
                warnings.Add("没有找到 python.exe，无法读取 CC Switch 调用记录。");
                return;
            }
            if (!File.Exists(helper)) { warnings.Add("缺少 ccswitch-claude-calls.py：" + helper); return; }
            // CC Switch 数据库不是必需的：没有它时助手脚本仍会合并 Codex 本机会话日志与 OpenCode 桌面版本机库。
            string sinceArg = since.ToString("yyyy-MM-dd");
            string baseArgs = Proc.Quote(helper) + " " + Proc.Quote(db) + " " + sinceArg + " ";

            // 性能：calls / hourly / daily / window 四路互相独立，并行读取（原来串行要等 4 次 Python 扫描本机日志）
            string[] modes = new string[] { "calls", "hourly", "daily", "window" };
            HelperResult[] results = new HelperResult[modes.Length];
            Thread[] workers = new Thread[modes.Length];
            for (int k = 0; k < modes.Length; k++)
            {
                int kk = k;
                workers[k] = new Thread(delegate() { results[kk] = RunHelper(python, baseArgs + modes[kk]); });
                workers[k].IsBackground = true;
                workers[k].Start();
            }
            for (int k = 0; k < workers.Length; k++) { workers[k].Join(); }

            string stdout = results[0].Out;
            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string text = line.TrimEnd('\r');
                if (text.Trim().Length == 0) { continue; }
                string[] f = text.Split('\t');
                if (f.Length < 10) { continue; }

                var row = new CallRow();
                row.AppType = f[0];
                row.AppLabel = AppLabel(f[0]);
                row.RequestModel = f[1];
                row.ActualModel = f[2];
                int count, ok, fail;
                int.TryParse(f[3], out count);
                int.TryParse(f[4], out ok);
                int.TryParse(f[5], out fail);
                row.Count = count;
                row.Ok = ok;
                row.Fail = fail;
                row.Last = f[7];
                long inTokens, outTokens;
                long.TryParse(f[8], out inTokens);
                long.TryParse(f[9], out outTokens);
                row.InTokens = inTokens;
                row.OutTokens = outTokens;
                if (f.Length >= 12)
                {
                    long cacheRead, cacheCreate;
                    long.TryParse(f[10], out cacheRead);
                    long.TryParse(f[11], out cacheCreate);
                    row.CacheRead = cacheRead;
                    row.CacheCreate = cacheCreate;
                }
                row.Match = MatchText(row.AppType, row.RequestModel, row.ActualModel, snap.ExpectedModel);
                snap.Calls.Add(row);
            }

            ParseBucketText(results[1].Out, snap.Hourly);
            ParseBucketText(results[2].Out, snap.Daily);
            ParseWindowText(results[3].Out, snap);

            foreach (CallRow row in snap.Calls)
            {
                snap.TotalCalls += row.Count;
                if (row.Match == "否") { snap.BadRows++; }
            }

            var codexParts = new List<string>();
            foreach (CallRow row in snap.Calls)
            {
                if (row.AppType == "codex")
                {
                    codexParts.Add(row.ActualModel + " x" + row.Count.ToString(CultureInfo.InvariantCulture));
                }
            }
            snap.CodexSummary = string.Join("，", codexParts.ToArray());
        }

        private static void ParseBucketText(string stdout, List<HourItem> target)
        {
            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string text = line.TrimEnd('\r');
                if (text.Trim().Length == 0) { continue; }
                string[] g = text.Split('\t');
                if (g.Length < 4) { continue; }

                var item = new HourItem();
                item.Bucket = g[0];
                item.AppType = g[1];
                item.Model = g[2];
                int calls;
                int.TryParse(g[3], out calls);
                item.Calls = calls;
                if (g.Length >= 6)
                {
                    long inTokens, outTokens;
                    long.TryParse(g[4], out inTokens);
                    long.TryParse(g[5], out outTokens);
                    item.InTokens = inTokens;
                    item.OutTokens = outTokens;
                }
                if (g.Length >= 8)
                {
                    long cacheRead, cacheCreate;
                    long.TryParse(g[6], out cacheRead);
                    long.TryParse(g[7], out cacheCreate);
                    item.CacheRead = cacheRead;
                    item.CacheCreate = cacheCreate;
                }
                if (g.Length >= 13)
                {
                    long band;
                    if (long.TryParse(g[8], out band)) { item.BandRed = band; }
                    if (long.TryParse(g[9], out band)) { item.BandWhite = band; }
                    if (long.TryParse(g[10], out band)) { item.BandBlue = band; }
                    if (long.TryParse(g[11], out band)) { item.BandOrange = band; }
                    if (long.TryParse(g[12], out band)) { item.BandPurple = band; }
                }
                target.Add(item);
            }
        }

        private static void ParseWindowText(string stdout, Snapshot snap)
        {
            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string text = line.TrimEnd('\r');
                if (text.Trim().Length == 0) { continue; }
                string[] f = text.Split('\t');
                if (f.Length < 2) { continue; }

                if (f[0] == "SUM" && f.Length >= 6)
                {
                    int requests, over95;
                    long max;
                    int.TryParse(f[1], out requests);
                    long.TryParse(f[2], out max);
                    int.TryParse(f[3], out over95);
                    snap.WindowRequests = requests;
                    snap.WindowMax = max;
                    snap.WindowOver95 = over95;
                    if (f.Length >= 9)
                    {
                        int fail32, fail64, fail128;
                        int.TryParse(f[6], out fail32);
                        int.TryParse(f[7], out fail64);
                        int.TryParse(f[8], out fail128);
                        snap.WindowFail32K = fail32;
                        snap.WindowFail64K = fail64;
                        snap.WindowFail128K = fail128;
                    }
                    continue;
                }

                if (f[0] == "REQ" && f.Length >= 12)
                {
                    var row = new WindowRow();
                    row.Stamp = f[1];
                    row.AppType = f[2];
                    row.AppLabel = AppLabel(f[2]);
                    row.RequestModel = f[3];
                    row.ActualModel = f[4];
                    long occupancy, remain, outTokens, inTokens, cacheRead, cacheCreate;
                    long.TryParse(f[5], out occupancy);
                    long.TryParse(f[6], out remain);
                    long.TryParse(f[7], out outTokens);
                    long.TryParse(f[8], out inTokens);
                    long.TryParse(f[9], out cacheRead);
                    long.TryParse(f[10], out cacheCreate);
                    row.Occupancy = occupancy;
                    row.Remain = remain;
                    row.OutTokens = outTokens;
                    row.Input = inTokens;
                    row.CacheRead = cacheRead;
                    row.CacheCreate = cacheCreate;
                    row.Status = f[11];
                    row.Session = f.Length >= 13 ? f[12] : "";
                    snap.Windows.Add(row);
                    continue;
                }

                if (f[0] == "REJ" && f.Length >= 9)
                {
                    var row = new RejectRow();
                    row.Stamp = f[1];
                    row.AppType = f[2];
                    row.AppLabel = AppLabel(f[2]);
                    row.Model = f[3];
                    long limit, total, inMessages, completion, over;
                    long.TryParse(f[4], out limit);
                    long.TryParse(f[5], out total);
                    long.TryParse(f[6], out inMessages);
                    long.TryParse(f[7], out completion);
                    long.TryParse(f[8], out over);
                    row.Limit = limit;
                    row.Total = total;
                    row.Input = inMessages;
                    row.Completion = completion;
                    row.Over = over;
                    row.Raw = f.Length >= 10 ? f[9] : "";
                    row.Session = f.Length >= 11 ? f[10] : "";
                    snap.Rejects.Add(row);
                }
            }
        }

        private static string MatchText(string appType, string requestModel, string actualModel, string expected)
        {
            if (appType == "codex")
            {
                return string.Equals(actualModel, requestModel, StringComparison.Ordinal) ? "是" : "否";
            }
            return string.Equals(actualModel, expected, StringComparison.Ordinal) ? "是" : "否";
        }

        public static string SessionText(string session)
        {
            return string.IsNullOrEmpty(session) ? "（未识别）" : session;
        }

        public static string AppLabel(string appType)
        {
            if (appType == "claude") { return "Claude Code"; }
            if (appType == "claude-desktop") { return "Claude 桌面版"; }
            if (appType == "codex") { return "Codex"; }
            if (appType == "opencode-desktop") { return "OpenCode 桌面版"; }
            if (appType == "opencode-console") { return "OpenCode 控制台（上游日志）"; }
            return appType;
        }

        public static string TokenText(long value)
        {
            if (value >= 100000000L) { return TokenUnit(value); }   // 全程序统一口径：≥1亿 用「亿」
            if (value >= 1000000) { return (value / 1000000.0).ToString("N1", CultureInfo.InvariantCulture) + "M"; }
            if (value >= 1000) { return (value / 1000.0).ToString("N1", CultureInfo.InvariantCulture) + "K"; }
            return value.ToString(CultureInfo.InvariantCulture);
        }
        // 全程序统一 token 单位口径：<1亿 用「M」（<1M 保留原值/K），≥1亿 用「亿」（100M = 1亿）
        public static List<string> OfficialAbnormalDays = new List<string>();      // 异常日（显示用，如 "10-04 缓存读49%"）
        public static List<string> OfficialAbnormalDayKeys = new List<string>();   // 异常日（ISO 键，如 "2026-10-04"）
        public static double OfficialNormalShare = -1;   // 自动测量：剔除异常日后的加权缓存读占比（-1 = 数据不足）
        public static int OfficialNormalDays = 0;

        public static string TokenUnit(long tokens)
        {
            if (tokens >= 100000000L)
            {
                return (tokens / 100000000.0).ToString("N1", CultureInfo.InvariantCulture) + "亿";
            }
            return TokenM(tokens);
        }

        public static string TokenM(long value)
        {
            if (value >= 1000000) { return (value / 1000000.0).ToString("N1", CultureInfo.InvariantCulture) + "M"; }
            return (value / 1000000.0).ToString("N2", CultureInfo.InvariantCulture) + "M";
        }
        public static void WriteCsv(Snapshot snap)
        {
            string dir = Path.Combine(ToolsDir(), "history");
            string path = Path.Combine(dir, "usage-log.csv");
            snap.CsvPath = path;

            if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }

            var sb = new StringBuilder();
            if (!File.Exists(path))
            {
                sb.AppendLine("采集时间(本机),类型,应用,请求模型,实际模型,次数,成功,失败,输入token,输出token,周期,已用,剩余,重置时间(本机),符合预期");
            }

            int rows = 0;
            foreach (QuotaPeriod item in snap.Quota)
            {
                sb.AppendLine(string.Join(",", new string[]
                {
                    Csv(snap.Stamp), Csv("额度"), Csv("opencode-go"), Csv(""), Csv(""), Csv(""), Csv(""), Csv(""), Csv(""), Csv(""),
                    Csv(item.Label), Csv(item.Percent.ToString("N1", CultureInfo.InvariantCulture) + "%"),
                    Csv((100 - item.Percent).ToString("N1", CultureInfo.InvariantCulture) + "%"), Csv(item.ResetText), Csv("")
                }));
                rows++;
            }

            foreach (CallRow row in snap.Calls)
            {
                sb.AppendLine(string.Join(",", new string[]
                {
                    Csv(snap.Stamp), Csv("调用"), Csv(row.AppType), Csv(row.RequestModel), Csv(row.ActualModel),
                    Csv(row.Count.ToString(CultureInfo.InvariantCulture)), Csv(row.Ok.ToString(CultureInfo.InvariantCulture)),
                    Csv(row.Fail.ToString(CultureInfo.InvariantCulture)), Csv(row.InTokens.ToString(CultureInfo.InvariantCulture)),
                    Csv(row.OutTokens.ToString(CultureInfo.InvariantCulture)), Csv(""), Csv(""), Csv(""), Csv(row.Last), Csv(row.Match)
                }));
                rows++;
            }

            File.AppendAllText(path, sb.ToString(), new UTF8Encoding(true));
            snap.CsvRows = rows;
        }

        public static void AppendAutoRefreshLog(string result, string detail)
        {
            try
            {
                string dir = Path.Combine(ToolsDir(), "history");
                string path = Path.Combine(dir, "usage-log.csv");
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                var sb = new StringBuilder();
                if (!File.Exists(path))
                {
                    sb.AppendLine("采集时间(本机),类型,应用,请求模型,实际模型,次数,成功,失败,输入token,输出token,周期,已用,剩余,重置时间(本机),符合预期");
                }
                string now = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss");
                sb.AppendLine(string.Join(",", new string[]
                {
                    Csv(now), Csv("自动刷新"), Csv("opencode-go"), Csv(""), Csv(""), Csv(""), Csv(""), Csv(""),
                    Csv(""), Csv(""), Csv("自动刷新"), Csv(result), Csv(""), Csv(now), Csv(detail)
                }));
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(true));
            }
            catch
            {
            }
        }

        private static string Csv(string value)
        {
            string text = value == null ? "" : value;
            if (text.IndexOf('"') >= 0) { text = text.Replace("\"", "\"\""); }
            if (text.IndexOf(',') >= 0 || text.IndexOf('"') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
            {
                return "\"" + text + "\"";
            }
            return text;
        }

        public static Dictionary<string, CodexDur> LoadCodexDurations()
        {
            var map = new Dictionary<string, CodexDur>();
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            if (python == null || !File.Exists(helper)) { return map; }
            string stdout, stderr;
            try
            {
                Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(DbPath()) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " codexdur 3", out stdout, out stderr);
            }
            catch
            {
                return map;
            }
            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string body = line.TrimEnd('\r');
                if (!body.StartsWith("CDUR\t")) { continue; }
                string[] f = body.Split('\t');
                if (f.Length < 5) { continue; }
                long ms;
                if (!long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ms)) { continue; }
                var info = new CodexDur();
                info.Ms = ms;
                info.Effort = f.Length >= 7 ? f[6].Trim() : "";
                map[f[1] + "|" + f[4] + "|" + f[5]] = info;
            }
            return map;
        }

        public static void ApplyCodexDurations(List<ConnRow> rows, Dictionary<string, CodexDur> map)
        {
            if (rows == null || map == null || map.Count == 0) { return; }
            foreach (ConnRow row in rows)
            {
                if (row.Latency > 0) { continue; }
                if (row.AppType != "codex") { continue; }
                CodexDur info;
                if (map.TryGetValue(row.SessionId + "|" + row.InTokens.ToString(CultureInfo.InvariantCulture)
                        + "|" + row.OutTokens.ToString(CultureInfo.InvariantCulture), out info) && info != null)
                {
                    if (info.Ms > 1) { row.Latency = info.Ms; row.LatencyApprox = true; }
                    row.LogEffort = info.Effort;
                }
            }
        }

        public static List<ThinkSample> LoadThinkSamples()
        {
            var samples = new List<ThinkSample>();
            try
            {
                string dir = Path.Combine(ToolsDir(), "history");
                if (!Directory.Exists(dir)) { return samples; }
                var files = ListArchivesNewestFirst(dir);
                if (files.Count == 0) { return samples; }

                // 同一份留档没变就不再重复扫描（刷新很频繁，历史目录可能有上千个留档）
                string newest = files[0];
                DateTime stamp = File.GetLastWriteTimeUtc(newest);
                if (thinkCacheSamples != null && thinkCacheNewest == newest && thinkCacheStampUtc == stamp) { return thinkCacheSamples; }

                var found = new List<ThinkSample>();
                int scanned = 0;
                foreach (string candidate in files)
                {
                    if (scanned++ >= 60) { break; }
                    if (!HasPerRequestHeader(candidate)) { continue; }
                    found = ParseThinkSamplesFromCsv(candidate);
                    if (found.Count > 0) { break; }
                }
                thinkCacheSamples = found;
                thinkCacheNewest = newest;
                thinkCacheStampUtc = stamp;
                return found;
            }
            catch
            {
            }
            return samples;
        }

        private static string thinkCacheNewest = "";
        private static DateTime thinkCacheStampUtc = DateTime.MinValue;
        private static List<ThinkSample> thinkCacheSamples;

        // 每个文件只取一次时间戳，排序比较器里不再访问磁盘
        private static List<string> ListArchivesNewestFirst(string dir)
        {
            var pairs = new List<KeyValuePair<DateTime, string>>();
            foreach (string file in Directory.GetFiles(dir, "official-usage-*.csv"))
            {
                pairs.Add(new KeyValuePair<DateTime, string>(File.GetLastWriteTimeUtc(file), file));
            }
            pairs.Sort(delegate (KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b)
            {
                return b.Key.CompareTo(a.Key);
            });
            var result = new List<string>(pairs.Count);
            foreach (KeyValuePair<DateTime, string> pair in pairs) { result.Add(pair.Value); }
            return result;
        }

        // 只读第一行判断是不是「逐条 CSV」：v1 有 created_at，v2 按日聚合没有
        private static bool HasPerRequestHeader(string csvFile)
        {
            try
            {
                using (var reader = new StreamReader(csvFile, Encoding.UTF8))
                {
                    string head = reader.ReadLine();
                    if (head == null) { return false; }
                    foreach (string cell in head.Split(','))
                    {
                        if (cell.Trim().Trim('"') == "created_at") { return true; }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        // 留档轮转：官方用量 CSV 只保留最新 N 份（默认 400），更旧的可随时从接口重拉
        public static int ArchiveKeepValue
        {
            get
            {
                int value;
                string raw = ConfigValue("archiveKeep");
                if (int.TryParse(raw, out value) && value >= 50) { return value; }
                return 400;
            }
        }

        public static int PruneOfficialArchives(string dir)
        {
            int removed = 0;
            try
            {
                var files = ListArchivesNewestFirst(dir);
                int keep = ArchiveKeepValue;
                for (int i = keep; i < files.Count; i++)
                {
                    try { File.Delete(files[i]); removed++; }
                    catch { }
                }
            }
            catch
            {
            }
            return removed;
        }

        // 只认带 created_at 的逐条 CSV（v1）；v2 按「日 × 模型」聚合、没有逐条档位，返回空让调用方继续找旧文件
        private static List<ThinkSample> ParseThinkSamplesFromCsv(string csvFile)
        {
            var samples = new List<ThinkSample>();
            try
            {
                int colModel = -1, colEffort = -1, colReason = -1, colTime = -1, colIn = -1, colOut = -1, colCr = -1;
                foreach (string line in File.ReadAllLines(csvFile, Encoding.UTF8))
                {
                    if (line.Trim().Length == 0) { continue; }
                    string[] cells = line.Split(',');
                    if (colModel < 0)
                    {
                        for (int i = 0; i < cells.Length; i++)
                        {
                            string cell = cells[i].Trim().Trim('"');
                            if (cell == "model") { colModel = i; }
                            else if (cell == "reasoning_effort") { colEffort = i; }
                            else if (cell == "reasoning_tokens") { colReason = i; }
                            else if (cell == "created_at") { colTime = i; }
                            else if (cell == "input_tokens") { colIn = i; }
                            else if (cell == "output_tokens") { colOut = i; }
                            else if (cell == "cache_read_tokens") { colCr = i; }
                        }
                        continue;
                    }
                    if (colModel >= cells.Length || colTime < 0 || colTime >= cells.Length) { continue; }
                    var sample = new ThinkSample();
                    sample.Model = cells[colModel].Trim().Trim('"');
                    sample.Effort = colEffort >= 0 && colEffort < cells.Length ? cells[colEffort].Trim().Trim('"') : "";
                    long reasoning;
                    if (colReason >= 0 && colReason < cells.Length && long.TryParse(cells[colReason].Trim().Trim('"'), out reasoning)) { sample.Reasoning = reasoning; }
                    long value;
                    if (colIn >= 0 && colIn < cells.Length && long.TryParse(cells[colIn].Trim().Trim('"'), out value)) { sample.Input = value; }
                    if (colOut >= 0 && colOut < cells.Length && long.TryParse(cells[colOut].Trim().Trim('"'), out value)) { sample.Output = value; }
                    if (colCr >= 0 && colCr < cells.Length && long.TryParse(cells[colCr].Trim().Trim('"'), out value)) { sample.CacheRead = value; }
                    DateTime when;
                    string raw = cells[colTime].Trim().Trim('"').Replace("Z", "");
                    if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when))
                    {
                        sample.Epoch = (long)(when - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                        samples.Add(sample);
                    }
                }
            }
            catch
            {
            }
            return samples;
        }

        private static string ShortTokens(long value)
        {
            if (value >= 100000000L) { return (value / 100000000.0).ToString("0.#", CultureInfo.InvariantCulture) + "亿"; }   // 统一口径
            if (value >= 1000000) { return (value / 1000000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M"; }
            if (value >= 1000) { return (value / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k"; }
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static void ApplyThink(List<ConnRow> rows, List<ThinkSample> samples)
        {
            if (rows == null || samples == null || samples.Count == 0) { return; }
            // 用 token 数精确匹配（同一请求在本地记录与官方 CSV 里的 token 必然一致），
            // 不再按「模型 + 时间」匹配 —— 那样会把 Codex 的等级错配到 Claude 行上。
            var byOutput = new Dictionary<string, ThinkSample>();
            var byInput = new Dictionary<string, ThinkSample>();
            foreach (ThinkSample item in samples)
            {
                if (item.Output > 0 || item.CacheRead > 0)
                {
                    string key = item.Output + "|" + item.CacheRead;
                    if (!byOutput.ContainsKey(key)) { byOutput[key] = item; }
                }
                if (item.Input > 0 || item.Output > 0)
                {
                    string key = item.Input + "|" + item.Output;
                    if (!byInput.ContainsKey(key)) { byInput[key] = item; }
                }
            }

            foreach (ConnRow row in rows)
            {
                ThinkSample best = null;
                if (!byOutput.TryGetValue(row.OutTokens + "|" + row.CacheRead, out best))
                {
                    byInput.TryGetValue(row.InTokens + "|" + row.OutTokens, out best);
                }
                if (best == null) { continue; }

                string effort = best.Effort;
                if (effort == "low" || effort == "medium" || effort == "high" || effort == "xhigh")
                {
                    row.Think = "开启(" + effort + ")";
                    row.ThinkTier = 1;
                }
                else if (effort == "none")
                {
                    row.Think = "关闭(none)";
                    row.ThinkTier = 2;
                }
                else if (best.Reasoning > 0)
                {
                    row.Think = "开启(未标注 " + ShortTokens(best.Reasoning) + ")";
                    row.ThinkTier = 1;
                }
                else
                {
                    row.Think = "无思考";
                    row.ThinkTier = 3;
                }
            }
        }

        public static void LoadConnectivity(Snapshot snap, int limit, List<string> warnings)
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(ToolsDir(), "ccswitch-claude-calls.py");
            string db = DbPath();
            if (python == null) { warnings.Add("没有找到 python.exe，无法读取本机请求记录（最近 10 次 / 缓存命中率）。请安装 Python 3 并勾选 Add python.exe to PATH。"); return; }
            if (!File.Exists(helper)) { warnings.Add("缺少 ccswitch-claude-calls.py：" + helper); return; }
            // 不要求 CC S 数据库存在：没有 CC S 的新电脑也要继续读 OpenCode 桌面版 opencode.db 与 Codex 会话日志；
            // 助手脚本内部已对 CC S 数据库缺失做容错（返回空 CC S 行，继续读本机其它来源）。

            string stdout, stderr;
            try
            {
                Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(db) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " conn "
                    + limit.ToString(CultureInfo.InvariantCulture), out stdout, out stderr);
            }
            catch (Exception ex)
            {
                warnings.Add("读取最近请求连通性失败：" + ex.Message);
                return;
            }

            foreach (string line in stdout.Split(new char[] { '\n' }))
            {
                string text = line.TrimEnd('\r');
                if (!text.StartsWith("CONN\t")) { continue; }
                string[] f = text.Split('\t');
                if (f.Length < 10) { continue; }

                var row = new ConnRow();
                row.Stamp = f[1];
                row.AppType = f[2];
                row.AppLabel = AppLabel(f[2]);
                row.RequestModel = f[3];
                row.ActualModel = f[4];
                row.Status = f[5];
                long v;
                if (long.TryParse(f[6], out v)) { row.Latency = v; }
                if (long.TryParse(f[7], out v)) { row.FirstToken = v; }
                row.Streaming = f[8] == "1";
                row.ErrorHead = f[9];
                row.Session = f.Length >= 11 ? f[10] : "";
                row.SessionId = f.Length >= 12 ? f[11] : "";
                long tok;
                if (f.Length >= 13 && long.TryParse(f[12], out tok)) { row.InTokens = tok; }
                if (f.Length >= 14 && long.TryParse(f[13], out tok)) { row.OutTokens = tok; }
                if (f.Length >= 15 && long.TryParse(f[14], out tok)) { row.CacheRead = tok; }
                if (f.Length >= 16) { row.LogEffort = f[15].Trim(); }   // 第16列：opencode 桌面版的 variant（思考档位）
                snap.Conn.Add(row);
            }
        }

        // 没有 CC S 数据库时：如果用户从网页控制台导入了请求日志（history\\console-logs.tsv），
        // 用这份上游日志作为「最近 10 次请求连通性」/缓存命中告警的基准（本机有数据时不覆盖）。
        public static void AppendConsoleLogRows(Snapshot snap)
        {
            if (snap == null || snap.Conn == null || snap.Conn.Count > 0) { return; }
            try
            {
                string path = Path.Combine(ToolsDir(), "history", "console-logs.tsv");
                if (!File.Exists(path)) { return; }
                var rows = new List<ConnRow>();
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = (raw ?? "").TrimEnd('\r');
                    if (line.Length == 0) { continue; }
                    string[] f = line.Split('\t');
                    if (f.Length < 11) { continue; }
                    long epoch;
                    if (!long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out epoch) || epoch <= 0) { continue; }
                    var row = new ConnRow();
                    row.Stamp = DateTimeOffset.FromUnixTimeSeconds(epoch).ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture);
                    row.AppType = "opencode-console";
                    row.AppLabel = AppLabel("opencode-console");
                    row.Status = f[1];
                    row.Endpoint = f[2];
                    long v;
                    if (long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) { row.FirstToken = v; }
                    if (long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) { row.Latency = v; }
                    row.RequestModel = f[6].Length > 0 ? f[6] : "--";
                    row.ActualModel = row.RequestModel;
                    if (long.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) { row.InTokens = v; }
                    if (long.TryParse(f[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) { row.OutTokens = v; }
                    long cr;
                    if (long.TryParse(f[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out cr)) { row.CacheRead = cr; }
                    else { row.CacheRead = -1; }
                    row.Session = "控制台日志导出（上游）";
                    row.Streaming = false;
                    rows.Add(row);
                }
                if (rows.Count == 0) { return; }
                rows.Sort(delegate(ConnRow a, ConnRow b) { return string.CompareOrdinal(b.Stamp, a.Stamp); });
                int take = Math.Min(rows.Count, 100);
                for (int i = 0; i < take; i++) { snap.Conn.Add(rows[i]); }
            }
            catch { }
        }

        private sealed class OfficialCsvRow
        {
            public string Day = "";
            public string Model = "";
            public long Requests;
            public long In;
            public long Out;
            public long CacheRead;
            public long CacheWrite;
            public double Cost;
        }

        private static string[] SplitCsvSimple(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool inQ = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQ)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else { inQ = false; }
                    }
                    else { sb.Append(c); }
                }
                else if (c == '"') { inQ = true; }
                else if (c == ',') { list.Add(sb.ToString()); sb.Length = 0; }
                else { sb.Append(c); }
            }
            list.Add(sb.ToString());
            return list.ToArray();
        }

        private static int HeadIndex(string[] head, string name)
        {
            for (int i = 0; i < head.Length; i++)
            {
                if (string.Equals(head[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) { return i; }
            }
            return -1;
        }

        private static long CsvLong(string[] cells, int idx)
        {
            if (idx < 0 || idx >= cells.Length) { return 0; }
            long v;
            long.TryParse(cells[idx].Trim().Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
            return v;
        }

        private static double CsvDouble(string[] cells, int idx)
        {
            if (idx < 0 || idx >= cells.Length) { return 0; }
            double v;
            double.TryParse(cells[idx].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            return v;
        }

        // 没有 CC S 记录时用官方用量导出的按日汇总补全 5h/周/月窗口 token 与前三模型（精确到 UTC 日，属于近似）
        public static void LoadOfficialQuotaFallback(Snapshot snap)
        {
            if (snap == null) { return; }
            bool anyLocal = false;
            foreach (QuotaTokenInfo it in snap.QuotaTokens) { if (it.Tokens > 0) { anyLocal = true; break; } }
            if (anyLocal) { return; }
            snap.QuotaTokens.Clear();
            try
            {
                string dir = Path.Combine(ToolsDir(), "history");
                if (!Directory.Exists(dir)) { return; }
                string newest = "";
                DateTime newestUtc = DateTime.MinValue;
                foreach (string file in Directory.GetFiles(dir, "official-usage-*.csv"))
                {
                    DateTime t = File.GetLastWriteTimeUtc(file);
                    if (newest.Length == 0 || t > newestUtc) { newest = file; newestUtc = t; }
                }
                if (newest.Length == 0) { return; }
                string[] lines = File.ReadAllLines(newest, Encoding.UTF8);
                if (lines.Length < 2) { return; }
                string[] head = SplitCsvSimple(lines[0]);
                int iDay = HeadIndex(head, "day");
                int iModel = HeadIndex(head, "model");
                if (iDay < 0 || iModel < 0) { return; }
                int iReq = HeadIndex(head, "requests");
                int iIn = HeadIndex(head, "input_tokens");
                int iOut = HeadIndex(head, "output_tokens");
                int iCr = HeadIndex(head, "cache_read_tokens");
                int iCw5 = HeadIndex(head, "cache_write_5m_tokens");
                int iCw1 = HeadIndex(head, "cache_write_1h_tokens");
                int iCost = HeadIndex(head, "cost_usd");
                var rows = new List<OfficialCsvRow>();
                for (int li = 1; li < lines.Length; li++)
                {
                    string line = lines[li];
                    if (string.IsNullOrEmpty(line) || line.Trim().Length == 0) { continue; }
                    string[] c = SplitCsvSimple(line);
                    var r = new OfficialCsvRow();
                    r.Day = (iDay < c.Length ? c[iDay] : "").Trim();
                    r.Model = (iModel < c.Length ? c[iModel] : "").Trim();
                    if (r.Day.Length < 10) { continue; }
                    r.Requests = CsvLong(c, iReq);
                    r.In = CsvLong(c, iIn);
                    r.Out = CsvLong(c, iOut);
                    r.CacheRead = CsvLong(c, iCr);
                    r.CacheWrite = CsvLong(c, iCw5) + CsvLong(c, iCw1);
                    r.Cost = CsvDouble(c, iCost);
                    rows.Add(r);
                }
                if (rows.Count == 0) { return; }
                long resetRolling = 0, resetWeekly = 0, resetMonthly = 0;
                foreach (QuotaPeriod q in snap.Quota)
                {
                    if (q.Label == "5 小时") { resetRolling = q.ResetEpoch; }
                    else if (q.Label == "每周") { resetWeekly = q.ResetEpoch; }
                    else if (q.Label == "每月") { resetMonthly = q.ResetEpoch; }
                }
                DateTime nowUtc = DateTime.UtcNow;
                DateTime startRolling = (resetRolling > 0 ? DateTimeOffset.FromUnixTimeSeconds(resetRolling).UtcDateTime.AddHours(-5) : nowUtc.AddHours(-5)).Date;
                DateTime startWeekly = (resetWeekly > 0 ? DateTimeOffset.FromUnixTimeSeconds(resetWeekly).UtcDateTime.AddDays(-7) : nowUtc.AddDays(-7)).Date;
                DateTime startMonthly = resetMonthly > 0 ? DateTimeOffset.FromUnixTimeSeconds(resetMonthly).UtcDateTime.AddMonths(-1).Date : nowUtc.AddDays(-30).Date;
                string todayKey = nowUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                AddOfficialWindow(snap, "5 小时", rows, startRolling.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), todayKey, false);
                AddOfficialWindow(snap, "每周", rows, startWeekly.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), todayKey, false);
                AddOfficialWindow(snap, "每月", rows, startMonthly.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), todayKey, true);
            }
            catch { }
        }

        private static void AddOfficialWindow(Snapshot snap, string label, List<OfficialCsvRow> rows, string startDay, string todayKey, bool buildTop)
        {
            var info = new QuotaTokenInfo();
            info.Label = label;
            info.FromOfficial = true;
            var byModel = new Dictionary<string, QuotaModelRow>(StringComparer.OrdinalIgnoreCase);
            foreach (OfficialCsvRow r in rows)
            {
                if (string.CompareOrdinal(r.Day, startDay) < 0) { continue; }
                if (string.CompareOrdinal(r.Day, todayKey) > 0) { continue; }
                long total = r.In + r.Out + r.CacheRead + r.CacheWrite;
                info.In += r.In; info.Out += r.Out; info.CacheRead += r.CacheRead; info.CacheCreate += r.CacheWrite;
                info.Tokens += total; info.Requests += r.Requests; info.Cost += r.Cost;
                if (buildTop && r.Model.Length > 0)
                {
                    QuotaModelRow mr;
                    if (!byModel.TryGetValue(r.Model, out mr)) { mr = new QuotaModelRow(); mr.Model = r.Model; byModel[r.Model] = mr; }
                    mr.Tokens += total;
                    mr.Cost += r.Cost;
                }
            }
            if (buildTop)
            {
                foreach (QuotaModelRow mr in byModel.Values)
                {
                    foreach (LimitRow lr in snap.Limits)
                    {
                        if (string.Equals(lr.Model, mr.Model, StringComparison.OrdinalIgnoreCase))
                        {
                            mr.MonthlyLimit = lr.EffectiveUsd > 0 ? lr.EffectiveUsd : lr.BaseUsd;
                            break;
                        }
                    }
                    info.Top.Add(mr);
                }
                info.Top.Sort(delegate(QuotaModelRow a, QuotaModelRow b) { return b.Tokens.CompareTo(a.Tokens); });
            }
            snap.QuotaTokens.Add(info);
        }

        public static Snapshot Gather(int days, string expectedModel, bool writeCsv)
        {
            ClientPaths.ExportEnv();
            var snap = new Snapshot();
            snap.Stamp = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss");
            snap.ExpectedModel = string.IsNullOrEmpty(expectedModel) ? ExpectedDefault : expectedModel;
            snap.Days = days;
            int safeDays = Math.Max(1, days);

            // Local request history must remain available even if an old account key
            // is rejected. Previously FetchQuota threw before LoadConnectivity ran,
            // leaving the main table frozen on the last successful morning refresh.
            Step("① 读取 API 密钥");
            string key = FindKey(snap.Warnings);
            snap.KeyMasked = MaskKey(key);
            Proc.FindPython();   // 预热 Python 路径缓存，避免多线程同时探测

            // ---- 并行阶段：额度接口 HTTP + 本机各数据源同时读取（互不依赖，原来串行要 20 秒以上）----
            Step("② 并行读取：额度接口 / 本机请求记录 / 会话日志 / 官方用量 / 耗时档位");
            var wQuota = new List<string>();
            var wCalls = new List<string>();
            var wZero = new List<string>();
            var wLimits = new List<string>();
            var wConn = new List<string>();
            var wRate = new List<string>();
            string quotaBody = null;
            Exception quotaError = null;
            string offLine = "";
            string offTip = "";
            Dictionary<string, CodexDur> codexDurs = null;

            var tasks = new List<Task>();
            if (key != null)
            {
                tasks.Add(Task.Factory.StartNew(delegate()
                {
                    try { quotaBody = FetchQuota(key); }
                    catch (Exception ex) { quotaError = ex; }
                }));
            }
            tasks.Add(Task.Factory.StartNew(delegate() { try { LoadCalls(snap, safeDays, wCalls); } catch (Exception ex) { wCalls.Add("读取本机调用记录失败：" + ex.Message); } }));
            tasks.Add(Task.Factory.StartNew(delegate() { try { LoadZeroMiss(snap, wZero); } catch (Exception ex) { wZero.Add("读取整段未命中统计失败：" + ex.Message); } }));
            tasks.Add(Task.Factory.StartNew(delegate() { try { LoadLimits(snap, wLimits); } catch (Exception ex) { wLimits.Add("读取官方额度表失败：" + ex.Message); } }));
            tasks.Add(Task.Factory.StartNew(delegate() { try { string t; offLine = OfficialTotalsLine(out t); offTip = t ?? ""; } catch (Exception ex) { offTip = ex.Message; } }));
            tasks.Add(Task.Factory.StartNew(delegate() { try { LoadConnectivity(snap, 300, wConn); } catch (Exception ex) { wConn.Add("读取最近请求连通性失败：" + ex.Message); } }));
            tasks.Add(Task.Factory.StartNew(delegate() { try { LoadRate429(snap, wRate); } catch (Exception ex) { wRate.Add("读取 429 限流统计失败：" + ex.Message); } }));
            tasks.Add(Task.Factory.StartNew(delegate() { try { codexDurs = LoadCodexDurations(); } catch { codexDurs = new Dictionary<string, CodexDur>(); } }));

            Task.WaitAll(tasks.ToArray());
            AppendWarnings(snap.Warnings, wCalls);
            AppendWarnings(snap.Warnings, wZero);
            AppendWarnings(snap.Warnings, wLimits);
            AppendWarnings(snap.Warnings, wConn);
            AppendWarnings(snap.Warnings, wRate);

            if (key != null)
            {
                if (quotaError != null)
                {
                    snap.Warnings.Add("额度查询失败，但本机请求记录已继续刷新：" + quotaError.Message);
                }
                else
                {
                    snap.RawBody = quotaBody ?? "";
                    ParseQuota(snap.RawBody, snap);
                    if (snap.Quota.Count == 0)
                    {
                        snap.Warnings.Add("额度接口返回了非预期内容，原始返回见“按小时分布”页。");
                    }
                }
            }
            else
            {
                snap.Warnings.Add("没有找到 API Key，本次只显示调用记录。新账号可直接填写 oc_sk_ 密钥。");
            }

            Step("③ 汇总套餐窗口余量 / 官方用量");
            LoadQuotaTokens(snap, wQuota);   // 依赖额度重置时间，放在并行阶段之后
            AppendWarnings(snap.Warnings, wQuota);
            LoadOfficialQuotaFallback(snap);      // 本机没有 CC S 记录时，用官方用量导出 CSV 的按日汇总补全窗口 token / 前三模型
            snap.OfficialTotals = offLine ?? "";
            snap.OfficialTotalsTip = offTip ?? "";

            AppendConsoleLogRows(snap);           // 本机没有 CC S/Codex/OpenCode 桌面记录时，用已导入的上游控制台日志作基准
            foreach (ConnRow recent in snap.Conn)
            {
                if (recent.AppType != "claude-desktop") { continue; }
                string err = recent.ErrorHead ?? "";
                if (err.IndexOf("requires Global regions", StringComparison.OrdinalIgnoreCase) >= 0
                    || err.IndexOf("Select Global", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    snap.Warnings.Add("Claude 桌面版本地网关已经接通，但 OpenCode 云端拒绝当前模型：请在当前工作区 Privacy 中选择 Global。此项属于云端隐私/数据区域设置，本地修复不能代改。");
                }
                break;
            }

            Step("④ 合并思考档位与耗时");
            ApplyThink(snap.Conn, LoadThinkSamples());
            ApplyCodexDurations(snap.Conn, codexDurs ?? new Dictionary<string, CodexDur>());

            if (writeCsv)
            {
                try
                {
                    WriteCsv(snap);
                }
                catch (Exception ex)
                {
                    snap.CsvError = ex.Message;
                }
            }
            return snap;
        }

        private static void AppendWarnings(List<string> target, List<string> source)
        {
            if (target == null || source == null) { return; }
            for (int i = 0; i < source.Count; i++) { target.Add(source[i]); }
        }
    }
    // ================= 会话风控 / 自动中断 / 新会话稳定测试 / 恢复继续 =================
    internal static class RiskUtil
    {
        public static long ParseLocalEpoch(string stamp)
        {
            DateTime dt;
            if (DateTime.TryParseExact(stamp ?? "", "yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                return new DateTimeOffset(dt).ToUnixTimeSeconds();
            }
            if (DateTime.TryParse(stamp ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                return new DateTimeOffset(dt).ToUnixTimeSeconds();
            }
            return 0;
        }

        public static string ShortText(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) { return ""; }
            string t = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return t.Length <= maxLen ? t : t.Substring(0, maxLen) + "…";
        }

        public static string JsonEscape(string s)
        {
            if (s == null) { return ""; }
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }
    }

    internal static class RiskActionService
    {
        public const string ProbePrompt = "仅回复：OK（缓存稳定性测试，请勿调用任何工具）";
        public const string ResumePrompt = "继续";

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, IntPtr dwExtraInfo);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        public static string QuoteArg(string s)
        {
            if (s == null) { s = ""; }
            if (s.Length == 0) { return "\"\""; }
            if (s.IndexOfAny(new char[] { ' ', '\t', '"', '\n', '\r' }) < 0) { return s; }
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\') { backslashes++; continue; }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                    continue;
                }
                if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                sb.Append(c);
            }
            if (backslashes > 0) { sb.Append('\\', backslashes * 2); }
            sb.Append('"');
            return sb.ToString();
        }

        public static string RunProcess(string exe, string args, string workDir, int timeoutMs)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) { return "ERR:找不到可执行文件 " + exe; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                if (!string.IsNullOrEmpty(workDir)) { psi.WorkingDirectory = workDir; }
                using (Process p = Process.Start(psi))
                {
                    StringBuilder outSb = new StringBuilder();
                    StringBuilder errSb = new StringBuilder();
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) { outSb.AppendLine(e.Data); } };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) { errSb.AppendLine(e.Data); } };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return "TIMEOUT:" + RiskUtil.ShortText(outSb.ToString() + " " + errSb.ToString(), 220);
                    }
                    p.WaitForExit();
                    string outText = outSb.ToString();
                    string errText = errSb.ToString();
                    string body = outText.Length > 0 ? outText : errText;
                    return (p.ExitCode == 0 ? "OK:" : ("ERR(" + p.ExitCode + "):")) + RiskUtil.ShortText(body, 260);
                }
            }
            catch (Exception ex)
            {
                return "ERR:" + ex.Message;
            }
        }

        public static string NormalizeApp(string appType)
        {
            if (string.IsNullOrEmpty(appType)) { return ""; }
            string a = appType.ToLowerInvariant();
            if (a.StartsWith("claude")) { return "claude"; }
            if (a == "codex") { return "codex"; }
            if (a == "opencode-desktop" || a == "opencode-console") { return "opencode"; }
            return a;
        }

        public static string OpenCodeApi(string method, string path, string json)
        {
            string cli = ClientPaths.OpenCodeCli();
            if (cli.Length == 0) { return "ERR:未找到 opencode-cli.exe（请确认已安装并运行过 OpenCode 桌面版）"; }
            string args = "api " + method + " " + path;
            if (!string.IsNullOrEmpty(json)) { args += " --data " + QuoteArg(json); }
            return RunProcess(cli, args, null, 30000);
        }

        public static string ExtractOpenCodeSessionId(string response)
        {
            if (string.IsNullOrEmpty(response)) { return ""; }
            Match m = Regex.Match(response, "\"id\"\\s*:\\s*\"(ses_[A-Za-z0-9]+)\"");
            if (m.Success) { return m.Groups[1].Value; }
            return "";
        }

        public static string ProbeDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ocg-risk-probe");
            try { if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); } } catch { }
            return dir;
        }

        public static string StartProbe(string appType, out string newSessionId)
        {
            newSessionId = "";
            string app = NormalizeApp(appType);
            if (app == "opencode")
            {
                string create = OpenCodeApi("POST", "/api/session", "{\"title\":\"风控稳定测试\"}");
                string sid = ExtractOpenCodeSessionId(create);
                if (sid.Length == 0) { return "创建 OpenCode 测试会话失败：" + create; }
                newSessionId = sid;
                string pr = OpenCodeApi("POST", "/api/session/" + sid + "/prompt", "{\"text\":\"" + RiskUtil.JsonEscape(ProbePrompt) + "\"}");
                return "已创建 OpenCode 测试会话 " + sid + " 并发送第 1 次测试：" + pr;
            }
            if (app == "codex")
            {
                string cli = ClientPaths.CodexCli();
                if (cli.Length == 0) { return "未找到 codex.exe（Codex CLI）"; }
                string args = "exec --skip-git-repo-check --sandbox read-only -C " + QuoteArg(ProbeDir()) + " " + QuoteArg(ProbePrompt);
                return "已启动 Codex 新会话测试：" + RunProcess(cli, args, ProbeDir(), 120000);
            }
            if (app == "claude")
            {
                string cli = ClientPaths.ClaudeCli();
                if (cli.Length == 0) { return "未找到 claude.exe（Claude Code CLI）"; }
                string args = "-p " + QuoteArg(ProbePrompt);
                return "已启动 Claude 新会话测试：" + RunProcess(cli, args, ProbeDir(), 120000);
            }
            return "不支持的客户端类型：" + appType;
        }

        public static string SendPrompt(string appType, string sessionId, string text, bool isProbe)
        {
            string app = NormalizeApp(appType);
            if (app == "opencode")
            {
                if (string.IsNullOrEmpty(sessionId)) { return "ERR:OpenCode 会话 ID 为空"; }
                return OpenCodeApi("POST", "/api/session/" + sessionId + "/prompt", "{\"text\":\"" + RiskUtil.JsonEscape(text) + "\"}");
            }
            if (app == "codex")
            {
                if (string.IsNullOrEmpty(sessionId)) { return "ERR:Codex 会话 ID 为空"; }
                string cli = ClientPaths.CodexCli();
                if (cli.Length == 0) { return "未找到 codex.exe（Codex CLI）"; }
                if (!isProbe)
                {
                    string qr = RunProcess(cli, "queue --thread " + QuoteArg(sessionId) + " --message " + QuoteArg(text), ProbeDir(), 20000);
                    if (qr.StartsWith("OK:")) { return "queue：" + qr; }
                }
                string args = "exec resume --skip-git-repo-check --sandbox read-only -C " + QuoteArg(ProbeDir()) + " " + QuoteArg(sessionId) + " " + QuoteArg(text);
                return RunProcess(cli, args, ProbeDir(), 120000);
            }
            if (app == "claude")
            {
                if (string.IsNullOrEmpty(sessionId)) { return "ERR:Claude 会话 ID 为空"; }
                string cli = ClientPaths.ClaudeCli();
                if (cli.Length == 0) { return "未找到 claude.exe（Claude Code CLI）"; }
                string args = "--resume " + QuoteArg(sessionId) + " -p " + QuoteArg(text);
                return RunProcess(cli, args, ProbeDir(), 120000);
            }
            return "不支持的客户端类型：" + appType;
        }

        public static string InterruptSession(string appType, string sessionId)
        {
            string app = NormalizeApp(appType);
            if (app == "opencode")
            {
                if (string.IsNullOrEmpty(sessionId)) { return "ERR:OpenCode 会话 ID 为空"; }
                return OpenCodeApi("POST", "/api/session/" + sessionId + "/interrupt", null);
            }
            if (app == "codex") { return SendEscape("codex"); }
            if (app == "claude") { return SendEscape("claude"); }
            return "不支持的客户端类型：" + appType;
        }

        public static string ResumeSession(string appType, string sessionId)
        {
            return SendPrompt(appType, sessionId, ResumePrompt, false);
        }

        private static string SendEscape(string kind)
        {
            try
            {
                IntPtr target = IntPtr.Zero;
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        if (p.MainWindowHandle == IntPtr.Zero) { continue; }
                        string nm = p.ProcessName.ToLowerInvariant();
                        string title = p.MainWindowTitle ?? "";
                        bool hit = false;
                        if (kind == "claude" && (nm == "claude" || title.IndexOf("Claude", StringComparison.OrdinalIgnoreCase) >= 0)) { hit = true; }
                        if (kind == "codex" && (nm == "codex" || nm == "chatgpt" || title.IndexOf("Codex", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("ChatGPT", StringComparison.OrdinalIgnoreCase) >= 0)) { hit = true; }
                        if (hit) { target = p.MainWindowHandle; break; }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
                string escLabel = kind == "codex" ? "Codex/ChatGPT" : "Claude";
                if (target == IntPtr.Zero) { return "ERRS:未找到 " + escLabel + " 客户端窗口（请在客户端手动停止该会话）"; }
                IntPtr prev = GetForegroundWindow();
                ShowWindow(target, 9);
                SetForegroundWindow(target);
                Thread.Sleep(150);
                keybd_event(0x1B, 0, 0, IntPtr.Zero);
                keybd_event(0x1B, 0, 2, IntPtr.Zero);
                Thread.Sleep(150);
                if (prev != IntPtr.Zero && prev != target) { try { SetForegroundWindow(prev); } catch { } }
                return "SENT:已向 " + escLabel + " 窗口发送 Esc（只发送按键，未确认该会话是否停止）";
            }
            catch (Exception ex)
            {
                return "ERRS:" + ex.Message;
            }
        }
    }

    internal sealed class RiskRowInfo
    {
        public string AppKey = "";
        public string AppLabel = "";
        public string SessionId = "";
        public string SessionLabel = "";
        public string Model = "";
        public long Epoch;
        public long Total;
        public double Pct;
        public bool Big;
    }

    internal sealed class RiskSessionInfo
    {
        public string Key = "";
        public string AppType = "";
        public string AppLabel = "";
        public string SessionId = "";
        public string Label = "";
        public string Model = "";
        public bool IsOld;
        public bool EpisodeOld;
        public int BigSeen;
        public double LastPct = -1;
        public double BaselinePct = -1;
        public double TriggerPct = -1;
        public string Phase = "normal";
        public string Reason = "";
        public string StatusText = "正常";
        public bool InterruptUnverified;   // true=只发送了 Esc 按键，无法确认该会话真的被中断
        public long TriggerEpoch;
        public int AfterTrigger;
        public DateTime LastSeen = DateTime.MinValue;
        public DateTime FirstSeen = DateTime.MinValue;
        public DateTime LastActionUtc = DateTime.MinValue;
        public string ProbeSessionId = "";
        public int ProbeSent;
        public int ProbeStable;
        public int ProbeResponses;
        public long ProbeStartEpoch;
        public DateTime ProbeLastSentUtc = DateTime.MinValue;
        public string LastActionText = "";
        public string EventSeriesKey = "";
        public string EventId = "";
        public string EventLabel = "";
    }

    internal sealed class RiskAction
    {
        public string Type = "";
        public string Key = "";
        public string Reason = "";
        public bool StartProbe;
        public bool Manual;
    }

    internal static class SessionRiskGuard
    {
        public const double StablePct = 94.0;
        public const double RapidDropPoints = 5.0;
        public const long BigBodyTokens = 500000;
        private const int MaxProbeAttempts = 8;
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, RiskSessionInfo> States = new Dictionary<string, RiskSessionInfo>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> Lines = new List<string>();
        private static readonly List<string> Notifications = new List<string>();

        public static bool MonitorEnabled { get { return Loader.ConfigValue("riskMonitor") != "0"; } }
        public static bool AutoActionEnabled { get { return Loader.ConfigValue("riskAutoAction") != "0"; } }

        public static void Log(string text)
        {
            string line = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss") + "  " + text;
            lock (Sync)
            {
                Lines.Add(line);
                if (Lines.Count > 300) { Lines.RemoveRange(0, Lines.Count - 300); }
                try
                {
                    string dir = Path.Combine(Loader.ToolsDir(), "history");
                    if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                    File.AppendAllText(Path.Combine(dir, "session-risk.log"), line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }

        public static void Notify(string text)
        {
            lock (Sync)
            {
                Notifications.Add(text);
                if (Notifications.Count > 20) { Notifications.RemoveRange(0, Notifications.Count - 20); }
            }
        }

        public static List<string> DrainNotifications()
        {
            lock (Sync)
            {
                List<string> copy = new List<string>(Notifications);
                Notifications.Clear();
                return copy;
            }
        }

        public static string TextLog()
        {
            lock (Sync) { return string.Join(Environment.NewLine, Lines.ToArray()); }
        }

        public static void ClearStates()
        {
            lock (Sync)
            {
                States.Clear();
                // 事件风控只能由使用者在「事件警告」页确认知悉后解除，不能靠“清除风控状态”绕过。
                ApplyEventHoldsLocked(null);
            }
            Log("已清除普通风控会话状态（事件风控保留，需到事件警告确认）");
        }

        public static void TrimCaches()
        {
            lock (Sync)
            {
                if (States.Count > 150)
                {
                    List<RiskSessionInfo> list = new List<RiskSessionInfo>(States.Values);
                    list.Sort(delegate(RiskSessionInfo a, RiskSessionInfo b) { return b.LastSeen.CompareTo(a.LastSeen); });
                    for (int i = 150; i < list.Count; i++) { if (list[i].Phase == "normal") { States.Remove(list[i].Key); } }
                }
            }
        }

        public static List<RiskSessionInfo> GetRows()
        {
            lock (Sync)
            {
                List<RiskSessionInfo> list = new List<RiskSessionInfo>();
                foreach (RiskSessionInfo s in States.Values) { list.Add(CloneInfo(s)); }
                list.Sort(delegate(RiskSessionInfo a, RiskSessionInfo b) { return b.LastSeen.CompareTo(a.LastSeen); });
                return list;
            }
        }

        private static RiskSessionInfo CloneInfo(RiskSessionInfo s)
        {
            RiskSessionInfo c = new RiskSessionInfo();
            c.Key = s.Key; c.AppType = s.AppType; c.AppLabel = s.AppLabel; c.SessionId = s.SessionId; c.Label = s.Label; c.Model = s.Model;
            c.IsOld = s.IsOld; c.EpisodeOld = s.EpisodeOld; c.BigSeen = s.BigSeen; c.LastPct = s.LastPct; c.BaselinePct = s.BaselinePct;
            c.TriggerPct = s.TriggerPct; c.Phase = s.Phase; c.Reason = s.Reason; c.StatusText = s.StatusText; c.InterruptUnverified = s.InterruptUnverified; c.TriggerEpoch = s.TriggerEpoch;
            c.AfterTrigger = s.AfterTrigger; c.LastSeen = s.LastSeen; c.FirstSeen = s.FirstSeen; c.LastActionUtc = s.LastActionUtc;
            c.ProbeSessionId = s.ProbeSessionId; c.ProbeSent = s.ProbeSent; c.ProbeStable = s.ProbeStable; c.ProbeResponses = s.ProbeResponses;
            c.ProbeStartEpoch = s.ProbeStartEpoch; c.ProbeLastSentUtc = s.ProbeLastSentUtc; c.LastActionText = s.LastActionText;
            c.EventSeriesKey = s.EventSeriesKey; c.EventId = s.EventId; c.EventLabel = s.EventLabel;
            return c;
        }

        public static bool NeedsRefresh()
        {
            lock (Sync)
            {
                foreach (RiskSessionInfo s in States.Values) { if (s.Phase == "probing") { return true; } }
            }
            return false;
        }

        public static void Observe(Snapshot snap)
        {
            if (snap == null || snap.Conn == null) { return; }
            if (!MonitorEnabled) { return; }
            long nowEpoch = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            List<RiskRowInfo> all = new List<RiskRowInfo>();
            foreach (ConnRow row in snap.Conn)
            {
                if (row == null || string.IsNullOrEmpty(row.AppType) || string.IsNullOrEmpty(row.SessionId)) { continue; }
                if (row.CacheRead < 0) { continue; }
                string appKey = RiskActionService.NormalizeApp(row.AppType);
                if (appKey != "claude" && appKey != "codex" && appKey != "opencode") { continue; }
                long ep = RiskUtil.ParseLocalEpoch(row.Stamp);
                if (ep <= 0) { continue; }
                RiskRowInfo ri = new RiskRowInfo();
                ri.AppKey = appKey;
                ri.AppLabel = Loader.AppLabel(row.AppType);
                ri.SessionId = row.SessionId;
                ri.SessionLabel = !string.IsNullOrEmpty(row.Session) ? row.Session : row.SessionId;
                ri.Model = row.ActualModel;
                ri.Epoch = ep;
                bool isCodex = appKey == "codex";
                ri.Total = isCodex ? row.InTokens : (row.InTokens + row.CacheRead);
                ri.Pct = ri.Total > 0 ? row.CacheRead * 100.0 / ri.Total : 0;
                ri.Big = ri.Total >= 5000;
                all.Add(ri);
            }

            List<RiskAction> actions = new List<RiskAction>();
            lock (Sync)
            {
                Dictionary<string, List<RiskRowInfo>> groups = new Dictionary<string, List<RiskRowInfo>>(StringComparer.OrdinalIgnoreCase);
                foreach (RiskRowInfo ri in all)
                {
                    string gk = ri.AppKey + "|" + ri.SessionId;
                    List<RiskRowInfo> list;
                    if (!groups.TryGetValue(gk, out list)) { list = new List<RiskRowInfo>(); groups[gk] = list; }
                    list.Add(ri);
                }
                foreach (KeyValuePair<string, List<RiskRowInfo>> kv in groups)
                {
                    string key = kv.Key;
                    List<RiskRowInfo> rows = kv.Value;
                    rows.Sort(delegate(RiskRowInfo a, RiskRowInfo b) { return a.Epoch.CompareTo(b.Epoch); });
                    RiskRowInfo lastRow = rows[rows.Count - 1];
                    RiskSessionInfo st;
                    if (!States.TryGetValue(key, out st))
                    {
                        st = new RiskSessionInfo();
                        st.Key = key;
                        st.AppType = lastRow.AppKey;
                        st.SessionId = lastRow.SessionId;
                        st.FirstSeen = DateTimeOffset.FromUnixTimeSeconds(rows[0].Epoch).LocalDateTime;
                        States[key] = st;
                    }
                    st.AppType = lastRow.AppKey;
                    st.AppLabel = Loader.AppLabel(lastRow.AppKey == "opencode" ? "opencode-desktop" : lastRow.AppKey);
                    st.SessionId = lastRow.SessionId;
                    st.Label = lastRow.SessionLabel;
                    st.Model = lastRow.Model ?? "";
                    List<RiskRowInfo> big = new List<RiskRowInfo>();
                    foreach (RiskRowInfo ri in rows) { if (ri.Big) { big.Add(ri); } }
                    if (big.Count == 0) { continue; }
                    st.LastSeen = DateTimeOffset.FromUnixTimeSeconds(big[big.Count - 1].Epoch).LocalDateTime;
                    DateTime fs = DateTimeOffset.FromUnixTimeSeconds(big[0].Epoch).LocalDateTime;
                    if (st.FirstSeen == DateTime.MinValue || fs < st.FirstSeen) { st.FirstSeen = fs; }
                    st.BigSeen = Math.Max(st.BigSeen, big.Count);
                    st.IsOld = st.BigSeen >= 10 || (st.FirstSeen != DateTime.MinValue && (DateTime.Now - st.FirstSeen).TotalMinutes >= 15.0);
                    st.LastPct = big[big.Count - 1].Pct;
                    long lastEpoch = big[big.Count - 1].Epoch;
                    bool recent = (nowEpoch - lastEpoch) <= 600;
                    int n = big.Count;
                    double baseline = -1;
                    for (int i = Math.Max(0, n - 6); i < n - 1; i++) { if (big[i].Pct > baseline) { baseline = big[i].Pct; } }
                    st.BaselinePct = baseline;
                    int consecutiveBig = 0;
                    for (int i = n - 1; i >= 0 && big[i].Total >= BigBodyTokens; i--) { consecutiveBig++; }

                    // 显示修正：中断/探测后，原会话如果其实没被中断、还在继续正常请求，
                    // 只要触发后连续 3 次大请求命中率 ≥94%，自动复核为正常并解除中断/测试状态（不再永久卡在“已中断/暂停”）。
                    if (st.Phase == "interrupted" || st.Phase == "probing")
                    {
                        int tailStable = 0;
                        double lastStablePct = -1;
                        for (int i = n - 1; i >= 0; i--)
                        {
                            if (big[i].Epoch <= st.TriggerEpoch) { break; }
                            if (big[i].Pct >= StablePct) { tailStable++; lastStablePct = big[i].Pct; }
                            else { break; }
                        }
                        if (tailStable >= 3)
                        {
                            st.Phase = "normal";
                            st.Reason = "";
                            st.InterruptUnverified = false;
                            st.StatusText = "正常（原会话中断/探测后命中率已回稳）";
                            st.LastActionText = (st.LastActionText ?? "") + " ｜ 自动复核：其后连续 " + tailStable.ToString(CultureInfo.InvariantCulture) + " 次 ≥94%（最近 " + lastStablePct.ToString("N1", CultureInfo.InvariantCulture) + "%），已解除中断/探测状态";
                            Log("风控自动解除：" + st.AppLabel + " / " + st.Label + " — 中断/探测后原会话仍连续 " + tailStable.ToString(CultureInfo.InvariantCulture) + " 次 ≥94%（最近 " + lastStablePct.ToString("N1", CultureInfo.InvariantCulture) + "%），判定会话已恢复正常");
                            Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」原会话仍正常请求，已自动解除中断/探测状态");
                            continue;
                        }
                    }

                    if (!recent)
                    {
                        if (st.Phase == "normal") { st.StatusText = "正常（最近 10 分钟无新请求）"; }
                        continue;
                    }
                    if (st.Phase == "normal")
                    {
                        bool drop = baseline >= 94.0 && (baseline - st.LastPct) >= RapidDropPoints;
                        bool low = st.LastPct < 88.0 && n >= 2;
                        bool bodyBurst = !st.IsOld && consecutiveBig >= 3;
                        if (bodyBurst)
                        {
                            st.EpisodeOld = false;
                            st.TriggerPct = st.LastPct;
                            st.TriggerEpoch = lastEpoch;
                            st.AfterTrigger = 0;
                            st.Reason = "新会话连续 " + consecutiveBig + " 次大额请求体（≥" + (BigBodyTokens / 1000) + "K）";
                            st.Phase = "interrupted";
                            st.StatusText = AutoActionEnabled ? "已中断（大额请求体）" : "需中断：连续大额请求体";
                            Log("触发风控：" + st.AppLabel + " / " + st.Label + " — " + st.Reason);
                            Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」" + st.Reason);
                            if (AutoActionEnabled) { actions.Add(MakeAction("interrupt", key, st.Reason, false)); }
                        }
                        else if (drop || low)
                        {
                            st.EpisodeOld = st.IsOld;
                            st.TriggerPct = st.LastPct;
                            st.TriggerEpoch = lastEpoch;
                            st.AfterTrigger = 0;
                            st.Reason = drop
                                ? ("缓存命中率短时间急降：" + baseline.ToString("N1", CultureInfo.InvariantCulture) + "% → " + st.LastPct.ToString("N1", CultureInfo.InvariantCulture) + "%")
                                : ("缓存命中率偏低：" + st.LastPct.ToString("N1", CultureInfo.InvariantCulture) + "%");
                            st.Phase = "watch";
                            st.StatusText = "风控观察中（" + (st.IsOld ? "老会话 3/5 次" : "新会话 5/10 次") + "）";
                            Log("进入风控观察：" + st.AppLabel + " / " + st.Label + "（" + (st.IsOld ? "老会话" : "新会话") + "）— " + st.Reason);
                            Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」" + st.Reason + "，进入风控观察");
                        }
                    }
                    else if (st.Phase == "watch")
                    {
                        int after = 0;
                        double lastAfterPct = -1;
                        double prevPct = -1;
                        bool rising = false;
                        for (int i = 0; i < n; i++)
                        {
                            if (big[i].Epoch > st.TriggerEpoch)
                            {
                                after++;
                                lastAfterPct = big[i].Pct;
                                if (prevPct >= 0) { rising = big[i].Pct > prevPct; }
                                prevPct = big[i].Pct;
                            }
                        }
                        st.AfterTrigger = after;
                        if (after > 0)
                        {
                            if (lastAfterPct >= StablePct)
                            {
                                Log("风控解除：" + st.AppLabel + " / " + st.Label + " 已回到 " + lastAfterPct.ToString("N1", CultureInfo.InvariantCulture) + "% 并企稳，移出风控");
                                Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」缓存命中率回稳，已移出风控");
                                st.Phase = "normal";
                                st.Reason = "";
                                st.InterruptUnverified = false;
                                st.StatusText = "正常（风控期间已企稳）";
                                continue;
                            }
                            int firstWindow = st.EpisodeOld ? 3 : 5;
                            int maxWindow = st.EpisodeOld ? 5 : 10;
                            bool enough = after >= maxWindow || (after >= firstWindow && !rising);
                            if (enough)
                            {
                                st.Reason = "风控 " + after + " 次内未止跌企稳（当前 " + lastAfterPct.ToString("N1", CultureInfo.InvariantCulture) + "%）";
                                Log("风控升级：" + st.AppLabel + " / " + st.Label + " — " + st.Reason + " → 执行中断");
                                st.Phase = "interrupted";
                                st.StatusText = AutoActionEnabled ? "已中断（缓存未企稳）" : "需中断：缓存未企稳";
                                Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」" + st.Reason + "，触发中断");
                                if (AutoActionEnabled) { actions.Add(MakeAction("interrupt", key, st.Reason, st.EpisodeOld)); }
                            }
                            else
                            {
                                st.StatusText = "风控观察中（" + after + "/" + maxWindow + " 次，当前 " + lastAfterPct.ToString("N1", CultureInfo.InvariantCulture) + "%" + (rising ? "，回升中" : "") + "）";
                            }
                        }
                    }
                }


                // 探测中状态：寻找新会话的稳定测试结果
                foreach (RiskSessionInfo st in new List<RiskSessionInfo>(States.Values))
                {
                    if (st.Phase != "probing") { continue; }
                    List<RiskRowInfo> cand = new List<RiskRowInfo>();
                    foreach (RiskRowInfo ri in all)
                    {
                        if (ri.AppKey != st.AppType) { continue; }
                        if (ri.Epoch < st.ProbeStartEpoch) { continue; }
                        if (ri.SessionId == st.SessionId) { continue; }
                        if (st.ProbeSessionId.Length > 0 && !string.Equals(ri.SessionId, st.ProbeSessionId, StringComparison.OrdinalIgnoreCase)) { continue; }
                        if (!ri.Big) { continue; }
                        cand.Add(ri);
                    }
                    cand.Sort(delegate(RiskRowInfo a, RiskRowInfo b) { return a.Epoch.CompareTo(b.Epoch); });
                    if (st.ProbeSessionId.Length == 0 && cand.Count > 0)
                    {
                        st.ProbeSessionId = cand[0].SessionId;
                        Log("已识别风控新测试会话：" + st.AppLabel + " / " + st.ProbeSessionId);
                    }
                    st.ProbeResponses = cand.Count;
                    int tailStable = 0;
                    for (int i = cand.Count - 1; i >= 0; i--) { if (cand[i].Pct >= StablePct) { tailStable++; } else { break; } }
                    st.ProbeStable = tailStable;
                    if (tailStable >= 3)
                    {
                        st.StatusText = "3 次稳定测试通过 → 正在恢复原会话";
                        Log("新会话 3 次稳定测试通过（" + st.AppLabel + "，测试会话 " + st.ProbeSessionId + "，最新 " + cand[cand.Count - 1].Pct.ToString("N1", CultureInfo.InvariantCulture) + "%）→ 恢复原会话继续工作：" + st.Label);
                        Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」新会话 3 次稳定，正在恢复原会话继续工作");
                        st.Phase = "resume_pending";
                        actions.Add(MakeAction("resume", st.Key, "3 次稳定测试通过，恢复原会话继续工作", false));
                        continue;
                    }
                    if (st.ProbeResponses >= st.ProbeSent && st.ProbeSent < MaxProbeAttempts)
                    {
                        long lastSent = new DateTimeOffset(DateTime.SpecifyKind(st.ProbeLastSentUtc, DateTimeKind.Utc)).ToUnixTimeSeconds();
                        if ((nowEpoch - lastSent) >= 4)
                        {
                            st.ProbeSent++;
                            st.ProbeLastSentUtc = DateTime.UtcNow;
                            st.StatusText = "新会话稳定测试中（第 " + st.ProbeSent + "/" + MaxProbeAttempts + " 次，连续稳定 " + tailStable + "/3）";
                            actions.Add(MakeAction("prompt", st.Key, "新会话稳定测试第 " + st.ProbeSent + " 次", false));
                        }
                    }
                    else if (st.ProbeSent >= MaxProbeAttempts && st.ProbeResponses >= st.ProbeSent && tailStable < 3)
                    {
                        st.Phase = "resume_pending";
                        st.StatusText = "新会话 " + MaxProbeAttempts + " 次测试仍未稳定，需人工处理";
                        Log("风控测试未通过：" + st.AppLabel + " / " + st.Label + " 新会话 " + MaxProbeAttempts + " 次仍未达到 94% 稳定");
                        Notify(st.AppLabel + "「" + RiskUtil.ShortText(st.Label, 24) + "」新会话测试未达稳定，需人工处理");
                    }
                }
                // 事件风控优先级最高：覆盖普通风控阶段并撤销自动动作；未确认期间绝不自动中断/测试/继续。
                ApplyEventHoldsLocked(actions);
            }

            if (Environment.GetEnvironmentVariable("OCG_RISK_TEST_NO_ACTION") == "1") { return; }
            foreach (RiskAction a in actions) { RunAction(a); }
            TrimCaches();
        }

        private static RiskAction MakeAction(string type, string key, string reason, bool startProbe)
        {
            RiskAction a = new RiskAction();
            a.Type = type;
            a.Key = key;
            a.Reason = reason;
            a.StartProbe = startProbe;
            a.Manual = false;
            return a;
        }

        private static RiskAction MakeManualAction(string type, string key, string reason, bool startProbe)
        {
            RiskAction a = MakeAction(type, key, reason, startProbe);
            a.Manual = true;
            return a;
        }

        private static void RunAction(RiskAction a)
        {
            try
            {
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    RiskAction act = (RiskAction)state;
                    RiskSessionInfo st;
                    string appType = "", sid = "", label = "", probeSid = "";
                    lock (Sync)
                    {
                        if (!States.TryGetValue(act.Key, out st)) { return; }
                        appType = st.AppType; sid = st.SessionId; label = st.AppLabel + " / " + st.Label;
                        probeSid = st.ProbeSessionId;
                        if (!act.Manual && st.Phase == "event_pending")
                        {
                            Log("事件风控待确认，已阻止程序自动执行 " + act.Type + "：" + label + "（必须由使用者在事件警告确认知悉；手动操作仅限本人点击）");
                            return;
                        }
                    }
                    if (act.Type == "interrupt")
                    {
                        string res = RiskActionService.InterruptSession(appType, sid);
                        lock (Sync)
                        {
                            if (States.TryGetValue(act.Key, out st))
                            {
                                bool sent = res.StartsWith("OK:") || res.StartsWith("SENT:");
                                bool unverified = res.StartsWith("SENT:");
                                st.LastActionUtc = DateTime.UtcNow;
                                st.InterruptUnverified = unverified;
                                st.LastActionText = "中断：" + (unverified ? res.Substring(5) : res);
                                if (sent)
                                {
                                    st.StatusText = unverified ? "中断已发送（未确认是否真停止；其后连续 3 次 ≥94% 自动解除）" : "已中断 → 等待处理";
                                }
                                else
                                {
                                    st.StatusText = "中断结果：" + RiskUtil.ShortText(res, 80);
                                }
                                if (act.StartProbe)
                                {
                                    st.Phase = "probing";
                                    st.ProbeStartEpoch = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                                    st.ProbeSent = 1;
                                    st.ProbeLastSentUtc = DateTime.UtcNow;
                                    st.ProbeSessionId = "";
                                    st.ProbeStable = 0;
                                    st.ProbeResponses = 0;
                                    st.StatusText = unverified ? "中断已发送（未确认）→ 新会话稳定测试（第 1 次）" : "已中断 → 新会话稳定测试（第 1 次）";
                                }
                            }
                        }
                        Log("执行中断：" + label + " → " + res);
                        if (act.StartProbe)
                        {
                            string newSid;
                            string r2 = RiskActionService.StartProbe(appType, out newSid);
                            lock (Sync)
                            {
                                if (States.TryGetValue(act.Key, out st))
                                {
                                    if (newSid.Length > 0) { st.ProbeSessionId = newSid; }
                                    st.LastActionUtc = DateTime.UtcNow;
                                    st.LastActionText = "新会话测试：" + r2;
                                    st.StatusText = "新会话稳定测试中（第 1/" + MaxProbeAttempts + " 次）";
                                }
                            }
                            Log("启动新会话稳定测试：" + label + " → " + r2);
                        }
                    }
                    else if (act.Type == "prompt")
                    {
                        string res = RiskActionService.SendPrompt(appType, probeSid, RiskActionService.ProbePrompt, true);
                        lock (Sync)
                        {
                            if (States.TryGetValue(act.Key, out st))
                            {
                                st.LastActionUtc = DateTime.UtcNow;
                                st.LastActionText = "测试请求：" + res;
                            }
                        }
                        Log("发送新会话稳定测试请求（" + label + (probeSid.Length > 0 ? "，会话 " + probeSid : "") + "）→ " + res);
                    }
                    else if (act.Type == "resume")
                    {
                        string res = RiskActionService.ResumeSession(appType, sid);
                        lock (Sync)
                        {
                            if (States.TryGetValue(act.Key, out st))
                            {
                                st.LastActionUtc = DateTime.UtcNow;
                                st.LastActionText = "恢复继续：" + res;
                                st.Phase = "normal";
                                st.StatusText = "已恢复继续（已发送：继续）";
                                st.Reason = "";
                                st.InterruptUnverified = false;
                            }
                        }
                        Log("恢复原会话继续工作：" + label + " → " + res);
                    }
                    else if (act.Type == "probe")
                    {
                        lock (Sync)
                        {
                            if (States.TryGetValue(act.Key, out st))
                            {
                                st.Phase = "probing";
                                st.ProbeStartEpoch = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                                st.ProbeSent = 1;
                                st.ProbeLastSentUtc = DateTime.UtcNow;
                                st.ProbeSessionId = "";
                                st.ProbeStable = 0;
                                st.ProbeResponses = 0;
                                st.StatusText = "新会话稳定测试中（第 1/" + MaxProbeAttempts + " 次）";
                            }
                        }
                        string newSid;
                        string r2 = RiskActionService.StartProbe(appType, out newSid);
                        lock (Sync)
                        {
                            if (States.TryGetValue(act.Key, out st))
                            {
                                if (newSid.Length > 0) { st.ProbeSessionId = newSid; }
                                st.LastActionUtc = DateTime.UtcNow;
                                st.LastActionText = "新会话测试：" + r2;
                            }
                        }
                        Log("手动启动新会话稳定测试：" + label + " → " + r2);
                    }
                }, a);
            }
            catch { }
        }

        // 事件风控（图片校验 400 等）独立于缓存掉落风控：只记录并挂起，绝不自动中断/测试/继续。
        private static void ApplyEventHoldsLocked(List<RiskAction> actions)
        {
            List<EventRiskHold> holds = EventWarningStore.GetRiskHolds();
            HashSet<string> heldKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EventRiskHold h in holds)
            {
                if (h == null || string.IsNullOrEmpty(h.SessionId)) { continue; }
                string appKey = RiskActionService.NormalizeApp(h.AppType);
                if (appKey != "claude" && appKey != "codex" && appKey != "opencode") { continue; }
                string key = appKey + "|" + h.SessionId;
                heldKeys.Add(key);
                RiskSessionInfo st;
                if (!States.TryGetValue(key, out st))
                {
                    st = new RiskSessionInfo();
                    st.Key = key;
                    st.FirstSeen = (h.Epoch > 0 ? DateTimeOffset.FromUnixTimeSeconds(h.Epoch).LocalDateTime : DateTime.Now);
                    States[key] = st;
                }
                st.AppType = appKey;
                st.AppLabel = h.AppLabel.Length > 0 ? h.AppLabel : Loader.AppLabel(appKey);
                st.SessionId = h.SessionId;
                st.Label = h.SessionLabel.Length > 0 ? h.SessionLabel : h.SessionId;
                st.Model = h.Model;
                st.EventSeriesKey = h.SeriesKey;
                st.EventId = h.EventId;
                st.EventLabel = h.EventLabel;
                if (h.Epoch > 0) { st.LastSeen = DateTimeOffset.FromUnixTimeSeconds(h.Epoch).LocalDateTime; }
                st.Phase = "event_pending";
                st.StatusText = "事件待确认（不自动继续）";
                st.Reason = "事件风控：" + h.EventLabel + "（需在事件警告页确认知悉后才移出）";
                st.LastActionText = "程序未自动中断/测试/继续；等待本人确认或手动操作";
            }
            if (actions != null && heldKeys.Count > 0)
            {
                for (int i = actions.Count - 1; i >= 0; i--)
                {
                    if (heldKeys.Contains(actions[i].Key)) { actions.RemoveAt(i); }
                }
            }
        }

        public static void SyncEventHolds()
        {
            lock (Sync) { ApplyEventHoldsLocked(null); }
        }

        public static void OnEventConfirmed(string seriesKey, string eventLabel)
        {
            bool changed = false;
            lock (Sync)
            {
                foreach (RiskSessionInfo st in States.Values)
                {
                    if (!string.Equals(st.EventSeriesKey, seriesKey, StringComparison.OrdinalIgnoreCase)) { continue; }
                    st.Phase = "event_confirmed";
                    st.StatusText = "已确认知悉（事件移出风控）";
                    st.Reason = "事件已由使用者在事件警告页确认知悉";
                    st.LastActionUtc = DateTime.UtcNow;
                    st.LastActionText = "事件确认：" + eventLabel;
                    changed = true;
                }
            }
            if (changed) { Log("事件风控确认移出：" + eventLabel + "（用户已在事件警告页确认知悉）"); }
        }

        public static bool ManualInterrupt(string key, bool startProbe)
        {
            lock (Sync)
            {
                RiskSessionInfo st;
                if (!States.TryGetValue(key, out st)) { return false; }
                st.Phase = "interrupted";
                st.StatusText = "手动中断中…";
                if (startProbe) { st.EpisodeOld = true; }
            }
            RunAction(MakeManualAction("interrupt", key, "手动中断", startProbe));
            return true;
        }

        public static bool ManualProbe(string key)
        {
            lock (Sync)
            {
                RiskSessionInfo st;
                if (!States.TryGetValue(key, out st)) { return false; }
            }
            RunAction(MakeManualAction("probe", key, "手动新会话测试", false));
            return true;
        }

        public static bool ManualResume(string key)
        {
            lock (Sync)
            {
                RiskSessionInfo st;
                if (!States.TryGetValue(key, out st)) { return false; }
                st.Phase = "resume_pending";
                st.StatusText = "正在恢复继续…";
            }
            RunAction(MakeManualAction("resume", key, "手动恢复继续", false));
            return true;
        }
    }

    // ================= 事件警告 / 事件风控（独立于缓存掉落风控） =================
    internal sealed class EventWarningItem
    {
        public string Id = "";
        public string SeriesKey = "";
        public string OccurrenceKey = "";
        public string EventType = "";
        public string EventLabel = "";
        public string AppType = "";
        public string AppLabel = "";
        public string SessionId = "";
        public string SessionLabel = "";
        public string Model = "";
        public string TimeLocal = "";
        public long Epoch;
        public string Status = "待确认";
        public string ErrorCode = "";
        public string StatusCode = "";
        public string ErrorText = "";
        public string Summary = "";
        public string Guidance = "";
        public bool RiskHold;
        public int OverwriteCount;
        public string DetectedLocal = "";
        public string AcknowledgedLocal = "";
        public string LastOverwriteLocal = "";
        public string OverwriteNote = "";
    }

    internal sealed class EventRiskHold
    {
        public string SeriesKey = "";
        public string EventId = "";
        public string EventLabel = "";
        public string AppType = "";
        public string AppLabel = "";
        public string SessionId = "";
        public string SessionLabel = "";
        public string Model = "";
        public string TimeLocal = "";
        public long Epoch;
    }

    internal sealed class EventFilterOption
    {
        public string Key = "";
        public string Text = "";
        public EventFilterOption(string key, string text) { Key = key; Text = text; }
        public override string ToString() { return Text; }
    }

    internal static class EventWarningStore
    {
        private static readonly object Sync = new object();
        private static bool loaded;
        private static readonly List<EventWarningItem> Items = new List<EventWarningItem>();
        private static readonly Dictionary<string, EventRiskHold> Holds = new Dictionary<string, EventRiskHold>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Deleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static string HistoryDir()
        {
            string d = Path.Combine(Loader.ToolsDir(), "history");
            try { if (!Directory.Exists(d)) { Directory.CreateDirectory(d); } } catch { }
            return d;
        }
        private static string EventsPath() { return Path.Combine(HistoryDir(), "event-warnings.tsv"); }
        private static string HoldsPath() { return Path.Combine(HistoryDir(), "event-risk-holds.tsv"); }
        private static string DeletedPath() { return Path.Combine(HistoryDir(), "event-warnings-deleted.txt"); }

        private static string Esc(string s)
        {
            if (s == null) { return ""; }
            return s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unesc(string s)
        {
            if (string.IsNullOrEmpty(s)) { return ""; }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 't') { sb.Append('\t'); }
                    else if (n == 'r') { sb.Append('\r'); }
                    else if (n == 'n') { sb.Append('\n'); }
                    else if (n == '\\') { sb.Append('\\'); }
                    else { sb.Append('\\'); sb.Append(n); }
                }
                else { sb.Append(ch); }
            }
            return sb.ToString();
        }

        private static string ShortHash(string text)
        {
            uint h = 2166136261u;
            string s = text ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        private static void EnsureLoadedLocked()
        {
            if (loaded) { return; }
            loaded = true;
            try
            {
                string ep = EventsPath();
                if (File.Exists(ep))
                {
                    foreach (string raw in File.ReadAllLines(ep, Encoding.UTF8))
                    {
                        if (string.IsNullOrEmpty(raw)) { continue; }
                        string[] f = raw.Split('\t');
                        if (f.Length < 20) { continue; }
                        EventWarningItem x = new EventWarningItem();
                        x.Id = Unesc(f[0]); x.SeriesKey = Unesc(f[1]); x.OccurrenceKey = Unesc(f[2]);
                        x.EventType = Unesc(f[3]); x.EventLabel = Unesc(f[4]); x.AppType = Unesc(f[5]);
                        x.AppLabel = Unesc(f[6]); x.SessionId = Unesc(f[7]); x.SessionLabel = Unesc(f[8]);
                        x.Model = Unesc(f[9]); x.TimeLocal = Unesc(f[10]);
                        long.TryParse(f[11], out x.Epoch);
                        x.Status = Unesc(f[12]); x.ErrorCode = Unesc(f[13]); x.StatusCode = Unesc(f[14]);
                        x.RiskHold = f[15] == "1";
                        int.TryParse(f[16], out x.OverwriteCount);
                        x.DetectedLocal = Unesc(f[17]); x.AcknowledgedLocal = Unesc(f[18]);
                        x.LastOverwriteLocal = Unesc(f[19]); x.OverwriteNote = f.Length > 20 ? Unesc(f[20]) : "";
                        x.ErrorText = f.Length > 21 ? Unesc(f[21]) : "";
                        x.Summary = f.Length > 22 ? Unesc(f[22]) : "";
                        x.Guidance = f.Length > 23 ? Unesc(f[23]) : "";
                        if (x.Id.Length > 0) { Items.Add(x); }
                    }
                }
                string hp = HoldsPath();
                if (File.Exists(hp))
                {
                    foreach (string raw in File.ReadAllLines(hp, Encoding.UTF8))
                    {
                        if (string.IsNullOrEmpty(raw)) { continue; }
                        string[] f = raw.Split('\t');
                        if (f.Length < 9) { continue; }
                        EventRiskHold h = new EventRiskHold();
                        h.SeriesKey = Unesc(f[0]); h.EventId = Unesc(f[1]); h.EventLabel = Unesc(f[2]);
                        h.AppType = Unesc(f[3]); h.AppLabel = Unesc(f[4]); h.SessionId = Unesc(f[5]);
                        h.SessionLabel = Unesc(f[6]); h.Model = Unesc(f[7]); h.TimeLocal = Unesc(f[8]);
                        if (f.Length > 9) { long.TryParse(f[9], out h.Epoch); }
                        if (h.SeriesKey.Length > 0) { Holds[h.SeriesKey] = h; }
                    }
                }
                string dp = DeletedPath();
                if (File.Exists(dp))
                {
                    foreach (string raw in File.ReadAllLines(dp, Encoding.UTF8))
                    {
                        if (!string.IsNullOrEmpty(raw)) { Deleted.Add(raw.Trim()); }
                    }
                }
            }
            catch { }
        }

        private static void SaveItemsLocked()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (EventWarningItem x in Items)
                {
                    lines.Add(string.Join("\t", new string[] {
                        Esc(x.Id), Esc(x.SeriesKey), Esc(x.OccurrenceKey), Esc(x.EventType), Esc(x.EventLabel),
                        Esc(x.AppType), Esc(x.AppLabel), Esc(x.SessionId), Esc(x.SessionLabel), Esc(x.Model),
                        Esc(x.TimeLocal), x.Epoch.ToString(CultureInfo.InvariantCulture), Esc(x.Status), Esc(x.ErrorCode),
                        Esc(x.StatusCode), x.RiskHold ? "1" : "0", x.OverwriteCount.ToString(CultureInfo.InvariantCulture),
                        Esc(x.DetectedLocal), Esc(x.AcknowledgedLocal), Esc(x.LastOverwriteLocal), Esc(x.OverwriteNote),
                        Esc(x.ErrorText), Esc(x.Summary), Esc(x.Guidance)
                    }));
                }
                File.WriteAllLines(EventsPath(), lines.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static void SaveHoldsLocked()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (EventRiskHold h in Holds.Values)
                {
                    lines.Add(string.Join("\t", new string[] {
                        Esc(h.SeriesKey), Esc(h.EventId), Esc(h.EventLabel), Esc(h.AppType), Esc(h.AppLabel),
                        Esc(h.SessionId), Esc(h.SessionLabel), Esc(h.Model), Esc(h.TimeLocal), h.Epoch.ToString(CultureInfo.InvariantCulture)
                    }));
                }
                File.WriteAllLines(HoldsPath(), lines.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static void SaveDeletedLocked()
        {
            try { File.WriteAllLines(DeletedPath(), new List<string>(Deleted).ToArray(), new UTF8Encoding(false)); }
            catch { }
        }

        public static List<EventWarningItem> GetAll()
        {
            lock (Sync)
            {
                EnsureLoadedLocked();
                List<EventWarningItem> list = new List<EventWarningItem>();
                foreach (EventWarningItem x in Items) { list.Add(CloneItem(x)); }
                list.Sort(delegate(EventWarningItem a, EventWarningItem b)
                {
                    int c = b.Epoch.CompareTo(a.Epoch);
                    if (c != 0) { return c; }
                    return string.CompareOrdinal(b.Id, a.Id);
                });
                return list;
            }
        }

        private static EventWarningItem CloneItem(EventWarningItem x)
        {
            EventWarningItem c = new EventWarningItem();
            c.Id = x.Id; c.SeriesKey = x.SeriesKey; c.OccurrenceKey = x.OccurrenceKey;
            c.EventType = x.EventType; c.EventLabel = x.EventLabel; c.AppType = x.AppType;
            c.AppLabel = x.AppLabel; c.SessionId = x.SessionId; c.SessionLabel = x.SessionLabel;
            c.Model = x.Model; c.TimeLocal = x.TimeLocal; c.Epoch = x.Epoch; c.Status = x.Status;
            c.ErrorCode = x.ErrorCode; c.StatusCode = x.StatusCode; c.ErrorText = x.ErrorText;
            c.Summary = x.Summary; c.Guidance = x.Guidance; c.RiskHold = x.RiskHold;
            c.OverwriteCount = x.OverwriteCount; c.DetectedLocal = x.DetectedLocal;
            c.AcknowledgedLocal = x.AcknowledgedLocal; c.LastOverwriteLocal = x.LastOverwriteLocal;
            c.OverwriteNote = x.OverwriteNote;
            return c;
        }

        public static EventWarningItem GetById(string id)
        {
            lock (Sync)
            {
                EnsureLoadedLocked();
                foreach (EventWarningItem x in Items) { if (x.Id == id) { return CloneItem(x); } }
                return null;
            }
        }

        public static int PendingCount()
        {
            lock (Sync)
            {
                EnsureLoadedLocked();
                int n = 0;
                foreach (EventWarningItem x in Items) { if (x.Status != "已确认") { n++; } }
                return n;
            }
        }

        public static List<EventRiskHold> GetRiskHolds()
        {
            lock (Sync)
            {
                EnsureLoadedLocked();
                List<EventRiskHold> list = new List<EventRiskHold>();
                foreach (EventRiskHold h in Holds.Values)
                {
                    EventRiskHold c = new EventRiskHold();
                    c.SeriesKey = h.SeriesKey; c.EventId = h.EventId; c.EventLabel = h.EventLabel;
                    c.AppType = h.AppType; c.AppLabel = h.AppLabel; c.SessionId = h.SessionId;
                    c.SessionLabel = h.SessionLabel; c.Model = h.Model; c.TimeLocal = h.TimeLocal; c.Epoch = h.Epoch;
                    list.Add(c);
                }
                return list;
            }
        }

        public static bool HasRiskHoldForStateKey(string stateKey)
        {
            lock (Sync)
            {
                EnsureLoadedLocked();
                foreach (EventRiskHold h in Holds.Values)
                {
                    string k = RiskActionService.NormalizeApp(h.AppType) + "|" + h.SessionId;
                    if (string.Equals(k, stateKey, StringComparison.OrdinalIgnoreCase)) { return true; }
                }
                return false;
            }
        }

        public static bool Acknowledge(string id)
        {
            string seriesKey = "", label = "";
            bool ok = false;
            lock (Sync)
            {
                EnsureLoadedLocked();
                foreach (EventWarningItem x in Items)
                {
                    if (x.Id != id) { continue; }
                    if (x.Status == "已确认") { return false; }
                    x.Status = "已确认";
                    x.AcknowledgedLocal = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture);
                    seriesKey = x.SeriesKey;
                    label = x.EventLabel;
                    Holds.Remove(x.SeriesKey);
                    SaveItemsLocked();
                    SaveHoldsLocked();
                    ok = true;
                    break;
                }
            }
            if (ok) { SessionRiskGuard.OnEventConfirmed(seriesKey, label); }
            return ok;
        }

        public static EventWarningItem Delete(string id)
        {
            EventWarningItem removed = null;
            lock (Sync)
            {
                EnsureLoadedLocked();
                for (int i = 0; i < Items.Count; i++)
                {
                    if (Items[i].Id != id) { continue; }
                    removed = CloneItem(Items[i]);
                    if (!string.IsNullOrEmpty(removed.OccurrenceKey)) { Deleted.Add(removed.OccurrenceKey); }
                    Items.RemoveAt(i);
                    SaveItemsLocked();
                    SaveDeletedLocked();
                    break;
                }
            }
            return removed;
        }

        private static bool Classify(ConnRow row, out string type, out string label, out string code, out string summary, out bool riskHold)
        {
            type = ""; label = ""; code = ""; summary = ""; riskHold = false;
            if (row == null || row.Ok) { return false; }
            string err = row.ErrorHead ?? "";
            if (err.Length == 0) { return false; }
            string st = (row.Status ?? "").Trim();
            string low = err.ToLowerInvariant();
            bool image = low.Contains("400101") || low.Contains("image or video data is invalid") || low.Contains("image_url")
                || ((low.Contains("image") || low.Contains("base64")) && (low.Contains("invalid") || low.Contains("check the file")));
            if (image)
            {
                type = "image_invalid_400"; label = "图片校验失败（400101）"; code = "400101"; riskHold = true;
                summary = "上游拒绝了请求中的图片数据（HTTP 400 / 400101）；不是缓存命中率下降，也不是额度耗尽。";
            }
            else if (st == "400" || st == "413" || st == "415" || st == "422")
            {
                type = "upstream_rejected_" + st; label = "上游拒绝请求（HTTP " + st + "）"; code = st; riskHold = true;
                summary = "上游以 HTTP " + st + " 拒绝请求；需按完整错误内容手动调整输入后再试。";
            }
            else if (st == "401" || st == "403")
            {
                type = "auth_error_" + st; label = "密钥/权限错误（HTTP " + st + "）"; code = st; riskHold = false;
                summary = "密钥无效、权限不足或当前工作区/区域设置不允许；请检查密钥权限与工作区设置。";
            }
            else if (st == "429")
            {
                type = "rate_limit_429"; label = "上游限流（HTTP 429）"; code = "429"; riskHold = false;
                summary = "上游限流或出口 IP 被限；建议等待 30~60 秒后再试，频繁出现再检查出口网络。";
            }
            else if (st.StartsWith("5"))
            {
                type = "upstream_5xx"; label = "上游服务异常（HTTP " + st + "）"; code = st; riskHold = false;
                summary = "上游临时故障；可稍后重试，不要连续快速重发。";
            }
            else
            {
                type = "upstream_error_" + (st.Length > 0 ? st : "unknown"); label = "上游请求失败（HTTP " + (st.Length > 0 ? st : "未知") + "）";
                code = st; riskHold = false;
                summary = "请求失败；请查看完整错误内容后手动处理。";
            }
            return true;
        }

        public static string BuildGuidance(string eventType, string eventLabel, string code)
        {
            if (eventType == "image_invalid_400")
            {
                return string.Join("\r\n", new string[] {
                    "【手动处理步骤】",
                    "1. 停止在当前旧会话里反复重试，也不要继续发送同一张图片；旧会话上下文里带着它，重发同一路径通常再次 400。",
                    "2. 新建会话继续工作：只粘贴文字需求、文件路径、结论和待办，不附带原图片。",
                    "3. 若必须发图：先确认本地图片能正常打开；一次只发一张；把 PNG 转成 JPG，或把尺寸缩小到 1600 像素以内后再试；并使用确认支持图片输入的模型/官方控制台。",
                    "4. 需要沿用旧会话上下文时，仅由使用者本人手动复制关键文字到新会话，或由你明确授权 AI 工具操作；本程序绝不会自动发送「继续」、不会自动切换会话、不会自动新建测试会话。",
                    "5. 到「事件警告」页双击本事件查看完整内容；退出详情时会要求确认「已清楚知悉」，确认后状态改为「已确认」，该会话才随已确认状态移出事件风控。",
                    "",
                    "【与缓存异常的区别】",
                    "本事件是上游拒绝请求里的图片数据（HTTP 400 / 400101），不是缓存命中率下降或掉缓存；不要用「立即轮换会话值」当作修复手段，轮换会话值不能修复图片校验。"
                });
            }
            if (eventType.StartsWith("upstream_rejected_"))
            {
                return "【手动处理步骤】\r\n1. 不要在原会话连续重试；先查看完整错误文本，核对报错字段。\r\n2. 精简本次输入（去掉图片/大附件/特殊字符）或缩短上下文后，新建会话重试。\r\n3. 若仍失败，改用官方控制台确认支持当前输入类型的模型与接口。\r\n4. 本事件进入事件风控：程序不会自动继续/测试/切换会话；请双击本记录查看详情，退出时确认已清楚知悉，状态改为已确认后才移出事件风控。";
            }
            if (eventType.StartsWith("auth_error_"))
            {
                return "【手动处理步骤】\r\n1. 打开 OpenCode 控制台检查密钥是否有效、权限是否为 All（完全访问）、是否已被删除。\r\n2. Claude 桌面版请检查当前工作区 Privacy 是否已选 Global。\r\n3. 更换/修正密钥后，重启对应客户端并新建会话验证。\r\n4. 在事件警告页查看详情并确认知悉后，状态改为已确认。";
            }
            if (eventType == "rate_limit_429")
            {
                return "【手动处理步骤】\r\n1. 等待 30~60 秒再试，避免连续快速重发。\r\n2. 若频繁 429，检查出口 IP/代理节点是否被限流。\r\n3. 在事件警告页查看详情并确认知悉后，状态改为已确认。";
            }
            return "【手动处理步骤】\r\n1. 稍等片刻再试；若连续出现，请查看完整错误内容并检查官方服务状态。\r\n2. 保留本事件记录作为排查依据，不要在不了解原因时自动恢复旧会话。\r\n3. 在事件警告页查看详情并确认知悉后，状态改为已确认。";
        }

        public static void ScanSnapshot(Snapshot snap, List<string> notices)
        {
            if (snap == null || snap.Conn == null) { return; }
            bool changed = false;
            lock (Sync)
            {
                EnsureLoadedLocked();
                string now = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture);
                foreach (ConnRow row in snap.Conn)
                {
                    if (row == null || row.Ok) { continue; }
                    string type, label, code, summary; bool riskHold;
                    if (!Classify(row, out type, out label, out code, out summary, out riskHold)) { continue; }
                    string appKey = RiskActionService.NormalizeApp(row.AppType);
                    string appLabel = (row.AppLabel ?? "").Length > 0 ? row.AppLabel : Loader.AppLabel(row.AppType);
                    string sid = row.SessionId ?? "";
                    string slabel = row.Session ?? "";
                    if (slabel.Length == 0) { slabel = sid.Length > 0 ? sid : "未知会话"; }
                    string model = row.ActualModel ?? "";
                    string time = row.Stamp ?? "";
                    long epoch = RiskUtil.ParseLocalEpoch(time);
                    string status = (row.Status ?? "").Trim();
                    string err = row.ErrorHead ?? "";
                    string seriesKey = occKeySeries(appKey, sid, type, model, status);
                    string occKey = seriesKey + "|" + time + "|" + ShortHash(err);
                    if (Deleted.Contains(occKey)) { continue; }
                    EventWarningItem existing = null;
                    foreach (EventWarningItem x in Items) { if (string.Equals(x.SeriesKey, seriesKey, StringComparison.OrdinalIgnoreCase)) { existing = x; break; } }
                    bool isNew = false, overwritten = false;
                    if (existing == null)
                    {
                        existing = new EventWarningItem();
                        existing.Id = "EV-" + ShortHash(occKey);
                        existing.SeriesKey = seriesKey;
                        existing.OccurrenceKey = occKey;
                        existing.EventType = type; existing.EventLabel = label;
                        existing.AppType = appKey; existing.AppLabel = appLabel;
                        existing.SessionId = sid; existing.SessionLabel = slabel; existing.Model = model;
                        existing.TimeLocal = time; existing.Epoch = epoch; existing.Status = "待确认";
                        existing.ErrorCode = code; existing.StatusCode = status; existing.ErrorText = err;
                        existing.Summary = summary; existing.Guidance = BuildGuidance(type, label, code);
                        existing.RiskHold = riskHold; existing.DetectedLocal = now;
                        Items.Add(existing);
                        isNew = true; changed = true;
                    }
                    else if (existing.OccurrenceKey == occKey)
                    {
                        // 同一事件重复扫描，不重复创建，也不改写记录内容。
                    }
                    else if (existing.Status == "待确认")
                    {
                        // 待确认记录必须由使用者确认后才能被后续事件覆写；此处保留原记录不动。
                    }
                    else
                    {
                        existing.OccurrenceKey = occKey;
                        existing.EventType = type; existing.EventLabel = label;
                        existing.AppLabel = appLabel; existing.SessionLabel = slabel; existing.Model = model;
                        existing.TimeLocal = time; existing.Epoch = epoch; existing.Status = "待确认";
                        existing.ErrorCode = code; existing.StatusCode = status; existing.ErrorText = err;
                        existing.Summary = summary; existing.Guidance = BuildGuidance(type, label, code);
                        existing.RiskHold = riskHold; existing.AcknowledgedLocal = "";
                        existing.OverwriteCount++;
                        existing.LastOverwriteLocal = now;
                        existing.OverwriteNote = "程序自动覆写：上一条已确认记录被新发生的同类事件覆写，状态重置为待确认";
                        overwritten = true; changed = true;
                    }
                    if ((isNew || overwritten || existing.Status != "已确认") && existing.RiskHold)
                    {
                        if (!Holds.ContainsKey(existing.SeriesKey))
                        {
                            EventRiskHold h = new EventRiskHold();
                            h.SeriesKey = existing.SeriesKey; h.EventId = existing.Id; h.EventLabel = existing.EventLabel;
                            h.AppType = existing.AppType; h.AppLabel = existing.AppLabel; h.SessionId = existing.SessionId;
                            h.SessionLabel = existing.SessionLabel; h.Model = existing.Model; h.TimeLocal = existing.TimeLocal; h.Epoch = existing.Epoch;
                            Holds[existing.SeriesKey] = h;
                            changed = true;
                        }
                    }
                    if (notices != null && (isNew || overwritten))
                    {
                        notices.Add((isNew ? "新事件警告" : "事件自动覆写") + "：" + label + "｜" + appLabel + "｜" + RiskUtil.ShortText(slabel, 24) + "（待确认，请到「事件警告」页查看）");
                    }
                }
                if (changed) { SaveItemsLocked(); SaveHoldsLocked(); }
            }
        }

        private static string occKeySeries(string appKey, string sid, string type, string model, string status)
        {
            return string.Join("|", new string[] { appKey, sid, type, model, (status.Length > 0 ? status : "unknown") });
        }
    }

    // ================= 防内存泄漏门禁 =================
    internal static class MemoryGate
    {
        public const long SoftBytes = 512L * 1024L * 1024L;
        public const long HardBytes = 800L * 1024L * 1024L;
        public static long LastWorkingSet = 0;
        public static long LastPrivate = 0;
        public static int TrimCount = 0;
        public static string LastNote = "尚未采样";
        private static DateTime LastSampleUtc = DateTime.MinValue;

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        public static void Sample(bool force)
        {
            try
            {
                if (!force && (DateTime.UtcNow - LastSampleUtc).TotalSeconds < 30) { return; }
                LastSampleUtc = DateTime.UtcNow;
                using (Process p = Process.GetCurrentProcess())
                {
                    p.Refresh();
                    LastWorkingSet = p.WorkingSet64;
                    LastPrivate = p.PrivateMemorySize64;
                }
                if (LastWorkingSet > SoftBytes)
                {
                    TrimCount++;
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    try { SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1)); } catch { }
                    SessionRiskGuard.TrimCaches();
                    LastNote = "超过软阈值 " + (SoftBytes / 1048576) + "MB，已执行 GC + 工作集收缩（第 " + TrimCount + " 次）";
                    try
                    {
                        string dir = Path.Combine(Loader.ToolsDir(), "history");
                        if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                        File.AppendAllText(Path.Combine(dir, "memory-gate.log"),
                            DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss") + "  " + LastNote + "；当前 " + (LastWorkingSet / 1048576) + "MB" + Environment.NewLine, Encoding.UTF8);
                    }
                    catch { }
                }
                else
                {
                    LastNote = "正常（软阈值 " + (SoftBytes / 1048576) + "MB / 硬阈值 " + (HardBytes / 1048576) + "MB）";
                }
            }
            catch { }
        }

        public static string DoctorState(out string detail)
        {
            Sample(true);
            long wsMb = LastWorkingSet / 1048576;
            long softMb = SoftBytes / 1048576;
            long hardMb = HardBytes / 1048576;
            detail = "当前工作集 " + wsMb + "MB（私有 " + (LastPrivate / 1048576) + "MB）；门禁软阈值 " + softMb + "MB / 硬阈值 " + hardMb + "MB；已触发收缩 " + TrimCount + " 次；状态：" + LastNote;
            if (LastWorkingSet > HardBytes) { return "WARN"; }
            return "OK";
        }
    }

    // 新手引导统一文案：主界面页签和 4 步向导共用，避免两处说明不一致。
    internal static class GuideTexts
    {
        public static string[] KeyLines()
        {
            return new string[] {
                "【一、API 密钥填写与创建（第一次用先看这里）】",
                "  1. 填写位置：主界面 →「环境自检」页 → 第一行「API 密钥（oc_sk_，推理 / 额度 通用）」输入框 → 粘贴密钥 → 点「一键监测（保存密钥并开始）」或「保存设置」。",
                "  2. 如何创建密钥：点本页「打开 OpenCode 控制台创建密钥」→ 登录 OpenCode → API Keys / 密钥 → 新建密钥 → 权限必须选「All / 完全访问（全部权限）」，不要只选推理权限。",
                "  3. 平台只在创建成功时显示一次明文密钥，关闭页面后无法再查看；请立即复制并保存到密码管理器。OpenCode Go 新账号使用 oc_sk_ 统一密钥（推理 / 额度 / 官方用量同一把）；旧式 sk- 不再支持。",
                ""
            };
        }

        public static string[] UseLines()
        {
            return new string[] {
                "【二、首次使用与一键监测】",
                "  1. 安装时选择安装文件夹后，程序文件、5 个助手脚本与匹配当前 Windows 架构的 Python 3.8.10 运行环境会释放到所选目录；启动程序后，首次运行会自动切到「新手引导」页。",
                "  2. 程序会自动识别：系统架构、安装目录 5 个助手脚本是否齐全、内置 runtime\\python38-x64 或 runtime\\python38-x86 是否存在且可运行；其次查找 PATH、py 启动器和常见 Python 安装目录。",
                "  3. 到「环境自检」第一行粘贴 API 密钥 → 点「一键监测（保存密钥并开始）」：程序会自动验证密钥与额度接口 → 保存设置 → 开启 60 秒自动刷新 → 开启缓存异常弹窗 → 开启会话风控监测 → 切到「额度」页并拉取最新数据。",
                "  4. 「环境自检」页会显示 Python 运行环境、系统架构、助手脚本自动适配结果（5/5）和每个客户端检测结果；若提示缺少脚本或 runtime，请修复安装，不要只复制一个 exe。",
                "  5. 运行前提：Windows 7 SP1 / 10 / 11；.NET Framework 4.x（Win10/11 自带，Win7 建议装 4.8 并启用 TLS 1.2）；Python 3.8.10 运行环境已随程序释放，无需另装 Python。",
                "  6. 本程序不自动开机启动；需要持续监测时保持程序运行：点 X 会隐藏到右下角托盘继续监测，右键托盘图标 →「退出程序」才会真正退出，双击托盘图标或再次运行 exe 可恢复窗口（单实例）。",
                ""
            };
        }

        public static string[] FeatureLines()
        {
            return new string[] {
                "【三、程序全部功能、优点与使用边界】",
                "  · 额度：5 小时 / 每周 / 每月已用百分比、剩余百分比、重置时间（本机时间）；官方全部时间 token 与请求数；套餐窗口 token、前三模型消耗、剩余可用 token 推算；60 秒自动刷新。优点：打开即见套餐进度；边界：百分比和计费最终以 OpenCode 官方控制台为准，剩余推算只是估算，不承诺额度。",
                "  · 实际调用 / 按小时分布 / 缓存命中：按应用·模型汇总本机请求次数、成功/失败、输入/输出 token；小时分布；5/10/15/20 条大请求和近 60 分钟缓存命中率。边界：依赖本机 CC Switch / Codex / OpenCode 桌面记录；没有记录时需导入控制台日志或官方用量，不能凭空显示。",
                "  · 窗口余量 / Token 曲线：识别 1M 上下文模型、窗口占用和越线预警，解析被上游拒绝的超窗请求；红/绿输入输出柱 + 缓存命中率复合曲线。边界：模型窗口按内置目录和已识别模型判断，未知模型不猜；曲线只是历史统计，不改变模型行为。",
                "  · 来源与留档 / 控制台日志 / 官方用量：显示程序来源、二创记录与 CSV 留档；可导入 OpenCode 网页导出的 JSON/CSV 作为上游请求基线；可用 API 密钥拉取官方用量导出并按天/模型展示。边界：API 密钥不能读取浏览器私有的网页请求日志（会 401/403），需要网页登录后手工导出再导入。",
                "  · 环境自检：路径探测、CC Switch / Claude 配置检测、Python 运行环境与助手脚本自动适配、一键监测；可一键给 Claude 写入 870K 自动压缩阈值、给 Codex 写 870K 根级阈值、一键轮换 Claude 会话值、诊断修复网关。轮换支持状态：Claude 支持轮换；Codex 暂未设置；OpenCode 不支持轮换。边界：只修改明确列出的配置文件；非 1M 或未知上下文模型不写入；Codex 会话值不自动改（只改 Claude 第三方配置）；写入前会备份，生效需完全退出并重启对应客户端。",
                "  · 会话风控：监测缓存命中率急降/偏低、连续大额请求体（新会话 5/10 次、老会话 3/5 次；新会话连续 3 次 ≥500K 请求体直接中断），以及独立的事件风控（见下）。Codex 支持程度：监测与触发判定支持；自动中断只是向 Codex/ChatGPT 窗口发送 Esc 按键，不能按会话 ID 精准定位、无法确认该会话是否真的停止（界面显示「中断已发送（未确认）」）；自动新会话测试/恢复继续走 Codex CLI，桌面版实时会话不保证生效。中断/探测后原会话若仍继续请求且连续 3 次命中率 ≥94%，程序自动复核并恢复「正常」。边界：自动执行仅在开启时对「掉缓存风控」生效；需要对应客户端在运行且可调用；事件风控绝不自动执行。",
                "  · 事件警告（就在本页右边）：记录上游失败事件、显示会话、筛选查看、确认知悉、手动删除和覆盖规则，详见第六节。边界：只能记录和提示，不能替上游修复图片/参数/权限错误。",
                "  · 其他：单实例、托盘常驻、防内存泄漏门禁（超阈值自动 GC/收缩）、无开机自启动、安装器登记卸载项。",
                "  · 总体使用边界：本程序是桌面端数据查看、环境自检与风险提示工具，不代理、不修改模型请求内容，不绕过套餐/限额，不保证第三方接口始终可用；所有账号、订阅和最终计费以 OpenCode 官方为准。",
                ""
            };
        }

        public static string[] PopupLines()
        {
            return new string[] {
                "【四、弹窗按钮的含义：立即轮换 vs 我知道了 vs 确认知悉】",
                "  · 「立即轮换会话值」：按应用区分——Claude：支持轮换（程序可修改 Claude 桌面版第三方配置的 x-opencode-session，旧文件自动备份为 .bak-sessfix-时间，并同步 .opencode-session-id；完全退出并重启 Claude 桌面版后生效；不会删除账号、密钥或套餐）。Codex：暂未设置（本程序不执行 Codex 轮换，不修改 Codex 配置）。OpenCode 桌面版 / OpenCode 控制台：不支持轮换（本程序未提供 OpenCode 轮换）。缓存命中异常弹窗会按触发应用显示对应轮换状态：只有 Claude 显示可点击的「立即轮换会话值」，Codex / OpenCode 不提供可点击的轮换按钮。该按钮只针对缓存路由，不修复图片 400、429、403、额度耗尽。",
                "  · 「确认（我知道了）」（缓存命中异常弹窗）：只把本次常驻告警窗收起；本页检测行继续标红；恢复正常前不会重复弹窗；不代表已修复，也不修改任何配置。若为 Claude，可按弹窗建议点「立即轮换会话值」并重启 Claude 桌面版；Codex 暂未设置；OpenCode 不支持轮换。处理后再回来检测看命中率是否回到 50% 以上（正常 95%+）。",
                "  · 「我知道了」（模型切换警告弹窗）：只确认已看到“从 1M 模型切到非 1M 模型”的提醒并关闭窗口；不拦截输入、不改模型、不写配置；请自行决定切回 1M 模型或留意当前模型上下文上限。",
                "  · 「确认已清楚知悉」（事件警告详情退出时）：只有点「是」才会把事件状态从待确认改为已确认，并把该会话从事件风控移出；点「否」保持待确认并留在详情页。",
                ""
            };
        }

        public static string[] Image400Lines()
        {
            return new string[] {
                "【五、图片校验失败 400 的手动引导（重点）】",
                "  · 现象：会话发消息后上游中断，网页控制台请求列表显示 HTTP 400，错误为 [400101] The image or video data is invalid. Please check the file, URL, or base64 encoding.；Codex 本地显示为 server_error/失败。程序「最近 10 次请求连通性」现在会正确显示失败 400（修复前旧版助手脚本会把无状态码的 server_error 默认回退显示成 500）。",
                "  · 原因：上游拒绝了请求里的图片数据；本机图片文件本身可能并未损坏。即使模型元数据标称支持图片，OpenCode Go 的接口/网关仍可能因格式、尺寸、base64 或 Responses 兼容链路校验失败而返回 400101。这是事件风控，不是缓存命中率下降/掉缓存，也不是额度耗尽。",
                "  · 手动解决步骤：",
                "      1) 立刻停止在原旧会话重试；旧上下文里带着该图片，继续重发通常会再次 400。",
                "      2) 新建一个会话继续工作：只复制文字需求、文件路径、结论和待办，不附带原图片。",
                "      3) 如果必须发图：先确认图片能正常打开；一次只发一张；把 PNG 转成 JPG 或把宽高缩到 1600 像素以内再试；并确认所用模型/官方控制台入口明确支持图片输入。",
                "      4) 若必须沿用旧会话内容：只能由使用者本人手动打开旧会话、复制关键文字到新会话；或由使用者明确授权 AI 工具去操作。程序本身绝不允许自动发送「继续」、自动切换会话或自动新建测试会话来恢复。",
                "      5) 到「事件警告」页找到这条 400 事件，双击查看完整内容；退出详情时在弹窗里确认「已清楚知悉」，状态变为「已确认」后才随已确认状态移出事件风控。",
                "      6) 不要用「立即轮换会话值」当解决方法：轮换会话值只处理掉缓存路由问题，不能修复图片校验 400。",
                ""
            };
        }

        public static string[] EventRiskLines()
        {
            return new string[] {
                "【六、事件警告页与事件风控（与掉缓存风控不是同一类）】",
                "  · 位置：就在「新手引导」页签右边的「事件警告」页签。",
                "  · 显示内容：发生时间（本机）、状态、事件类型、AI 工具、会话名称、会话 ID、模型、HTTP 状态和摘要；完整查看时显示原始错误文本、摘要、手动处理指引和状态流转。",
                "  · 筛选：页面上方有「选择事件」「AI工具」「会话」「时间」（全部时间 / 最近 1 小时 / 24 小时 / 7 天 / 30 天）四个下拉框，可组合筛选。",
                "  · 状态规则：每次新事件记录初始都是「待确认」。待确认记录必须由使用者点击确认后才能被后续事件覆写（程序不会自动覆盖待确认记录）；已确认记录可以被程序自动覆写：同类事件再次发生时，程序会覆写原记录并把状态重新置为「待确认」、重新进入事件风控。事件也可以手动删除；手动删除未确认事件只移除记录，不解除事件风控。",
                "  · 确认流程：选中一条事件 → 点「查看完整事件（确认知悉）」或双击该行 → 阅读详情 → 关闭/退出时弹出确认框「请确认已清楚知悉」→ 点「是」后状态改为「已确认」并移出事件风控；点「否」保持待确认并留在详情页。",
                "  · 事件风控范围：图片校验失败 400/400101、同类上游硬拒绝 400/413/415/422 等。它们不能看成掉缓存异常，不要当同类处理。",
                "  · 事件风控行为：程序只记录、托盘告警、在「会话风控」里显示「事件待确认」，绝不自动中断、绝不自动发新会话稳定测试、绝不自动发送「继续」恢复工作。因为这类事件涉及使用者在不知情时把旧会话接到新会话继续工作的风险，只能由使用者本人手动操作，或使用者明确授权 AI 工具操作。只有用户在事件记录中确认知悉后，状态变为「已确认」，才会随已确认状态移出事件风控。",
                "  · 掉缓存风控行为（对照）：只针对缓存命中率急降/偏低/连续大额请求体；开启自动执行时可按既有规则尝试中断异常会话 → 新会话 3 次稳定测试 → 连续 3 次 ≥94% 稳定后尝试回原会话发「继续」。Codex 的自动中断仅向 Codex/ChatGPT 窗口发送 Esc（未确认中断），恢复继续走 Codex CLI；若原会话实际未被中断、后续仍正常请求，连续 3 次 ≥94% 会自动复核解除中断状态。两类风控分开计数、分开显示、分开处置；事件风控永远不会触发自动「继续」。",
                ""
            };
        }

        public static string[] TailLines()
        {
            return new string[] {
                "【七、常驻与退出】",
                "  · 最小化会留在任务栏；点右上角 X 会隐藏到右下角托盘继续监测；右键托盘图标 →「退出程序」才真正退出并停止监测；双击托盘图标恢复主窗口。",
                "  · 本程序没有开机自启动，不占开机速度；需要时手动打开即可。",
                "  · 首次运行（没有配置）会自动切到本页；以后可随时点「新手引导」页签或「打开 4 步向导窗口」重新查看。",
                "  · 本程序数据保存在程序目录的 opencode-go-usage.config.json 与 history 目录。"
            };
        }

        public static string[] MainLines()
        {
            List<string> all = new List<string>();
            all.AddRange(KeyLines()); all.AddRange(UseLines());
            all.AddRange(FeatureLines()); all.AddRange(PopupLines()); all.AddRange(Image400Lines());
            all.AddRange(EventRiskLines()); all.AddRange(TailLines());
            return all.ToArray();
        }

        public static string MainText() { return string.Join("\r\n", MainLines()); }

        public static string[] WizardTitles()
        {
            return new string[] {
                "API 密钥填写与创建",
                "首次使用与一键监测",
                "全部功能、边界与弹窗按钮",
                "图片 400 手动引导与事件警告/事件风控"
            };
        }

        public static string WizardStep(int step)
        {
            List<string> all = new List<string>();
            if (step == 0) { all.AddRange(KeyLines()); }
            else if (step == 1) { all.AddRange(UseLines()); }
            else if (step == 2) { all.AddRange(FeatureLines()); all.AddRange(PopupLines()); }
            else { all.AddRange(Image400Lines()); all.AddRange(EventRiskLines()); all.AddRange(TailLines()); }
            return string.Join("\r\n", all.ToArray());
        }
    }

    internal sealed class OnboardingForm : Form
    {
        public bool GoToKeyEntry = false;
        private int step = 0;
        private const int StepCount = 4;
        private Label lblStep;
        private Label lblTitle;
        private TextBox txtBody;
        private Button btnPrev;
        private Button btnNext;
        private Button btnClose;
        private Button btnConsole;
        private Button btnGoKey;

        public OnboardingForm()
        {
            Text = "OpenCode Go 额度查询 - 新手引导";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(860, 600);
            BackColor = Color.White;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9.5F);

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = 86;
            head.BackColor = Color.FromArgb(11, 61, 46);
            lblStep = new Label();
            lblStep.ForeColor = Color.FromArgb(200, 230, 220);
            lblStep.AutoSize = true;
            lblStep.Location = new Point(22, 12);
            head.Controls.Add(lblStep);
            lblTitle = new Label();
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(20, 34);
            head.Controls.Add(lblTitle);
            Controls.Add(head);
            txtBody = new TextBox();
            txtBody.Multiline = true;
            txtBody.ReadOnly = true;
            txtBody.ScrollBars = ScrollBars.Both;
            txtBody.WordWrap = false;
            txtBody.BorderStyle = BorderStyle.None;
            txtBody.BackColor = Color.White;
            txtBody.ForeColor = Color.FromArgb(17, 17, 17);
            txtBody.Font = new Font("Microsoft YaHei UI", 10.5F);
            txtBody.Location = new Point(26, 104);
            txtBody.Size = new Size(808, 408);
            Controls.Add(txtBody);

            btnConsole = new Button();
            btnConsole.Text = "打开 OpenCode 控制台创建密钥";
            btnConsole.Size = new Size(260, 34);
            btnConsole.BackColor = Color.FromArgb(238, 243, 240);
            btnConsole.ForeColor = Color.FromArgb(11, 61, 46);
            btnConsole.FlatStyle = FlatStyle.Flat;
            btnConsole.Location = new Point(26, 540);
            btnConsole.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("https://opencode.ai/console") { UseShellExecute = true }); } catch { }
            };
            Controls.Add(btnConsole);

            btnGoKey = new Button();
            btnGoKey.Text = "带我去填写 API 密钥";
            btnGoKey.Size = new Size(200, 34);
            btnGoKey.BackColor = Color.FromArgb(11, 61, 46);
            btnGoKey.ForeColor = Color.White;
            btnGoKey.FlatStyle = FlatStyle.Flat;
            btnGoKey.Location = new Point(26, 540);
            btnGoKey.Click += delegate
            {
                GoToKeyEntry = true;
                Loader.SaveConfigValue("onboardingDone", "1");
                Close();
            };
            Controls.Add(btnGoKey);
            btnPrev = new Button();
            btnPrev.Text = "上一步";
            btnPrev.Size = new Size(90, 34);
            btnPrev.Location = new Point(548, 540);
            btnPrev.Click += delegate { if (step > 0) { step--; ShowStep(); } };
            Controls.Add(btnPrev);

            btnNext = new Button();
            btnNext.Text = "下一步";
            btnNext.Size = new Size(110, 34);
            btnNext.BackColor = Color.FromArgb(11, 61, 46);
            btnNext.ForeColor = Color.White;
            btnNext.FlatStyle = FlatStyle.Flat;
            btnNext.Location = new Point(648, 540);
            btnNext.Click += delegate
            {
                if (step < StepCount - 1) { step++; ShowStep(); }
                else { Loader.SaveConfigValue("onboardingDone", "1"); Close(); }
            };
            Controls.Add(btnNext);

            btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Size = new Size(80, 34);
            btnClose.Location = new Point(764, 540);
            btnClose.Click += delegate { Loader.SaveConfigValue("onboardingDone", "1"); Close(); };
            Controls.Add(btnClose);

            ShowStep();
        }

        private void ShowStep()
        {
            string[] titles = GuideTexts.WizardTitles();
            lblStep.Text = "第 " + (step + 1) + " 步 / 共 " + StepCount + " 步";
            lblTitle.Text = titles[step];
            btnConsole.Visible = step == 0;
            btnGoKey.Visible = step == 1;
            btnPrev.Visible = step > 0;
            btnNext.Text = step == StepCount - 1 ? "完成" : "下一步";

            txtBody.Text = GuideTexts.WizardStep(step);
            try { txtBody.Select(0, 0); btnNext.Focus(); } catch { }
        }
    }


    internal sealed class EventDetailForm : Form
    {
        private readonly EventWarningItem item;
        private bool closingConfirmed;
        public bool ConfirmedNow;

        public EventDetailForm(EventWarningItem it)
        {
            item = it;
            ConfirmedNow = false;
            Text = "事件警告详情 - " + (item == null ? "" : item.EventLabel);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(940, 690);
            BackColor = Color.White;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9.5F);

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = 70;
            head.BackColor = Color.FromArgb(11, 61, 46);
            Label t = new Label();
            t.Text = "事件警告详情｜" + (item == null ? "" : item.EventLabel);
            t.ForeColor = Color.White;
            t.Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold);
            t.AutoSize = true;
            t.Location = new Point(18, 10);
            head.Controls.Add(t);
            Label st = new Label();
            st.Text = item == null ? "" : (item.Status == "已确认" ? "状态：已确认（已移出事件风控）" : "状态：待确认（尚未确认知悉，事件风控保持中）");
            st.ForeColor = Color.FromArgb(255, 225, 160);
            st.AutoSize = true;
            st.Location = new Point(20, 42);
            head.Controls.Add(st);
            Controls.Add(head);

            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(17, 17, 17);
            box.Font = new Font("Microsoft YaHei UI", 10F);
            box.Location = new Point(22, 86);
            box.Size = new Size(896, 544);
            box.Text = BuildDetailText(item);
            Controls.Add(box);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 50;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.BackColor = Color.FromArgb(250, 250, 250);
            bar.Padding = new Padding(10, 8, 10, 8);
            Button btnClose = new Button();
            btnClose.Text = item != null && item.Status == "已确认" ? "关闭" : "退出（退出时会要求确认已清楚知悉）";
            btnClose.Size = new Size(300, 32);
            btnClose.BackColor = Color.FromArgb(11, 61, 46);
            btnClose.ForeColor = Color.White;
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Click += delegate { Close(); };
            bar.Controls.Add(btnClose);
            Button btnCopy = new Button();
            btnCopy.Text = "复制全部内容";
            btnCopy.Size = new Size(130, 32);
            btnCopy.Click += delegate { try { Clipboard.SetText(box.Text); } catch { } };
            bar.Controls.Add(btnCopy);
            Controls.Add(bar);

            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (closingConfirmed || item == null || item.Status == "已确认") { return; }
                string msg = "请确认：你是否已清楚知悉本次事件？\r\n\r\n" +
                    "· 选择「是」：状态改为「已确认」，并将该会话随已确认状态从事件风控移出；\r\n" +
                    "· 选择「否」：保持「待确认」，继续留在本详情页查看。\r\n\r\n" +
                    "提示：事件风控不会自动继续、测试或切换会话；确认知悉只是解除该事件风控状态，不会替你去操作原会话。";
                DialogResult dr = MessageBox.Show(this, msg, "确认已清楚知悉", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) { e.Cancel = true; return; }
                closingConfirmed = true;
                if (EventWarningStore.Acknowledge(item.Id))
                {
                    item.Status = "已确认";
                    ConfirmedNow = true;
                }
            };
        }

        private static string BuildDetailText(EventWarningItem x)
        {
            if (x == null) { return ""; }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【事件状态】" + x.Status + (x.Status == "已确认" ? "（已确认知悉；该会话已随已确认状态移出事件风控）" : "（待确认；必须查看并在退出时确认已清楚知悉后，才改为已确认并移出事件风控）"));
            sb.AppendLine("【事件类型】" + x.EventLabel + "（" + x.EventType + "）");
            sb.AppendLine("【AI 工具】" + x.AppLabel + "（" + x.AppType + "）");
            sb.AppendLine("【会话名称】" + x.SessionLabel);
            sb.AppendLine("【会话 ID】" + x.SessionId);
            sb.AppendLine("【模型】" + x.Model);
            sb.AppendLine("【发生时间（本机）】" + x.TimeLocal);
            sb.AppendLine("【HTTP 状态】" + x.StatusCode + "　【错误代码】" + x.ErrorCode);
            sb.AppendLine("【风险归类】" + (x.RiskHold ? "事件风控（独立于掉缓存风控；程序绝不自动中断/测试/继续，只能由使用者本人手动操作或明确授权 AI 工具操作）" : "事件警告（普通告警；不自动执行任何恢复动作）"));
            sb.AppendLine("【首次检测（本机）】" + x.DetectedLocal + "　【确认时间（本机）】" + (x.AcknowledgedLocal.Length > 0 ? x.AcknowledgedLocal : "尚未确认"));
            sb.AppendLine("【覆写次数】" + x.OverwriteCount.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                (x.LastOverwriteLocal.Length > 0 ? "　【最近覆写（本机）】" + x.LastOverwriteLocal : ""));
            if (x.OverwriteNote.Length > 0) { sb.AppendLine("【覆写说明】" + x.OverwriteNote); }
            sb.AppendLine();
            sb.AppendLine("【摘要】" + x.Summary);
            sb.AppendLine();
            sb.AppendLine("【原始错误 / 完整内容】");
            sb.AppendLine(x.ErrorText);
            sb.AppendLine();
            sb.AppendLine("【手动处理指引】");
            sb.AppendLine(x.Guidance);
            sb.AppendLine();
            sb.AppendLine("【状态流转规则】");
            sb.AppendLine("· 每次新事件记录初始为「待确认」；待确认记录不能被程序自动覆写，必须先由使用者确认。");
            sb.AppendLine("· 已确认记录可以被程序自动覆写：若同类事件再次发生，会覆写原记录并重新显示「待确认」，重新进入事件风控。");
            sb.AppendLine("· 事件可手动删除；删除未确认事件只移除记录，不解除事件风控。只有本详情的确认操作才会把状态改为「已确认」并移出事件风控。");
            return sb.ToString();
        }
    }

    internal sealed class MainForm : Form
    {
        private static readonly Color DeepGreen = Color.FromArgb(11, 61, 46);
        private static readonly Color Amber = Color.FromArgb(240, 169, 59);
        private static readonly Color TierGreen = Color.FromArgb(0, 255, 128);
        private static readonly Color TierYellow = Color.FromArgb(255, 238, 0);
        private static readonly Color TierOrange = Color.FromArgb(255, 145, 0);
        private static readonly Color TierRed = Color.FromArgb(255, 40, 70);
        private static readonly Color TierIdle = Color.FromArgb(140, 148, 160);
        private static readonly Color DarkCell = Color.FromArgb(14, 16, 20);
        private static readonly Color DarkCellAlt = Color.FromArgb(22, 25, 31);
        private static readonly Color DarkText = Color.FromArgb(230, 234, 240);
        private static readonly Color DarkSelect = Color.FromArgb(48, 62, 76);
        private static readonly Color DarkLine = Color.FromArgb(58, 63, 72);

        // 促销日期唯一来源：环境自检页「促销结束(本机)」（= 保守口径，UTC 零点 = 北京 08:00）
        private const string PromoEndDefault = "2026-09-27 08:00:00";

        private static DateTime PromoSafeUtcValue
        {
            get
            {
                string text = Loader.ConfigValue("promoEnd");
                DateTime parsed;
                if (!string.IsNullOrEmpty(text)
                    && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                {
                    return DateTime.SpecifyKind(parsed, DateTimeKind.Local).ToUniversalTime();
                }
                DateTime fallback;
                DateTime.TryParse(PromoEndDefault, CultureInfo.InvariantCulture, DateTimeStyles.None, out fallback);
                return DateTime.SpecifyKind(fallback, DateTimeKind.Local).ToUniversalTime();
            }
        }

        private static DateTime PromoSafeUtc { get { return PromoSafeUtcValue; } }
        private static DateTime PromoEndUtc { get { return PromoSafeUtcValue.AddDays(1).AddSeconds(-1); } }
        private static DateTime PromoRemindUtc { get { return PromoSafeUtcValue.AddDays(-7); } }
        private static string PromoSafeBeijingText { get { return "北京时间 " + PromoSafeUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss"); } }
        private static string PromoEndBeijingText { get { return "北京时间 " + PromoEndUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss"); } }
        private static string PromoRemindBeijingText { get { return "北京时间 " + PromoRemindUtc.ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss"); } }

        // DeepSeek 系列（V4.1 Flash / V4 Pro / V4 Flash / V4 Flash Vision Exp）长期有效的峰谷定价时段
        private const string PeakStaticText =
            "DeepSeek 峰谷定价（长期显示）：Peak 段＝周一至周五 01:00–04:00、06:00–10:00 UTC（北京时间 09:00–12:00、14:00–18:00）单价 ×2；其余时段含周末全天为 Off-Peak。";
        private const long ContextWindow = 1048576;
        private const long WindowSoftLimit = 870000;
        private const long WindowThreshold = 880000;
        private const long WindowCompactBuffer = 33000;
        private const long WindowCompactPoint = WindowThreshold - WindowCompactBuffer;
        private const long WindowOccWarn = 900000;
        private const long WindowSafe64 = ContextWindow - 64000;
        private const long WindowSafe128 = ContextWindow - 131072;
        private const long WindowDeltaWarn = 70000;

        private NumericUpDown numDays;
        private TextBox txtExpected;
        private CheckBox chkCsv;
        private Button btnRefresh;
        private Label lblStatus;
        private Label lblStamp;
        private Label lblKey;
        private TabControl tabs;
        private ProgressBar[] bars = new ProgressBar[3];
        private Label[] barTexts = new Label[3];
        private Label[] barResets = new Label[3];
        private Label[] barTokens = new Label[3];
        private Label[] lblTop3 = new Label[3];
        private Label lblQuotaHead;
        private Label lblQuotaWarn;
        private Label lblTop3Head;
        private Label lblTop3Note;
        private Label lblLeftHead;
        private Label lblLeft;
        private Label lblLeftCap;
        private Label lblLeftNote;
        private Label lblCacheRate;
        private Label lblZeroMiss;
        private Label lblRate429;
        private Label lblCacheAlertText;
        private DataGridView gridCalls;
        private TextBox txtSummary;
        private HourlyBarsView txtHourly;
        private Label lblSrcApp;
        private Label lblSrcFolder;
        private Label lblSrcTag;
        private Label lblSrcHistory;
        private Label lblSrcExe;
        private Label lblSrcExeTime;
        private Label lblSrcApi;
        private Label lblSrcDb;
        private Label lblSrcCsv;
        private Label lblSrcCsvInfo;
        private Label lblSrcDep;
        private Label lblSrcVersion;
        private ToolStripStatusLabel statusSource;
        private Button btnFixTop;
        private TokenCompositeChart chartTokens;
        private Label lblChartPoint;
        private Label lblChartHint;
        private Dictionary<string, long> chartIn = new Dictionary<string, long>();
        private Dictionary<string, long> chartOut = new Dictionary<string, long>();
        private Dictionary<string, long> chartCr = new Dictionary<string, long>();
        private long cacheCapLinear;
        private long cacheCapNormal = -1;
        private ComboBox cboChartMode;
        private ComboBox cboChartDays;
        private ComboBox cboHourlyDays;
        private bool daysComboSync;
        private Button btnChartResetZoom;
        private int chartZoomIndex = -1;
        private bool rateAxisZoom = false;
        private string chartLastClickKey = null;
        private List<string> chartKeys = new List<string>();
        private DataGridView gridCache;
        private ComboBox cboCacheMode;
        private TextBox txtCacheSummary;
        private Label lblCacheHead;
        private DataGridView gridWindows;
        private Label lblWindowAlert;
        private DataGridView gridRejects;
        private TextBox txtWindowSummary;
        private Label lblWindowHead;
        private ComboBox cboWindowReserve;
        private Button btnConsoleOpen;
        private Button btnConsoleImport;
        private DataGridView gridConsoleLogs;
        private Label lblConsoleStatus;
        private TextBox txtConsoleNote;
        private ComboBox cboCallsApp;
        private ComboBox cboCacheApp;
        private bool callsAppFilling;
        private bool cacheAppFilling;
        private ComboBox cboOfficialRange;
        private ComboBox cboOfficialScope;
        private TextBox txtOfficialKey;
        private TextBox txtOfficialAccount;
        private Button btnOfficialFetch;
        private Button btnOfficialConsole;
        private Label lblOfficialStatus;
        private Label lblOfficialHead;
        private DataGridView gridOfficial;
        private DataGridView gridOfficialDays;
        private TextBox txtOfficialSummary;
        private Label lblReqEst;
        private TextBox txtPromoEnd;
        private TextBox txtPromoMult;
        private TextBox txtBaseUsd;
        private Label lblBaseUsd;
        private TextBox txtPromoModels;
        private TextBox txtServiceKey;
        private TextBox txtClaudeLevel;
        private CheckBox chkAuto;
        private NumericUpDown numAutoSec;
        private CheckBox chkCachePopup;
        private ComboBox cboAccount;
        private Button btnAccountApply;
        private Button btnAccountSave;
        private Button btnAccountDelete;
        private Label lblAccountInfo;
        private readonly List<string[]> accountList = new List<string[]>();   // {id, 标签, apiKey, serviceKey, endpoint}
        private string accountCurrentId = "";
        private string accountPendingLabel = "";
        private System.Windows.Forms.Timer autoTimer;
        private Button btnDaysReset;
        private bool manualDays;
        private int subscriptionDays;
        private bool autoSuppressErrors;
        private Label lblDaysHint;
        private Label lblOfficialAll;
        private bool quotaViewAll = false;
        private LinkLabel lnkQuotaCur;
        private LinkLabel lnkQuotaAll;
        private Label lblAutoState;
        private Label lblPeak;
        private FlowLayoutPanel promoQuotaBox;
        private RowStyle promoQuotaRow;
        private bool daysFilling;
        private int lastQueryDays = -1;
        private bool daysRequeryDone;
        // 后台取数队列：同一时间只跑一个 Gather；期间用户再改天数/配置只更新请求号，旧结果作废并立即按最新请求重取
        private readonly object refreshGate = new object();
        private int refreshRequestId = 0;
        private int refreshReqDays = 1;
        private string refreshReqExpected = "";
        private bool refreshReqWriteCsv = false;
        private bool refreshReqSilent = false;
        private bool refreshLoopRunning = false;
        private ComboBox cboWindowApp;
        private ComboBox cboWindowSort;
        private Label lblWindowCaption;
        private bool windowAppFilling;
        private Label lblPromo;
        private Label lblPromoSafe;
        private Label lblPromoOptim;
        private Label lblPromoDetail;
        private Label lblPromoBanner;
        private DataGridView gridConn;
        private Label lblConnSummary;
        private Button btnDoctorRun;
        private Button btnOneClick;
        private bool oneClickRunning;
        private Button btnWrite870;
        private Button btnWrite870Codex;
        private Button btnRotateSession;
        private List<string> CacheRowsEcho = new List<string>();
        private readonly Dictionary<string, double> cacheBaseline = new Dictionary<string, double>();
        private NotifyIcon trayIcon;
        private Form cacheAlertForm;
        private bool cacheAnomalyNotified;
        private string modelWarnLastClaude = "";
        private bool modelWarnLastClaude1M;
        private string modelWarnLastClaudeLabel = "";
        private long modelWarnLastClaudeCtx;
        private readonly Dictionary<string, string> modelWarnLastOc = new Dictionary<string, string>();
        private readonly Dictionary<string, string> modelWarnLastCodex = new Dictionary<string, string>();
        private Form modelWarnForm;
        private CheckBox chkRiskMonitor;
        private CheckBox chkRiskAuto;
        private Label lblRiskStatus;
        private DataGridView gridRisk;
        private TextBox txtRiskLog;
        private Button btnRiskNow;
        private Button btnRiskInterrupt;
        private Button btnRiskProbe;
        private Button btnRiskResume;
        private Button btnRiskClear;
        private readonly List<string> riskRowKeys = new List<string>();
        private string riskSelectedKey = "";
        private bool riskGridUpdating;
        private DataGridView gridEventWarnings;
        private ComboBox cboEventType;
        private ComboBox cboEventApp;
        private ComboBox cboEventSession;
        private ComboBox cboEventTime;
        private Label lblEventSummary;
        private Button btnEventView;
        private Button btnEventDelete;
        private Button btnEventRefresh;
        private TextBox txtEventNote;
        private readonly List<EventWarningItem> eventViewItems = new List<EventWarningItem>();
        private string eventSelectedId = "";
        private bool eventGridUpdating;
        private bool eventFilterFilling;
        private System.Windows.Forms.Timer sysTimer;
        private bool onboardingShown;
        private bool reallyExit;
        private bool trayHintShown;
        private Button btnDoctorFix;
        private Button btnCfgSave;
        private Button btnCfgReset;
        private DataGridView gridDoctor;
        private Label lblDoctorSummary;
        private List<string[]> doctorLastRows = new List<string[]>();
        private string doctorProbeNote = null;      // 后台预取的“官方用量探测”结果，避免在 UI 线程联网
        private string doctorProbeLabel = null;
        private bool doctorProbeValid = false;
        private bool doctorRunning = false;         // 自检是否正在后台运行（防重入）
        private double lastRefreshSeconds = -1;     // 上一次取数耗时（秒）
        private static int probeTimeoutMs = 60000;  // 联网探测超时（自动复核时临时降到 20000）

        private DateTime pendingRestartCheck = DateTime.MinValue;   // 修完等 Claude 重启后自动再检测
   // 上一次自检结果（供自动修复用）
        private Label lblCfgSaved;
        private TextBox txtDoctorAdvice;
        private TextBox txtCfgKey;
        private TextBox txtCfgDb;
        private TextBox txtCfgEndpoint;
        private Button btnPromoAck;
        private Panel promoPanel;
        private RowStyle promoRow;
        private TableLayoutPanel rootLayout;
        private System.Windows.Forms.Timer promoTimer;
        private bool promoAckCached;
        private static readonly bool PromoDisabled = true;
        private int promoTicks;
        private Snapshot lastSnap;
        private TableLayoutPanel quotaGrid;
        private string lastText = "";

        public MainForm()
        {
            BuildUi();
            Load += delegate { RefreshData(); };
        }

        private void BuildUi()
        {
            string exePath = Application.ExecutablePath;
            DateTime updated = File.GetLastWriteTime(exePath);

            Text = string.Format("OpenCode Go 额度查询 - 程序来源：{0} - 最近更新：{1:yyyy.MM.dd HH:mm:ss}", exePath, updated);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.White;
            ClientSize = new Size(1440, 800);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(1040, 640);
            StartPosition = FormStartPosition.CenterScreen;

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 5;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 132F));
            promoRow = new RowStyle(SizeType.Absolute, 0F);
            root.RowStyles.Add(promoRow);
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            rootLayout = root;

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildToolbar(), 0, 1);
            root.Controls.Add(BuildPromoBanner(), 0, 2);

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(16, 6);
            tabs.TabPages.Add(BuildQuotaTab());
            tabs.TabPages.Add(BuildCallsTab());
            tabs.TabPages.Add(BuildHourlyTab());
            tabs.TabPages.Add(BuildCacheTab());
            tabs.TabPages.Add(BuildWindowTab());
            tabs.TabPages.Add(BuildTokenTab());
            tabs.TabPages.Add(BuildSourceTab());
            tabs.TabPages.Add(BuildConsoleTab());
            tabs.TabPages.Add(BuildOfficialTab());
            tabs.TabPages.Add(BuildDoctorTab());
            tabs.TabPages.Add(BuildRiskTab());
            tabs.TabPages.Add(BuildOnboardingTab());
            tabs.TabPages.Add(BuildEventWarningsTab());
            foreach (TabPage page in tabs.TabPages)
            {
                page.BackColor = Color.White;
            }
            root.Controls.Add(tabs, 0, 3);

            var strip = new StatusStrip();
            strip.Dock = DockStyle.Fill;
            strip.SizingGrip = false;
            statusSource = new ToolStripStatusLabel();
            statusSource.Spring = true;
            statusSource.TextAlign = ContentAlignment.MiddleLeft;
            statusSource.Text = SourceLine();
            strip.Items.Add(statusSource);
            root.Controls.Add(strip, 0, 4);

            Controls.Add(root);

            promoTimer = new System.Windows.Forms.Timer();
            promoTimer.Interval = 1000;
            promoTimer.Tick += delegate { UpdatePromoState(); UpdatePeakState(); };
            promoTimer.Start();

            autoTimer = new System.Windows.Forms.Timer();
            autoTimer.Interval = Math.Max(15, (int)numAutoSec.Value) * 1000;
            autoTimer.Tick += delegate { AutoRefreshTick(); };
            if (chkAuto != null && chkAuto.Checked) { autoTimer.Start(); }
            if (chkAuto != null) { chkAuto.CheckedChanged += delegate { UpdateAutoState(""); }; }
            if (numAutoSec != null) { numAutoSec.ValueChanged += delegate { UpdateAutoState(""); }; }
            UpdateAutoState("");
            UpdatePromoState();
            UpdatePeakState();

            sysTimer = new System.Windows.Forms.Timer();
            sysTimer.Interval = 15000;
            sysTimer.Tick += delegate
            {
                try
                {
                    MemoryGate.Sample(false);
                    RenderRiskView();
                    if (lastSnap != null && SessionRiskGuard.NeedsRefresh() && btnRefresh != null && btnRefresh.Enabled)
                    {
                        RefreshData(true);
                    }
                }
                catch { }
            };
            sysTimer.Start();
            MemoryGate.Sample(true);
            Shown += delegate { MaybeShowOnboarding(); };
            try { EnsureTrayIcon(); } catch { }
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (reallyExit) { try { if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); } } catch { } return; }
                e.Cancel = true;
                Hide();
                if (!trayHintShown)
                {
                    trayHintShown = true;
                    try
                    {
                        EnsureTrayIcon();
                        trayIcon.ShowBalloonTip(4000, "OpenCode Go 额度查询", "程序已隐藏到右下角托盘区继续监测；右键托盘图标可选择退出。", ToolTipIcon.Info);
                    }
                    catch { }
                }
            };
        }

        private void RestoreFromTray()
        {
            try
            {
                Show();
                ShowInTaskbar = true;
                WindowState = FormWindowState.Normal;
                Activate();
                BringToFront();
            }
            catch { }
        }

        private Control BuildPromoBanner()
        {
            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 2;
            layout.RowCount = 1;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100F));
            layout.BackColor = Color.FromArgb(255, 244, 214);
            layout.Visible = false;

            lblPromoBanner = new Label();
            lblPromoBanner.Dock = DockStyle.Fill;
            lblPromoBanner.TextAlign = ContentAlignment.MiddleLeft;
            lblPromoBanner.ForeColor = Color.FromArgb(122, 62, 0);
            lblPromoBanner.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            lblPromoBanner.Padding = new Padding(8, 0, 8, 0);
            lblPromoBanner.AutoEllipsis = true;
            lblPromoBanner.Text = "";
            layout.Controls.Add(lblPromoBanner, 0, 0);

            btnPromoAck = new Button();
            btnPromoAck.Text = "知道了";
            btnPromoAck.Dock = DockStyle.Fill;
            btnPromoAck.FlatStyle = FlatStyle.Flat;
            btnPromoAck.BackColor = Amber;
            btnPromoAck.ForeColor = Color.FromArgb(17, 17, 17);
            btnPromoAck.Margin = new Padding(4, 3, 8, 3);
            btnPromoAck.Click += delegate { AcknowledgePromo(); };
            layout.Controls.Add(btnPromoAck, 1, 0);

            promoPanel = layout;
            return layout;
        }

        private static string PromoAckPath()
        {
            return Path.Combine(Loader.ToolsDir(), "history", "promo-4x-ack.txt");
        }

        private static string FormatLeft(DateTime targetUtc, DateTime nowUtc)
        {
            TimeSpan left = targetUtc - nowUtc;
            if (left.TotalSeconds <= 0) { return "已结束"; }
            return string.Format("{0} 天 {1:00}:{2:00}:{3:00}",
                (int)left.TotalDays, left.Hours, left.Minutes, left.Seconds);
        }

        private static Color LeftColor(TimeSpan left)
        {
            if (left.TotalSeconds <= 0) { return Color.DimGray; }
            if (left.TotalHours <= 12.0) { return Color.Firebrick; }
            if (left.TotalHours <= 48.0) { return Color.DarkGoldenrod; }
            return DeepGreen;
        }

        private void UpdatePromoState()
        {
            // DeepSeek V4.1 Flash 的 4x 额度已由官方转为常驻 $60（2026-09-27）：
            // 顶部促销提醒条与额度页促销倒计时整块停用，不再占位。
            if (PromoDisabled)
            {
                if (promoPanel != null) { promoPanel.Visible = false; }
                if (promoRow != null) { promoRow.Height = 0F; }
                if (promoQuotaBox != null) { promoQuotaBox.Visible = false; }
                if (promoQuotaRow != null) { promoQuotaRow.Height = 0F; }
                return;
            }
            DateTime nowUtc = DateTime.UtcNow;
            TimeSpan leftSafe = PromoSafeUtc - nowUtc;
            TimeSpan leftEnd = PromoEndUtc - nowUtc;

            if (lblPromo != null)
            {
                lblPromo.Text = "DeepSeek V4.1 Flash 4x 促销倒计时（按秒刷新）";
                lblPromo.ForeColor = leftEnd.TotalSeconds <= 0 ? Color.DimGray : DeepGreen;
            }

            if (lblPromoSafe != null)
            {
                lblPromoSafe.Text = "保守口径 · " + PromoSafeBeijingText + "：剩余 " + FormatLeft(PromoSafeUtc, nowUtc);
                lblPromoSafe.ForeColor = LeftColor(leftSafe);
            }

            if (lblPromoOptim != null)
            {
                lblPromoOptim.Text = "乐观口径 · " + PromoEndBeijingText + "：剩余 " + FormatLeft(PromoEndUtc, nowUtc);
                lblPromoOptim.ForeColor = LeftColor(leftEnd);
            }

            if (lblPromoDetail != null)
            {
                lblPromoDetail.Text = string.Format("口径说明：官方按 UTC 计，{0} 全天结束后失效（乐观口径）；若按该日 UTC 零点即失效，则为保守口径。两种口径都在上方按秒倒计时。促销结束后该模型额度倍数预计恢复为 1x。促销结束日期可在「环境自检」页改（当前默认 {1}）。",
                    PromoEndUtc.ToString("yyyy-MM-dd"), PromoEndDefault);
            }

            // 促销倒计时结束后，整块促销文案自动从界面消失（额度页不再占位）
            bool promoOver = leftEnd.TotalSeconds <= 0;
            if (promoQuotaBox != null)
            {
                if (promoQuotaBox.Visible == promoOver)
                {
                    promoQuotaBox.Visible = !promoOver;
                    if (promoQuotaRow != null) { promoQuotaRow.Height = promoOver ? 0F : 134F; }
                }
            }

            if (promoPanel == null) { return; }

            promoTicks++;
            if (promoTicks % 30 == 1) { promoAckCached = File.Exists(PromoAckPath()); }

            bool show = nowUtc >= PromoRemindUtc
                && nowUtc <= PromoEndUtc
                && !promoAckCached;
            promoPanel.Visible = show;
            if (promoRow != null) { promoRow.Height = show ? 30F : 0F; }
            if (rootLayout != null) { rootLayout.PerformLayout(); }

            if (show && lblPromoBanner != null)
            {
                if (leftSafe.TotalSeconds > 0)
                {
                    lblPromoBanner.Text = string.Format(
                        "4x 促销提醒：保守口径（{0}）剩余 {1}；乐观口径（{2}）剩余 {3}。需要跑完请尽快安排。",
                        PromoSafeBeijingText, FormatLeft(PromoSafeUtc, nowUtc), PromoEndBeijingText, FormatLeft(PromoEndUtc, nowUtc));
                }
                else if (leftEnd.TotalSeconds > 0)
                {
                    lblPromoBanner.Text = string.Format(
                        "4x 促销提醒：保守口径（{0}）已到点；乐观口径（{1}）剩余 {2}，请抓紧安排。",
                        PromoSafeBeijingText, PromoEndBeijingText, FormatLeft(PromoEndUtc, nowUtc));
                }
                else
                {
                    lblPromoBanner.Text = "4x 促销提醒：该促销已结束（" + PromoEndUtc.ToString("yyyy-MM-dd") + " UTC）。额度倍数预计已恢复 1x，可在“额度”页观察上涨速度确认。";
                }
            }
        }

        private void AcknowledgePromo()
        {
            try
            {
                string dir = Path.Combine(Loader.ToolsDir(), "history");
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                File.WriteAllText(PromoAckPath(),
                    "促销提醒已确认：DeepSeek V4.1 Flash 4x（UTC 2026-09-20 结束）" + "\r\n"
                    + "确认时间（本机）：" + DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss") + "\r\n",
                    new UTF8Encoding(true));
            }
            catch
            {
            }
            if (promoPanel != null) { promoPanel.Visible = false; }
            if (promoRow != null) { promoRow.Height = 0F; }
            if (rootLayout != null) { rootLayout.PerformLayout(); }
        }

        private string SourceLine()
        {
            return string.Format("来源标记：Codex开发　|　来源文件夹：{0}　|　所属应用程序：opencode-go-usage　|　二创三创记录：脱敏复刻版（2026.12.27 首版；2026.12.29 更新）", Loader.ToolsDir());
        }

        private Control BuildHeader()
        {
            var panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.BackColor = DeepGreen;

            var title = new Label();
            title.Text = "  OpenCode Go 额度查询";
            title.ForeColor = Color.White;
            title.Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(6, 10);
            panel.Controls.Add(title);

            var tag = new Label();
            tag.Text = "Windows 桌面程序　开发来源：Codex开发  ";
            tag.ForeColor = Amber;
            tag.Font = new Font("Microsoft YaHei UI", 9F);
            tag.AutoSize = true;
            tag.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            tag.Location = new Point(panel.Width - tag.Width, 16);
            panel.Resize += delegate { tag.Location = new Point(Math.Max(320, panel.Width - tag.Width - 10), 16); };
            panel.Controls.Add(tag);

            return panel;
        }

        private Control BuildToolbar()
        {
            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            layout.Padding = new Padding(8, 3, 8, 3);

            var flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.WrapContents = false;
            flow.Padding = new Padding(0, 4, 0, 0);

            lblDaysHint = new Label();
            lblDaysHint.Text = "统计区间：等待额度接口返回订阅周期（先点刷新查询）";
            lblDaysHint.AutoSize = true;
            lblDaysHint.ForeColor = Color.DimGray;
            lblDaysHint.Margin = new Padding(0, 8, 14, 0);
            flow.Controls.Add(lblDaysHint);

            var lblDays = new Label();
            lblDays.Text = "统计天数";
            lblDays.AutoSize = true;
            lblDays.Margin = new Padding(0, 8, 4, 0);
            flow.Controls.Add(lblDays);

            numDays = new NumericUpDown();
            numDays.Minimum = 1;
            numDays.Maximum = 90;
            numDays.Value = 1;
            numDays.Width = 60;
            numDays.Margin = new Padding(0, 5, 4, 0);
            numDays.ValueChanged += delegate { OnDaysChanged(); };
            flow.Controls.Add(numDays);

            btnDaysReset = new Button();
            btnDaysReset.Text = "回到订阅初始日";
            btnDaysReset.AutoSize = false;
            btnDaysReset.Size = new Size(132, 26);
            btnDaysReset.Margin = new Padding(0, 5, 14, 0);
            btnDaysReset.FlatStyle = FlatStyle.Flat;
            btnDaysReset.FlatAppearance.BorderSize = 1;
            btnDaysReset.FlatAppearance.BorderColor = DeepGreen;
            btnDaysReset.BackColor = Color.FromArgb(238, 243, 240);
            btnDaysReset.ForeColor = DeepGreen;
            btnDaysReset.UseVisualStyleBackColor = false;
            btnDaysReset.Click += delegate { ResetDaysToSubscription(); };
            flow.Controls.Add(btnDaysReset);

            var lblExpected = new Label();
            lblExpected.Text = "Claude 期望模型";
            lblExpected.AutoSize = true;
            lblExpected.Margin = new Padding(0, 8, 4, 0);
            flow.Controls.Add(lblExpected);

            txtExpected = new TextBox();
            txtExpected.Text = Loader.ExpectedDefault;
            txtExpected.Width = 190;
            txtExpected.Margin = new Padding(0, 5, 14, 0);
            flow.Controls.Add(txtExpected);

            chkCsv = new CheckBox();
            chkCsv.Text = "写入 CSV 留档";
            chkCsv.Checked = true;
            chkCsv.AutoSize = true;
            chkCsv.Margin = new Padding(0, 8, 14, 0);
            flow.Controls.Add(chkCsv);

            btnRefresh = new Button();
            btnRefresh.Text = "刷新查询";
            btnRefresh.Width = 110;
            btnRefresh.Height = 32;
            btnRefresh.BackColor = DeepGreen;
            btnRefresh.ForeColor = Color.White;
            btnRefresh.FlatStyle = FlatStyle.Flat;
            btnRefresh.Margin = new Padding(0, 4, 14, 0);
            btnRefresh.Click += delegate { RefreshData(); };
            flow.Controls.Add(btnRefresh);

            btnFixTop = new Button();
            btnFixTop.Text = "诊断 / 修复 Claude 网关（含区域）";
            btnFixTop.AutoSize = false;
            btnFixTop.Size = new Size(392, 32);
            btnFixTop.BackColor = Amber;
            btnFixTop.ForeColor = Color.FromArgb(17, 17, 17);
            btnFixTop.FlatStyle = FlatStyle.Flat;
            btnFixTop.FlatAppearance.BorderSize = 2;
            btnFixTop.FlatAppearance.BorderColor = Color.FromArgb(17, 17, 17);
            btnFixTop.Margin = new Padding(0, 4, 8, 0);
            btnFixTop.Click += delegate { FixSessionHeader(); };
            flow.Controls.Add(btnFixTop);

            layout.Controls.Add(flow, 0, 0);

            var info = new FlowLayoutPanel();
            info.Dock = DockStyle.Fill;
            info.WrapContents = false;
            info.Padding = new Padding(0, 6, 0, 0);

            lblStamp = new Label();
            lblStamp.Text = "查询时间(本机)：--";
            lblStamp.AutoSize = true;
            lblStamp.Margin = new Padding(0, 0, 18, 0);
            info.Controls.Add(lblStamp);

            lblKey = new Label();
            lblKey.Text = "查询密钥：--";
            lblKey.AutoSize = true;
            lblKey.Margin = new Padding(0, 0, 18, 0);
            info.Controls.Add(lblKey);

            lblStatus = new Label();
            lblStatus.Text = "就绪";
            lblStatus.AutoSize = true;
            lblStatus.ForeColor = DeepGreen;
            lblStatus.Margin = new Padding(0, 0, 18, 0);
            info.Controls.Add(lblStatus);

            lblAutoState = new Label();
            lblAutoState.Text = "自动刷新：未开启";
            lblAutoState.AutoSize = true;
            lblAutoState.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            lblAutoState.ForeColor = Color.FromArgb(120, 120, 120);
            lblAutoState.Margin = new Padding(0, 0, 0, 0);
            info.Controls.Add(lblAutoState);

            layout.Controls.Add(info, 0, 1);

            lblPeak = new Label();
            lblPeak.AutoSize = false;
            lblPeak.Dock = DockStyle.Fill;
            lblPeak.TextAlign = ContentAlignment.MiddleLeft;
            lblPeak.Font = new Font("Microsoft YaHei UI", 9F);
            lblPeak.ForeColor = Color.FromArgb(17, 17, 17);
            lblPeak.Text = PeakStaticText + "　当前：--";
            layout.Controls.Add(lblPeak, 0, 2);

            return layout;
        }
        private TabPage BuildQuotaTab()
        {
            var page = new TabPage("额度");
            page.Padding = new Padding(10, 8, 10, 8);

            page.AutoScroll = true;

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.ColumnCount = 1;
            layout.RowCount = 8;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 规则区：按内容自动增高，避免多一行被截断
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 214F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 134F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 330F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            lblQuotaHead = new Label();
            lblQuotaHead.Text = "订阅额度用量（5 小时 / 每周 / 每月）";
            lblQuotaHead.AutoSize = true;
            lblQuotaHead.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            lblQuotaHead.ForeColor = DeepGreen;

            var headBar = new FlowLayoutPanel();
            headBar.Dock = DockStyle.Fill;
            headBar.FlowDirection = FlowDirection.LeftToRight;
            headBar.WrapContents = false;
            headBar.Margin = new Padding(0);
            headBar.Controls.Add(lblQuotaHead);

            lnkQuotaCur = new LinkLabel();
            lnkQuotaCur.Text = "当前账号用量";
            lnkQuotaCur.AutoSize = true;
            lnkQuotaCur.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lnkQuotaCur.Margin = new Padding(26, 6, 4, 0);
            lnkQuotaCur.Click += delegate { SetQuotaView(false); };
            headBar.Controls.Add(lnkQuotaCur);

            lnkQuotaAll = new LinkLabel();
            lnkQuotaAll.Text = "所有账号用量";
            lnkQuotaAll.AutoSize = true;
            lnkQuotaAll.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular);
            lnkQuotaAll.Margin = new Padding(18, 6, 4, 0);
            lnkQuotaAll.Click += delegate { SetQuotaView(true); };
            headBar.Controls.Add(lnkQuotaAll);

            layout.Controls.Add(headBar, 0, 0);
            quotaViewAll = Loader.ConfigValue("quotaView") == "all";
            StyleQuotaViewLinks();

            var grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Fill;
            grid.ColumnCount = 5;
            grid.RowCount = 3;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 264F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 420F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            quotaGrid = grid;
            for (int i = 0; i < 3; i++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            }

            string[] periodNames = new string[] { "5 小时", "每周", "每月" };
            for (int i = 0; i < 3; i++)
            {
                var name = new Label();
                name.Text = periodNames[i];
                name.AutoSize = true;
                name.Margin = new Padding(0, 10, 6, 0);
                grid.Controls.Add(name, 0, i);

                var bar = new ProgressBar();
                bar.Minimum = 0;
                bar.Maximum = 100;
                bar.Value = 0;
                bar.Width = 242;
                bar.Height = 22;
                bar.Margin = new Padding(0, 7, 10, 0);
                bars[i] = bar;
                grid.Controls.Add(bar, 1, i);

                var text = new Label();
                text.Text = "已用 -- / 剩余 --";
                text.AutoSize = true;
                text.Margin = new Padding(0, 10, 10, 0);
                barTexts[i] = text;
                grid.Controls.Add(text, 2, i);

                var reset = new Label();
                reset.Text = "重置时间(本机)：--";
                reset.AutoSize = true;
                reset.ForeColor = Color.DimGray;
                reset.Margin = new Padding(0, 10, 0, 0);
                barResets[i] = reset;
                grid.Controls.Add(reset, 3, i);

                var tokens = new Label();
                tokens.Text = "已消耗 token：--";
                tokens.AutoSize = true;
                tokens.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
                tokens.ForeColor = DeepGreen;
                tokens.Margin = new Padding(6, 9, 0, 0);
                barTokens[i] = tokens;
                grid.Controls.Add(tokens, 4, i);
            }

            layout.Controls.Add(grid, 0, 1);

            var ruleBox = new FlowLayoutPanel();
            ruleBox.Dock = DockStyle.Fill;
            ruleBox.FlowDirection = FlowDirection.TopDown;
            ruleBox.WrapContents = false;
            ruleBox.AutoSize = true;
            ruleBox.BackColor = Color.White;

            lblOfficialAll = new Label();
            lblOfficialAll.Text = "OC 服务密钥查询 · OpenCode 套餐全部时间 token 使用量：等待查询。";
            lblOfficialAll.AutoSize = true;
            lblOfficialAll.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblOfficialAll.ForeColor = Color.FromArgb(20, 80, 150);
            lblOfficialAll.Margin = new Padding(0, 0, 0, 2);
            ruleBox.Controls.Add(lblOfficialAll);

            var rule = new Label();
            rule.Text = "规则：5 小时 = 月额度 20%，每周 = 50%，每月 = 100%。";
            rule.AutoSize = true;
            rule.ForeColor = Color.DimGray;
            ruleBox.Controls.Add(rule);

            lblLeftHead = new Label();
            lblLeftHead.Text = "套餐还能用多少 token（未来 5 小时 / 当前本周 / 当前月，按已用比例外推）";
            lblLeftHead.AutoSize = true;
            lblLeftHead.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            lblLeftHead.ForeColor = DeepGreen;
            lblLeftHead.Margin = new Padding(0, 4, 0, 0);
            ruleBox.Controls.Add(lblLeftHead);

            lblLeft = new Label();
            lblLeft.Text = "5 小时 --　｜　每周 --　｜　每月 --";
            lblLeft.AutoSize = true;
            lblLeft.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblLeft.ForeColor = Color.FromArgb(17, 17, 17);
            lblLeft.Margin = new Padding(0, 1, 0, 0);
            ruleBox.Controls.Add(lblLeft);

            lblLeftCap = new Label();
            lblLeftCap.Text = "";
            lblLeftCap.AutoSize = true;
            lblLeftCap.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            lblLeftCap.ForeColor = Color.FromArgb(60, 60, 60);
            lblLeftCap.Margin = new Padding(0, 2, 0, 0);
            ruleBox.Controls.Add(lblLeftCap);

            lblLeftNote = new Label();
            lblLeftNote.Text = "算法：「未来 5 小时 / 当前本周 / 当前月 还能用」= 本窗口已消耗 token ×（1 − 已用比例）÷ 已用比例；三种推算都以它为基础——推算①= 已用部分按当前实际（含缓存异常）+ 剩余额度按“稳定后理想缓存”折算；推算②按本账号正常基准（自动测量：剔除异常日后按 token 加权的缓存读占比）；推算③按理想缓存命中率 99%（上限）。②③ 用成本系数折算：系数 = 缓存读占比×1 + 未命中占比×50（未命中输入单价是缓存读的 50 倍）。假设之后的使用结构（模型、缓存占比、时段）与现在一致，换到更贵的模型会缩短。三行窗口长度不同（见各行「统计区间」），累计 token 不可直接互比。";
            lblLeftNote.AutoSize = true;
            lblLeftNote.ForeColor = Color.DimGray;
            lblLeftNote.Margin = new Padding(0, 1, 0, 0);
            lblLeftNote.MaximumSize = new Size(1720, 0);
            ruleBox.Controls.Add(lblLeftNote);

            lblCacheRate = new Label();
            lblCacheRate.Text = "当前缓存命中率：等待查询。";
            lblCacheRate.AutoSize = true;
            lblCacheRate.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblCacheRate.ForeColor = Color.FromArgb(17, 17, 17);
            lblCacheRate.Margin = new Padding(0, 5, 0, 0);
            ruleBox.Controls.Add(lblCacheRate);

            lblZeroMiss = new Label();
            lblZeroMiss.Text = "今日整段未命中：等待查询。";
            lblZeroMiss.AutoSize = true;
            lblZeroMiss.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblZeroMiss.ForeColor = Color.FromArgb(17, 17, 17);
            lblZeroMiss.Margin = new Padding(0, 4, 0, 0);
            ruleBox.Controls.Add(lblZeroMiss);

            lblRate429 = new Label();
            lblRate429.Text = "429 限流：等待查询。";
            lblRate429.AutoSize = true;
            lblRate429.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblRate429.ForeColor = Color.FromArgb(17, 17, 17);
            lblRate429.Margin = new Padding(0, 4, 0, 0);
            ruleBox.Controls.Add(lblRate429);

            lblCacheAlertText = new Label();
            lblCacheAlertText.Text = "";
            lblCacheAlertText.AutoSize = true;
            lblCacheAlertText.Font = new Font("Microsoft YaHei UI", 11.5F, FontStyle.Bold);
            lblCacheAlertText.ForeColor = Color.Firebrick;
            lblCacheAlertText.Margin = new Padding(0, 3, 0, 0);
            ruleBox.Controls.Add(lblCacheAlertText);

            layout.Controls.Add(ruleBox, 0, 2);

            var top3Box = new FlowLayoutPanel();
            top3Box.Dock = DockStyle.Fill;
            top3Box.FlowDirection = FlowDirection.TopDown;
            top3Box.WrapContents = false;
            top3Box.AutoSize = true;
            top3Box.BackColor = Color.White;

            lblTop3Head = new Label();
            lblTop3Head.Text = "本套餐前三消耗模型（按“每月”额度窗口统计，口径见下方说明）";
            lblTop3Head.AutoSize = true;
            lblTop3Head.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            lblTop3Head.ForeColor = DeepGreen;
            lblTop3Head.Margin = new Padding(0, 2, 0, 0);
            top3Box.Controls.Add(lblTop3Head);

            for (int i = 0; i < 3; i++)
            {
                var line = new Label();
                line.Text = "① --";
                line.AutoSize = true;
                line.ForeColor = Color.FromArgb(17, 17, 17);
                line.Margin = new Padding(0, 1, 0, 0);
                lblTop3[i] = line;
                top3Box.Controls.Add(line);
            }

            lblTop3Note = new Label();
            lblTop3Note.Text = "口径：只统计 OpenCode Go 套餐流量（CC Switch 里名为 OpenCode Go 的提供商，加上 Codex 侧走 Go 的会话）。\n月额度 / 单价：按官方 /v1/models 的 go.monthly_usage 与 cost 自动同步，取不到时回退本地表；DeepSeek 已区分 Peak / Off-Peak。";
            lblTop3Note.AutoSize = true;
            lblTop3Note.ForeColor = Color.DimGray;
            lblTop3Note.Margin = new Padding(0, 2, 0, 0);
            lblTop3Note.MaximumSize = new Size(1720, 0);
            top3Box.Controls.Add(lblTop3Note);

            lblReqEst = new Label();
            lblReqEst.Text = "官方预估请求数：等待查询。";
            lblReqEst.AutoSize = true;
            lblReqEst.ForeColor = Color.FromArgb(17, 17, 17);
            lblReqEst.Margin = new Padding(0, 6, 0, 0);
            lblReqEst.MaximumSize = new Size(1720, 0);
            top3Box.Controls.Add(lblReqEst);

            layout.Controls.Add(top3Box, 0, 3);

            var promoBox = new FlowLayoutPanel();
            promoBox.Dock = DockStyle.Fill;
            promoBox.FlowDirection = FlowDirection.TopDown;
            promoBox.WrapContents = false;
            promoBox.AutoSize = true;
            promoBox.BackColor = Color.White;
            promoQuotaBox = promoBox;

            lblPromo = new Label();
            lblPromo.Text = "";
            lblPromo.AutoSize = true;
            lblPromo.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            lblPromo.ForeColor = DeepGreen;
            lblPromo.Margin = new Padding(0, 4, 0, 0);
            promoBox.Controls.Add(lblPromo);

            lblPromoSafe = new Label();
            lblPromoSafe.Text = "";
            lblPromoSafe.AutoSize = false;
            lblPromoSafe.Width = 840;
            lblPromoSafe.Height = 24;
            lblPromoSafe.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular);
            lblPromoSafe.ForeColor = DeepGreen;
            lblPromoSafe.Margin = new Padding(0, 4, 0, 0);
            promoBox.Controls.Add(lblPromoSafe);

            lblPromoOptim = new Label();
            lblPromoOptim.Text = "";
            lblPromoOptim.AutoSize = false;
            lblPromoOptim.Width = 840;
            lblPromoOptim.Height = 24;
            lblPromoOptim.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular);
            lblPromoOptim.ForeColor = DeepGreen;
            lblPromoOptim.Margin = new Padding(0, 2, 0, 0);
            promoBox.Controls.Add(lblPromoOptim);

            lblPromoDetail = new Label();
            lblPromoDetail.Text = "";
            lblPromoDetail.AutoSize = true;
            lblPromoDetail.ForeColor = Color.DimGray;
            lblPromoDetail.Margin = new Padding(0, 3, 0, 0);
            promoBox.Controls.Add(lblPromoDetail);

            promoQuotaRow = layout.RowStyles[4];
            layout.Controls.Add(promoBox, 0, 4);

            lblQuotaWarn = new Label();
            lblQuotaWarn.Text = "";
            lblQuotaWarn.AutoSize = true;
            lblQuotaWarn.MaximumSize = new Size(1720, 0);
            lblQuotaWarn.ForeColor = Color.DarkGoldenrod;
            lblConnSummary = new Label();
            lblConnSummary.Text = "最近 10 次请求连通性（成功 = HTTP 200，最新一条在最上面）";
            lblConnSummary.AutoSize = true;
            lblConnSummary.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            lblConnSummary.ForeColor = DeepGreen;
            layout.Controls.Add(lblConnSummary, 0, 5);

            gridConn = new DataGridView();
            gridConn.Dock = DockStyle.Fill;
            StyleGrid(gridConn);
            gridConn.ColumnHeadersDefaultCellStyle.BackColor = Color.White;
            gridConn.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(17, 17, 17);
            gridConn.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.White;
            gridConn.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.FromArgb(17, 17, 17);
            gridConn.CellPainting += delegate (object sender, DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex != -1 || e.ColumnIndex < 0) { return; }
                e.Paint(e.CellBounds, DataGridViewPaintParts.All);
                using (Pen pen = new Pen(Color.FromArgb(11, 61, 46)))
                {
                    int y = e.CellBounds.Bottom - 1;
                    e.Graphics.DrawLine(pen, e.CellBounds.Left, y, e.CellBounds.Right - 1, y);
                }
                e.Handled = true;
            };
            AddColumnTo(gridConn, "seq", "序", 46);
            AddColumnTo(gridConn, "when", "时间（本机）", 190);
            AddColumnTo(gridConn, "app", "应用", 130);
            AddColumnTo(gridConn, "endpoint", "上游端点（按客户端推断）", 200);
            AddColumnTo(gridConn, "session", "对话名称", 320);
            AddColumnTo(gridConn, "reqmodel", "请求模型", 180);
            AddColumnTo(gridConn, "model", "模型（实际）", 200);
            gridConn.Columns["model"].ToolTipText = "模型（实际）= 网关最终发给上游的模型名（参见模型映射）。失败行（502/403/400…）上游没有返回，这里会回填成客户端请求的模型名（例如 claude-fable-5），所以不代表真的把 claude-fable-5 发给了上游；成功行才会显示映射后的实际模型（如 deepseek-v4.1-flash）。";
            AddColumnTo(gridConn, "think", "思考", 170);
            AddColumnTo(gridConn, "body", "请求体", 100);
            gridConn.Columns["body"].ToolTipText = "该次请求的请求体大小（token）：Codex = 总输入；Claude = 未命中输入 + 缓存读。显示规则：<1000 直接显示数字；≥1000 用 K（例 1300 → 1.3K、196865 → 196.865K），最多保留 3 位小数。注意口径差别：这里是「完整请求体」；OpenCode 控制台 Logs 里的「Tokens」列是另一个口径 = 未命中输入 + 输出（真正计费的新增 token，不含缓存读），所以那里只有几百~几千，两者相差的就是缓存读部分。";
            AddColumnTo(gridConn, "billed", "计费新增", 110);
            gridConn.Columns["billed"].ToolTipText = "与 OpenCode 控制台 Logs 的「Tokens」列同口径 = 未命中输入 + 输出（真正计费的新增 token，不含缓存读）。Codex：未命中 = 总输入 − 缓存读；Claude：未命中 = 输入。与左边「请求体」相差的就是缓存读部分。";
            AddColumnTo(gridConn, "hitrate", "缓存命中率", 110);
            gridConn.Columns["hitrate"].ToolTipText = "本条请求的缓存命中率。口径：Codex = 缓存读 ÷ 总输入（Codex 的 input 已含缓存）；其他（Claude）= 缓存读 ÷（未命中输入 + 缓存读）。颜色档位：≥99.9% 紫、99%~99.9% 橙黄、95%~99% 青蓝、10%~95% 白、≤10% 红。无 token 数据（失败行）显示 --。";
            AddColumnTo(gridConn, "code", "HTTP 状态", 90);
            AddColumnTo(gridConn, "verdict", "结果", 100);
            AddColumnTo(gridConn, "latency", "端到端耗时(s)", 130);
            AddColumnTo(gridConn, "first", "首字延迟 TTFT(s)", 165);
            AddColumnTo(gridConn, "stream", "流式", 60);
            gridConn.Columns["latency"].ToolTipText = "端到端耗时（秒，与网站 Logs 的 Duration 同量级）：本地代理发出请求 → 完整收完流式响应的总时间。颜色：≤ 10s 绿、≤ 30s 黄、< 50s 橙、≥ 50s 红色加！。";
            gridConn.Columns["first"].ToolTipText = "首字延迟即 TTFT（秒）：从发出请求到收到第一个 token 的时间。它不是端到端时长，也不对应网站的 Duration。颜色规则同左侧。";
            DataGridViewContentAlignment connCenter = DataGridViewContentAlignment.MiddleCenter;
            gridConn.Columns["code"].DefaultCellStyle.Alignment = connCenter;
            gridConn.Columns["verdict"].DefaultCellStyle.Alignment = connCenter;
            gridConn.Columns["latency"].DefaultCellStyle.Alignment = connCenter;
            gridConn.Columns["first"].DefaultCellStyle.Alignment = connCenter;
            AddColumnTo(gridConn, "err", "失败原因（error_message 摘要）", 620);
            layout.Controls.Add(gridConn, 0, 6);

            page.Controls.Add(layout);
            BoundAutoSizeLabels(page, 1700);   // 顶部区域宽度封顶：横向滚动只留给下方表格
            page.Resize += delegate { FitQuotaNoteWidth(page); };
            return page;
        }

        private TabPage BuildCallsTab()
        {
            var page = new TabPage("实际调用");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 160F));

            var callsBar = new FlowLayoutPanel();
            callsBar.Dock = DockStyle.Fill;
            callsBar.WrapContents = false;
            callsBar.BackColor = Color.White;
            var lblCallsApp = new Label();
            lblCallsApp.Text = "查看应用";
            lblCallsApp.AutoSize = true;
            lblCallsApp.ForeColor = Color.FromArgb(17, 17, 17);
            lblCallsApp.Margin = new Padding(0, 8, 6, 0);
            callsBar.Controls.Add(lblCallsApp);
            cboCallsApp = new ComboBox();
            cboCallsApp.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCallsApp.Width = 160;
            cboCallsApp.Items.Add("全部应用");
            cboCallsApp.SelectedIndex = 0;
            cboCallsApp.Margin = new Padding(0, 5, 16, 0);
            cboCallsApp.SelectedIndexChanged += delegate { if (!callsAppFilling && lastSnap != null) { RenderCallsTable(lastSnap); } };
            callsBar.Controls.Add(cboCallsApp);
            var lblCallsHint = new Label();
            lblCallsHint.Text = "只统计当前选择的应用；总量与占比会随筛选一起重算。";
            lblCallsHint.AutoSize = true;
            lblCallsHint.ForeColor = Color.DimGray;
            lblCallsHint.Margin = new Padding(0, 8, 0, 0);
            callsBar.Controls.Add(lblCallsHint);
            layout.Controls.Add(callsBar, 0, 0);

            gridCalls = new DataGridView();
            gridCalls.Dock = DockStyle.Fill;
            gridCalls.ReadOnly = true;
            gridCalls.AllowUserToAddRows = false;
            gridCalls.AllowUserToDeleteRows = false;
            gridCalls.AllowUserToResizeRows = false;
            gridCalls.RowHeadersVisible = false;
            gridCalls.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            gridCalls.MultiSelect = false;
            gridCalls.ScrollBars = ScrollBars.Both;
            gridCalls.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            gridCalls.EnableHeadersVisualStyles = false;
            gridCalls.ColumnHeadersDefaultCellStyle.BackColor = DeepGreen;
            gridCalls.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            gridCalls.ColumnHeadersDefaultCellStyle.SelectionBackColor = DeepGreen;
            gridCalls.BackgroundColor = Color.White;
            gridCalls.BorderStyle = BorderStyle.FixedSingle;
            gridCalls.GridColor = Color.FromArgb(226, 230, 234);
            gridCalls.DefaultCellStyle.BackColor = Color.White;
            gridCalls.DefaultCellStyle.ForeColor = Color.FromArgb(17, 17, 17);
            gridCalls.DefaultCellStyle.SelectionBackColor = Color.FromArgb(214, 232, 222);
            gridCalls.DefaultCellStyle.SelectionForeColor = Color.FromArgb(17, 17, 17);
            gridCalls.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 251);
            gridCalls.AlternatingRowsDefaultCellStyle.ForeColor = Color.FromArgb(17, 17, 17);

            AddColumn("应用", "应用", 120);
            AddColumn("请求模型", "请求模型（客户端发出）", 210);
            AddColumn("实际模型", "实际模型（发往上游）", 210);
            AddColumn("次数", "次数", 60);
            AddColumn("成功失败", "成功/失败", 90);
            AddColumn("token", "token(入/出)", 140);
            AddColumn("最近", "最近(本机)", 150);
            AddColumn("符合预期", "符合预期", 80);
            AddColumn("缓存命中", "缓存命中率", 150);

            layout.Controls.Add(gridCalls, 0, 1);

            txtSummary = new TextBox();
            txtSummary.Dock = DockStyle.Fill;
            txtSummary.Multiline = true;
            txtSummary.ReadOnly = true;
            txtSummary.ScrollBars = ScrollBars.Vertical;
            txtSummary.WordWrap = false;
            txtSummary.BackColor = Color.White;
            txtSummary.ForeColor = Color.FromArgb(17, 17, 17);
            txtSummary.BorderStyle = BorderStyle.FixedSingle;
            txtSummary.Text = "";
            layout.Controls.Add(txtSummary, 0, 2);

            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildTokenTab()
        {
            var page = new TabPage("Token 曲线");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));  // 图表（原顶部说明行高度并入图表）
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));  // 点选说明

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            bar.BackColor = Color.White;

            var lbl = new Label();
            lbl.Text = "统计维度";
            lbl.AutoSize = true;
            lbl.ForeColor = Color.FromArgb(17, 17, 17);
            lbl.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lbl);

            cboChartMode = new ComboBox();
            cboChartMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cboChartMode.Width = 120;
            cboChartMode.Items.Add("按小时");
            cboChartMode.Items.Add("按天");
            cboChartMode.SelectedIndex = 0;
            cboChartMode.Margin = new Padding(0, 5, 16, 0);
            cboChartMode.SelectedIndexChanged += delegate { RenderChart(); };
            bar.Controls.Add(cboChartMode);

            var lblChartDays = new Label();
            lblChartDays.Text = "查看天数";
            lblChartDays.AutoSize = true;
            lblChartDays.ForeColor = Color.FromArgb(17, 17, 17);
            lblChartDays.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lblChartDays);
            cboChartDays = CreateDaysCombo();
            cboChartDays.Margin = new Padding(0, 5, 16, 0);
            cboChartDays.SelectedIndexChanged += delegate { if (!daysComboSync) { OnPageDaysSelected(cboChartDays); } };
            bar.Controls.Add(cboChartDays);

            // 顶部大段说明精简为一行，放进「统计维度」同行的右侧；原说明行的高度让给图表
            var hint = new Label();
            hint.Text = "复合图：上红绿柱=输入/输出占比；下方柱高=token(左轴九档)，柱内颜色=该段token实际命中率档位(黄<90/灰90-95/橙95-99/粉99-99.9/紫≥99.9，见右侧颜色图例)；蓝点=柱顶+平均命中率%与token值；悬停看明细";
            hint.AutoSize = true;
            hint.ForeColor = Color.DimGray;
            hint.Font = new Font("Microsoft YaHei UI", 7.8F);
            hint.Margin = new Padding(0, 10, 0, 0);
            lblChartHint = hint;
            bar.Controls.Add(hint);
            layout.Controls.Add(bar, 0, 0);

            chartTokens = new TokenCompositeChart();
            chartTokens.Dock = DockStyle.Fill;
            chartTokens.BackColor = Color.White;
            chartTokens.HoverChanged = delegate (string text)
            {
                if (lblChartPoint != null && !string.IsNullOrEmpty(text)) { lblChartPoint.Text = text; }
            };
            layout.Controls.Add(chartTokens, 0, 1);

            lblChartPoint = new Label();
            lblChartPoint.Dock = DockStyle.Fill;
            lblChartPoint.AutoSize = false;
            lblChartPoint.TextAlign = ContentAlignment.MiddleLeft;
            lblChartPoint.ForeColor = Color.FromArgb(17, 17, 17);
            lblChartPoint.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            lblChartPoint.Text = "把鼠标移到柱形 / 点位上，这里会显示该时间点的 token、缓存命中率与各档位 token 分布。";
            layout.Controls.Add(lblChartPoint, 0, 2);

            page.Controls.Add(layout);
            return page;
        }

        private static Series CreateSeries(string name, Color lineColor, Color markColor, MarkerStyle marker)
        {
            var series = new Series(name);
            series.ChartType = SeriesChartType.Spline;
            series.Color = lineColor;
            series.BorderWidth = 3;
            series.MarkerStyle = marker;
            series.MarkerSize = 8;
            series.MarkerColor = markColor;
            series.MarkerBorderColor = lineColor;
            series.ToolTip = "#AXISLABEL：" + name + " #VALY{0.###}";
            return series;
        }

        // 缓存命中率档位配色：≥99.9% 最佳(紫) / ≥99% 优秀(橙黄) / ≥95% 良好(青蓝) / ≤10% 极低(红) / 其余(白)
        // 请求体大小（token）：Codex = 总输入；Claude = 未命中输入 + 缓存读
        private static long ConnBodyTokens(ConnRow row)
        {
            if (row == null) { return 0; }
            bool isCodex = row.AppType != null && string.Equals(row.AppType, "codex", StringComparison.OrdinalIgnoreCase);
            return isCodex ? row.InTokens : (row.InTokens + row.CacheRead);
        }

        // 计费新增（与官网 Logs 的 Tokens 列同口径）= 未命中输入 + 输出
        private static long ConnBilledTokens(ConnRow row)
        {
            if (row == null || row.CacheRead < 0) { return 0; }    // 缓存读未知时不给计费新增
            bool isCodex = row.AppType != null && string.Equals(row.AppType, "codex", StringComparison.OrdinalIgnoreCase);
            long uncached = isCodex ? Math.Max(0, row.InTokens - row.CacheRead) : row.InTokens;
            return uncached + row.OutTokens;
        }

        // 请求体文本：<1000 直接显示数字；≥1000 用 K，最多 3 位小数（去尾零）
        private static string BodyText(long tokens)
        {
            if (tokens <= 0) { return "--"; }
            if (tokens < 1000) { return tokens.ToString(CultureInfo.InvariantCulture); }
            return (tokens / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + "K";
        }

        // 单条请求的缓存命中率：Codex 的 input 已含缓存读；其他（Claude）input 是非缓存输入
        private static double ConnHitPct(ConnRow row)
        {
            if (row == null || row.CacheRead < 0) { return -1; }   // -1 = 缓存读未知（客户端会话日志来源），不参与命中率
            bool isCodex = row.AppType != null && string.Equals(row.AppType, "codex", StringComparison.OrdinalIgnoreCase);
            long denom = isCodex ? row.InTokens : (row.InTokens + row.CacheRead);
            if (denom <= 0) { return -1; }
            return row.CacheRead * 100.0 / denom;
        }

        private static Color RateBandColor(double rate)
        {
            if (rate >= 99.9) { return Color.FromArgb(192, 132, 252); }
            if (rate >= 99.0) { return Color.FromArgb(250, 204, 21); }
            if (rate >= 95.0) { return Color.FromArgb(56, 189, 248); }
            if (rate <= 10.0) { return Color.FromArgb(239, 68, 68); }
            return Color.FromArgb(255, 255, 255);
        }

        private void RenderChart()
        {
            if (chartTokens == null) { return; }

            bool byDay = cboChartMode != null && cboChartMode.SelectedIndex == 1;
            var list = new List<TokenCompositeChart.Bucket>();
            if (lastSnap == null)
            {
                chartTokens.Buckets = list;
                chartTokens.Invalidate();
                return;
            }
            List<HourItem> source = byDay ? lastSnap.Daily : lastSnap.Hourly;

            // 查看天数即时渲染：快照已覆盖所选天数时，先从已加载快照里按日期过滤，立即刷新图表；
            // 所选天数大于快照覆盖范围时，图表先维持已加载范围（标题如实标注“正在更新到最近 N 天…”），等后台取数完成后自动切换。
            int viewDays = numDays != null ? (int)numDays.Value : 0;
            int snapDays = lastSnap.Days > 0 ? lastSnap.Days : viewDays;
            bool pendingMore = viewDays > snapDays && snapDays > 0;
            int chartDays = pendingMore ? snapDays : (viewDays > 0 ? viewDays : snapDays);
            string minDate = chartDays > 0 ? DateTime.Today.AddDays(-(chartDays - 1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";

            var agg = new Dictionary<string, TokenCompositeChart.Bucket>();
            foreach (HourItem item in source)
            {
                if (minDate.Length > 0 && string.CompareOrdinal(item.Bucket, minDate) < 0) { continue; }
                TokenCompositeChart.Bucket b;
                if (!agg.TryGetValue(item.Bucket, out b))
                {
                    b = new TokenCompositeChart.Bucket();
                    b.Label = item.Bucket;
                    agg[item.Bucket] = b;
                }
                b.Tokens += item.InTokens + item.OutTokens + item.CacheRead;
                b.InTokens += item.InTokens;
                b.OutTokens += item.OutTokens;
                b.CacheRead += item.CacheRead;
                b.BWhite += item.BandWhite;      // 90%~95%
                b.BOrange += item.BandBlue;      // 95%~99%
                b.BPink += item.BandOrange;      // 99%~99.9%
                b.BPurple += item.BandPurple;    // >=99.9%
                b.BRed += item.BandRed;          // <90%
            }

            if (byDay)
            {
                var keys = new List<string>(agg.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys)
                {
                    TokenCompositeChart.Bucket b = agg[k];
                    b.HasData = b.Tokens > 0;
                    b.Rate = b.Tokens > 0 ? b.CacheRead * 100.0 / b.Tokens : 0;
                    b.XLabel = k.Length >= 10 ? k.Substring(5) : k;
                    b.HoverName = k;
                    list.Add(b);
                }
            }
            else
            {
                var keys = new List<string>(agg.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys)
                {
                    TokenCompositeChart.Bucket b = agg[k];
                    b.HasData = b.Tokens > 0;
                    b.Rate = b.Tokens > 0 ? b.CacheRead * 100.0 / b.Tokens : 0;
                    // k = yyyy-MM-dd HH（本机时间）
                    b.XLabel = k.Length >= 13 ? k.Substring(5, 5) + " " + k.Substring(11, 2) : k;
                    b.HoverName = k + ":00";
                    list.Add(b);
                }
            }

            chartTokens.Buckets = list;
            chartTokens.TierAxis = !byDay;
            string chartDaysTag = chartDays > 0 ? ("最近 " + chartDays.ToString(CultureInfo.InvariantCulture) + " 天 · ") : "";
            string pendingTag = pendingMore ? (" · 正在更新到最近 " + viewDays.ToString(CultureInfo.InvariantCulture) + " 天…") : "";
            chartTokens.Title = byDay
                ? (chartDaysTag + "按天多指标复合分布图（等宽柱形 · 百分比区间 · 分时红绿）" + pendingTag)
                : (chartDaysTag + "按小时多指标复合分布图（含日期 · 等宽柱形 · 百分比区间 · 分时红绿）" + pendingTag);
            chartTokens.Invalidate();
        }

        private void AddColumn(string name, string header, int width)
        {
            AddColumnTo(gridCalls, name, header, width);
        }

        private static void AddColumnTo(DataGridView grid, string name, string header, int width)
        {
            grid.Columns.Add(name, header);
            grid.Columns[name].Width = width;
            grid.Columns[name].SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        private static void StyleGrid(DataGridView grid)
        {
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.ScrollBars = ScrollBars.Both;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = DeepGreen;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = DeepGreen;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.GridColor = Color.FromArgb(226, 230, 234);
            grid.DefaultCellStyle.BackColor = Color.White;
            grid.DefaultCellStyle.ForeColor = Color.FromArgb(17, 17, 17);
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(214, 232, 222);
            grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(17, 17, 17);
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 251);
            grid.AlternatingRowsDefaultCellStyle.ForeColor = Color.FromArgb(17, 17, 17);
        }

        private static void ApplyStatusCell(DataGridViewCell cell)
        {
            if (cell == null) { return; }
            cell.Style.BackColor = DarkCell;
            cell.Style.SelectionBackColor = DarkSelect;
            cell.Style.ForeColor = DarkText;
            cell.Style.SelectionForeColor = DarkText;
        }

        private int DurationTier(long milliseconds)
        {
            if (milliseconds <= 0) { return -1; }
            if (milliseconds <= 10000) { return 0; }
            if (milliseconds <= 30000) { return 1; }
            if (milliseconds < 50000) { return 2; }
            return 3;
        }

        private static string DurationText(long milliseconds, int tier)
        {
            if (tier < 0) { return "--"; }
            return "● " + (milliseconds / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " s"
                + (tier == 3 ? "！" : "");
        }

        private static Color TierTone(int tier)
        {
            if (tier < 0) { return TierIdle; }
            if (tier == 0) { return TierGreen; }
            if (tier == 1) { return TierYellow; }
            if (tier == 2) { return TierOrange; }
            return TierRed;
        }

        private static void AddCacheGroup(List<string> order, Dictionary<string, long[]> agg,
            Dictionary<string, string[]> label, string key, string display, string app, string model,
            int reqs, long fresh, long cached, long created)
        {
            long[] v;
            if (!agg.TryGetValue(key, out v))
            {
                v = new long[4];
                agg[key] = v;
                label[key] = new string[] { app, model, display };
                order.Add(key);
            }
            v[0] += reqs;
            v[1] += fresh;
            v[2] += cached;
            v[3] += created;
        }

        private static double HitRate(long fresh, long cached)
        {
            long total = fresh + cached;
            if (total <= 0) { return -1; }
            return (double)cached / (double)total * 100.0;
        }

        private static string HitRateText(long fresh, long cached)
        {
            double rate = HitRate(fresh, cached);
            if (rate < 0) { return "--"; }
            return rate.ToString("N1", CultureInfo.InvariantCulture) + "%";
        }

        private static string CacheText(long fresh, long cached)
        {
            double rate = HitRate(fresh, cached);
            if (rate < 0) { return "--"; }
            return rate.ToString("N1", CultureInfo.InvariantCulture) + "%（缓存 " + Loader.TokenText(cached) + "）";
        }

        private TabPage BuildHourlyTab()
        {
            var page = new TabPage("按小时分布");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            bar.BackColor = Color.White;
            var lblHourDays = new Label();
            lblHourDays.Text = "查看天数";
            lblHourDays.AutoSize = true;
            lblHourDays.ForeColor = Color.FromArgb(17, 17, 17);
            lblHourDays.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lblHourDays);
            cboHourlyDays = CreateDaysCombo();
            cboHourlyDays.Margin = new Padding(0, 5, 16, 0);
            cboHourlyDays.SelectedIndexChanged += delegate { if (!daysComboSync) { OnPageDaysSelected(cboHourlyDays); } };
            bar.Controls.Add(cboHourlyDays);
            var hint = new Label();
            hint.Text = "选择最近天数后实时刷新；每一行带本机日期与小时（按小时分布和 Token 曲线按小时视图同步更新）";
            hint.AutoSize = true;
            hint.ForeColor = Color.DimGray;
            hint.Font = new Font("Microsoft YaHei UI", 8.5F);
            hint.Margin = new Padding(0, 9, 0, 0);
            bar.Controls.Add(hint);
            layout.Controls.Add(bar, 0, 0);

            var head = new Label();
            head.Text = "按小时分布（本机时间，同一小时内合并统计；每行显示日期+小时，可上下 / 左右滑动查看）";
            head.AutoSize = true;
            head.ForeColor = DeepGreen;
            layout.Controls.Add(head, 0, 1);

            txtHourly = new HourlyBarsView();
            txtHourly.Dock = DockStyle.Fill;
            layout.Controls.Add(txtHourly, 0, 2);

            page.Controls.Add(layout);
            return page;
        }
        private TabPage BuildCacheTab()
        {
            var page = new TabPage("缓存命中");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 128F));

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            bar.BackColor = Color.White;

            var lbl = new Label();
            lbl.Text = "统计维度";
            lbl.AutoSize = true;
            lbl.ForeColor = Color.FromArgb(17, 17, 17);
            lbl.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lbl);

            cboCacheMode = new ComboBox();
            cboCacheMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCacheMode.Width = 150;
            cboCacheMode.Items.Add("按模型");
            cboCacheMode.Items.Add("按应用");
            cboCacheMode.Items.Add("按天");
            cboCacheMode.SelectedIndex = 0;
            cboCacheMode.Margin = new Padding(0, 5, 16, 0);
            cboCacheMode.SelectedIndexChanged += delegate { RenderCache(); };
            bar.Controls.Add(cboCacheMode);

            var lblCacheApp = new Label();
            lblCacheApp.Text = "查看应用";
            lblCacheApp.AutoSize = true;
            lblCacheApp.ForeColor = Color.FromArgb(17, 17, 17);
            lblCacheApp.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lblCacheApp);

            cboCacheApp = new ComboBox();
            cboCacheApp.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCacheApp.Width = 160;
            cboCacheApp.Items.Add("全部应用");
            cboCacheApp.SelectedIndex = 0;
            cboCacheApp.Margin = new Padding(0, 5, 16, 0);
            cboCacheApp.SelectedIndexChanged += delegate { if (!cacheAppFilling) { RenderCache(); } };
            bar.Controls.Add(cboCacheApp);

            lblCacheHead = new Label();
            lblCacheHead.Text = "命中率 = 缓存读取 ÷（非缓存输入 + 缓存读取）；数据来自本机 CC Switch 记录，OpenCode Go 官方不提供该口径。";
            lblCacheHead.AutoSize = true;
            lblCacheHead.ForeColor = Color.DimGray;
            lblCacheHead.Margin = new Padding(0, 8, 0, 0);
            bar.Controls.Add(lblCacheHead);

            layout.Controls.Add(bar, 0, 0);

            gridCache = new DataGridView();
            gridCache.Dock = DockStyle.Fill;
            StyleGrid(gridCache);
            AddColumnTo(gridCache, "bucket", "维度", 160);
            AddColumnTo(gridCache, "app", "应用", 110);
            AddColumnTo(gridCache, "model", "模型（实际）", 200);
            AddColumnTo(gridCache, "reqs", "请求数", 70);
            AddColumnTo(gridCache, "fresh", "非缓存输入", 110);
            AddColumnTo(gridCache, "cached", "缓存读取", 110);
            AddColumnTo(gridCache, "total", "真实输入", 110);
            AddColumnTo(gridCache, "rate", "命中率", 80);
            AddColumnTo(gridCache, "create", "缓存写入", 90);
            layout.Controls.Add(gridCache, 0, 1);

            txtCacheSummary = new TextBox();
            txtCacheSummary.Dock = DockStyle.Fill;
            txtCacheSummary.Multiline = true;
            txtCacheSummary.ReadOnly = true;
            txtCacheSummary.ScrollBars = ScrollBars.Vertical;
            txtCacheSummary.WordWrap = false;
            txtCacheSummary.BackColor = Color.White;
            txtCacheSummary.ForeColor = Color.FromArgb(17, 17, 17);
            txtCacheSummary.BorderStyle = BorderStyle.FixedSingle;
            txtCacheSummary.Text = "";
            layout.Controls.Add(txtCacheSummary, 0, 2);

            page.Controls.Add(layout);
            return page;
        }

        private void RenderCallsTable(Snapshot snap)
        {
            gridCalls.Rows.Clear();
            RefreshCallsAppFilter(snap);
            string appFilter = CallsAppFilter();
            int shownRows = 0;
            long shownCalls = 0;
            int shownBad = 0;
            foreach (CallRow row in snap.Calls)
            {
                if (appFilter.Length > 0 && row.AppLabel != appFilter) { continue; }
                shownRows++;
                shownCalls += row.Count;
                if (row.Match == "否") { shownBad++; }
                int index = gridCalls.Rows.Add(
                    row.AppLabel,
                    row.RequestModel,
                    row.ActualModel,
                    row.Count.ToString(CultureInfo.InvariantCulture),
                    row.Ok.ToString(CultureInfo.InvariantCulture) + "/" + row.Fail.ToString(CultureInfo.InvariantCulture),
                    Loader.TokenText(row.InTokens) + "/" + Loader.TokenText(row.OutTokens),
                    row.Last,
                    row.Match,
                    CacheText(row.InTokens, row.CacheRead));
                if (row.Match == "否")
                {
                    gridCalls.Rows[index].Cells[7].Style.BackColor = Color.FromArgb(255, 232, 232);
                    gridCalls.Rows[index].Cells[7].Style.ForeColor = Color.Firebrick;
                }
                else
                {
                    gridCalls.Rows[index].Cells[7].Style.BackColor = Color.FromArgb(230, 246, 234);
                    gridCalls.Rows[index].Cells[7].Style.ForeColor = DeepGreen;
                }
            }

            var summary = new StringBuilder();
            summary.AppendLine(string.Format("统计区间：{0} 起（数据来自本机 CC Switch 记录）", snap.SinceText));
            summary.AppendLine(string.Format("核对规则：Claude 侧应为 {0}；Codex 侧按“请求模型 = 实际模型”核对透传。", snap.ExpectedModel));
            summary.AppendLine(string.Format("应用筛选：{0}", appFilter.Length == 0 ? "全部应用" : appFilter));
            summary.AppendLine(string.Format("合计：{0} 次调用（{1} 行明细）。", shownCalls, shownRows));
            if (snap.CodexSummary.Length > 0)
            {
                summary.AppendLine("Codex 实际使用模型：" + snap.CodexSummary);
            }
            else
            {
                summary.AppendLine("Codex 在该时间段没有调用记录。");
            }
            if (shownBad == 0)
            {
                summary.AppendLine("结论：所选时间段的调用全部符合预期。");
            }
            else
            {
                summary.AppendLine(string.Format("结论：有 {0} 行不符合预期（多为改动前的历史记录，或未走 OpenCode 的后台请求）。", shownBad));
            }
            summary.AppendLine("说明：应用 claude = Claude Code，claude-desktop = Claude 桌面版，codex = Codex，opencode-desktop = OpenCode 桌面版（读本机 opencode.db 的 assistant 消息）；“实际模型”是真正发往上游的模型名。");
            txtSummary.Text = summary.ToString();
        }

        private void RenderCache()
        {
            if (gridCache == null) { return; }

            gridCache.Rows.Clear();
            if (lastSnap == null)
            {
                if (txtCacheSummary != null) { txtCacheSummary.Text = "还没有查询结果，请先点“刷新查询”。"; }
                return;
            }

            Snapshot snap = lastSnap;
            int mode = cboCacheMode == null ? 0 : cboCacheMode.SelectedIndex;
            RefreshCacheAppFilter(snap);
            string appFilter = CacheAppFilter();

            var order = new List<string>();
            var agg = new Dictionary<string, long[]>();
            var label = new Dictionary<string, string[]>();

            if (mode == 2 && appFilter.Length == 0)
            {
                foreach (HourItem item in snap.Daily)
                {
                    AddCacheGroup(order, agg, label, "D" + "\u0001" + item.Bucket, item.Bucket,
                        "（全部应用）", "（全部模型）",
                        item.Calls, item.InTokens, item.CacheRead, item.CacheCreate);
                }
            }
            else
            {
                foreach (CallRow row in snap.Calls)
                {
                    if (appFilter.Length > 0 && row.AppLabel != appFilter) { continue; }
                    if (mode == 0)
                    {
                        AddCacheGroup(order, agg, label,
                            "M" + "\u0001" + row.ActualModel + "\u0001" + row.AppLabel, row.ActualModel,
                            row.AppLabel, row.ActualModel,
                            row.Count, row.InTokens, row.CacheRead, row.CacheCreate);
                    }
                    else
                    {
                        AddCacheGroup(order, agg, label, "A" + "\u0001" + row.AppLabel, row.AppLabel,
                            row.AppLabel, "（全部模型）",
                            row.Count, row.InTokens, row.CacheRead, row.CacheCreate);
                    }
                }
            }

            order.Sort(StringComparer.Ordinal);

            long totalReqs = 0;
            long totalFresh = 0;
            long totalCached = 0;
            long totalCreated = 0;

            foreach (string key in order)
            {
                long[] v = agg[key];
                string[] m = label[key];
                totalReqs += v[0];
                totalFresh += v[1];
                totalCached += v[2];
                totalCreated += v[3];

                int index = gridCache.Rows.Add(
                    m[2],
                    m[0],
                    m[1],
                    v[0].ToString(CultureInfo.InvariantCulture),
                    Loader.TokenText(v[1]),
                    Loader.TokenText(v[2]),
                    Loader.TokenText(v[1] + v[2]),
                    HitRateText(v[1], v[2]),
                    Loader.TokenText(v[3]));

                double rate = HitRate(v[1], v[2]);
                Color tone;
                if (rate < 0) { tone = Color.DimGray; }
                else if (rate >= 80.0) { tone = DeepGreen; }
                else if (rate >= 40.0) { tone = Color.DarkGoldenrod; }
                else { tone = Color.Firebrick; }
                gridCache.Rows[index].Cells[7].Style.ForeColor = tone;
            }

            var text = new StringBuilder();
            text.AppendLine("口径：input_tokens 只统计“未命中缓存”的输入，真实输入 = 非缓存输入 + 缓存读取；命中率 = 缓存读取 ÷ 真实输入。");
            text.AppendLine(string.Format("本次区间（{0} 起）合计：{1} 次请求，非缓存输入 {2}，缓存读取 {3}，真实输入 {4}，整体命中率 {5}。",
                snap.SinceText,
                totalReqs.ToString(CultureInfo.InvariantCulture),
                Loader.TokenText(totalFresh),
                Loader.TokenText(totalCached),
                Loader.TokenText(totalFresh + totalCached),
                HitRateText(totalFresh, totalCached)));
            if (totalCreated == 0)
            {
                text.AppendLine("缓存写入：本机记录全部为 0 —— 上游 OpenCode Go 不回传 cache_creation，所以只能看到“命中”，看不到“写入”。");
            }
            else
            {
                text.AppendLine("缓存写入合计：" + Loader.TokenText(totalCreated) + "。");
            }
            text.AppendLine("数据来源：本机 CC Switch 数据库 proxy_request_logs 表（逐请求的 cache_read_tokens / cache_creation_tokens），只统计 claude / claude-desktop / codex。");
            text.AppendLine("提示：官方 Go 套餐接口只返回 5 小时 / 每周 / 每月百分比，没有 token 与缓存明细，这里的命中率是本地实测值。");
            txtCacheSummary.Text = text.ToString();
        }
        private static Label CaptionLabel(string text)
        {
            var label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            label.ForeColor = DeepGreen;
            label.Margin = new Padding(0, 4, 0, 0);
            return label;
        }

        private static double WindowRate(long occupancy)
        {
            if (occupancy <= 0) { return -1; }
            return (double)occupancy / (double)ContextWindow * 100.0;
        }

        private static string WindowCeilingText(long occupancy)
        {
            long c64 = ContextWindow - 64000L;
            long c128 = ContextWindow - 131072L;
            return "64K " + c64.ToString("N0", CultureInfo.InvariantCulture)
                 + " 余 " + (c64 - occupancy).ToString("N0", CultureInfo.InvariantCulture)
                 + "　｜　128K " + c128.ToString("N0", CultureInfo.InvariantCulture)
                 + " 余 " + (c128 - occupancy).ToString("N0", CultureInfo.InvariantCulture);
        }

        private static Color WindowCeilingTone(long occupancy)
        {
            long room128 = ContextWindow - 131072L - occupancy;
            if (room128 < 0) { return Color.Firebrick; }
            if (room128 < ContextWindow * 5 / 100) { return Color.DarkGoldenrod; }
            return DeepGreen;
        }

        private static string WindowRateText(long occupancy)
        {
            double rate = WindowRate(occupancy);
            if (rate < 0) { return "--"; }
            return rate.ToString("N1", CultureInfo.InvariantCulture) + "%";
        }

        private TabPage BuildWindowTab()
        {
            var page = new TabPage("窗口余量");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 8;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));   // 筛选条（只放下拉框，不能带横向滚动条，否则会被压扁）
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));   // 越线预警
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));   // 判定口径
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));   // 标题：单次请求窗口占用
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55F));    // gridWindows
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));   // 标题：被上游拒绝的请求
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45F));    // gridRejects
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 132F));  // 底部汇总

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            bar.AutoScroll = false;   // 原来 =true：内容一宽就出横向滚动条，36px 的行被挤到只剩滚动条，下拉框被截断
            bar.BackColor = Color.White;

            var lblReserve = new Label();
            lblReserve.Text = "预留输出假设";
            lblReserve.AutoSize = true;
            lblReserve.ForeColor = Color.FromArgb(17, 17, 17);
            lblReserve.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lblReserve);

            cboWindowReserve = new ComboBox();
            cboWindowReserve.DropDownStyle = ComboBoxStyle.DropDownList;
            cboWindowReserve.Width = 230;
            cboWindowReserve.Items.Add("自动（按最近一条被拒记录）");
            cboWindowReserve.Items.Add("32,768（32K）");
            cboWindowReserve.Items.Add("64,000（64K）");
            cboWindowReserve.Items.Add("131,072（128K）");
            cboWindowReserve.SelectedIndex = 0;
            cboWindowReserve.Margin = new Padding(0, 5, 16, 0);
            cboWindowReserve.SelectedIndexChanged += delegate { RenderWindow(); };
            bar.Controls.Add(cboWindowReserve);

            var lblWindowApp = new Label();
            lblWindowApp.Text = "查看应用";
            lblWindowApp.AutoSize = true;
            lblWindowApp.ForeColor = Color.FromArgb(17, 17, 17);
            lblWindowApp.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lblWindowApp);

            cboWindowApp = new ComboBox();
            cboWindowApp.DropDownStyle = ComboBoxStyle.DropDownList;
            cboWindowApp.Width = 150;
            cboWindowApp.Items.Add("全部应用");
            cboWindowApp.SelectedIndex = 0;
            cboWindowApp.Margin = new Padding(0, 5, 16, 0);
            cboWindowApp.SelectedIndexChanged += delegate { if (!windowAppFilling) { RenderWindow(); } };
            bar.Controls.Add(cboWindowApp);

            var lblWindowSort = new Label();
            lblWindowSort.Text = "排序";
            lblWindowSort.AutoSize = true;
            lblWindowSort.ForeColor = Color.FromArgb(17, 17, 17);
            lblWindowSort.Margin = new Padding(0, 8, 6, 0);
            bar.Controls.Add(lblWindowSort);

            cboWindowSort = new ComboBox();
            cboWindowSort.DropDownStyle = ComboBoxStyle.DropDownList;
            cboWindowSort.Width = 150;
            cboWindowSort.Items.Add("时间 新→旧");
            cboWindowSort.Items.Add("占用 大→小");
            cboWindowSort.SelectedIndex = 0;
            cboWindowSort.Margin = new Padding(0, 5, 16, 0);
            cboWindowSort.SelectedIndexChanged += delegate { RenderWindow(); };
            bar.Controls.Add(cboWindowSort);

            lblWindowHead = new Label();
            lblWindowHead.Text = "判定口径：窗口占用 + 预留输出 ≥ 1,048,576 即被上游拒绝（缓存命中同样占窗口）；窗口占用 = 非缓存输入 + 缓存读取 + 缓存写入（Codex 已把含缓存的 input 归一，不重复计入）。";
            lblWindowHead.AutoSize = false;
            lblWindowHead.Dock = DockStyle.Fill;
            lblWindowHead.TextAlign = ContentAlignment.MiddleLeft;
            lblWindowHead.ForeColor = Color.DimGray;
            layout.Controls.Add(bar, 0, 0);
            layout.Controls.Add(lblWindowHead, 0, 2);

            lblWindowAlert = new Label();
            lblWindowAlert.AutoSize = false;
            lblWindowAlert.Dock = DockStyle.Fill;
            lblWindowAlert.TextAlign = ContentAlignment.MiddleLeft;
            lblWindowAlert.ForeColor = Color.DimGray;
            lblWindowAlert.Text = "越线预警：等待查询结果。";
            layout.Controls.Add(lblWindowAlert, 0, 1);

            lblWindowCaption = CaptionLabel("单次请求窗口占用（应用：全部应用；排序：时间 新→旧；最多 300 条/应用）");
            layout.Controls.Add(lblWindowCaption, 0, 3);

            gridWindows = new DataGridView();
            gridWindows.Dock = DockStyle.Fill;
            StyleGrid(gridWindows);
            AddColumnTo(gridWindows, "when", "时间（本机）", 190);
            AddColumnTo(gridWindows, "session", "对话名称", 220);
            AddColumnTo(gridWindows, "app", "应用", 110);
            AddColumnTo(gridWindows, "reqmodel", "请求模型", 150);
            AddColumnTo(gridWindows, "model", "模型（实际）", 180);
            AddColumnTo(gridWindows, "occupancy", "窗口占用", 110);
            AddColumnTo(gridWindows, "delta", "单轮增量", 120);
            AddColumnTo(gridWindows, "remain", "距 1,048,576 余量", 150);
            AddColumnTo(gridWindows, "rate", "窗口占用率", 110);
            AddColumnTo(gridWindows, "ceiling", "按当次预留值推算的安全输入上限（64K / 128K）", 470);
            AddColumnTo(gridWindows, "room", "按预留推算余量", 150);
            AddColumnTo(gridWindows, "verdict", "该假设下判定", 110);
            AddColumnTo(gridWindows, "out", "输出 tokens", 110);
            AddColumnTo(gridWindows, "fresh", "非缓存输入", 110);
            AddColumnTo(gridWindows, "cached", "缓存读取", 110);
            AddColumnTo(gridWindows, "created", "缓存写入", 100);
            AddColumnTo(gridWindows, "status", "状态", 70);
            layout.Controls.Add(gridWindows, 0, 4);

            layout.Controls.Add(CaptionLabel("被上游拒绝的请求（超窗口，数据从报错文本解析）"), 0, 5);

            gridRejects = new DataGridView();
            gridRejects.Dock = DockStyle.Fill;
            StyleGrid(gridRejects);
            AddColumnTo(gridRejects, "when", "时间（本机）", 190);
            AddColumnTo(gridRejects, "session", "对话名称", 220);
            AddColumnTo(gridRejects, "app", "应用", 110);
            AddColumnTo(gridRejects, "model", "模型", 150);
            AddColumnTo(gridRejects, "limit", "上游限值", 110);
            AddColumnTo(gridRejects, "total", "请求总量", 110);
            AddColumnTo(gridRejects, "msgs", "消息部分", 110);
            AddColumnTo(gridRejects, "comp", "预留输出", 110);
            AddColumnTo(gridRejects, "over", "超出", 90);
            AddColumnTo(gridRejects, "raw", "上游原文", 620);
            layout.Controls.Add(gridRejects, 0, 6);

            txtWindowSummary = new TextBox();
            txtWindowSummary.Dock = DockStyle.Fill;
            txtWindowSummary.Multiline = true;
            txtWindowSummary.ReadOnly = true;
            txtWindowSummary.ScrollBars = ScrollBars.Vertical;
            txtWindowSummary.WordWrap = false;
            txtWindowSummary.BackColor = Color.White;
            txtWindowSummary.ForeColor = Color.FromArgb(17, 17, 17);
            txtWindowSummary.BorderStyle = BorderStyle.FixedSingle;
            txtWindowSummary.Text = "";
            layout.Controls.Add(txtWindowSummary, 0, 7);

            page.Controls.Add(layout);
            return page;
        }

        private long WindowReserveValue(Snapshot snap)
        {
            int mode = cboWindowReserve == null ? 0 : cboWindowReserve.SelectedIndex;
            if (mode == 1) { return 32768L; }
            if (mode == 2) { return 64000L; }
            if (mode == 3) { return 131072L; }
            if (snap != null && snap.Rejects.Count > 0 && snap.Rejects[0].Completion > 0)
            {
                return snap.Rejects[0].Completion;
            }
            return 64000L;
        }

        private void FitQuotaNoteWidth(TabPage page)
        {
            if (tabs == null) { return; }
            int width = tabs.ClientSize.Width - 62;
            if (width < 420) { width = 420; }
            if (lblLeftNote == null) { return; }
            if (Math.Abs(lblLeftNote.MaximumSize.Width - width) < 24) { return; }
            Size fix = new Size(width, 0);
            lblLeftNote.MaximumSize = fix;
            if (lblTop3Note != null) { lblTop3Note.MaximumSize = fix; }
            if (lblQuotaWarn != null) { lblQuotaWarn.MaximumSize = fix; }
        }

        private void FitQuotaColumns()
        {
            if (quotaGrid == null || quotaGrid.ColumnStyles.Count < 5) { return; }
            int need = 0;
            using (Graphics g = quotaGrid.CreateGraphics())
            {
                for (int i = 0; i < 3; i++)
                {
                    if (barTexts[i] == null) { continue; }
                    int w = TextRenderer.MeasureText(g, barTexts[i].Text, barTexts[i].Font).Width;
                    if (w > need) { need = w; }
                }
            }
            float target = need + 26F;
            if (target > 220F) { quotaGrid.ColumnStyles[2].Width = target; }
            using (Graphics g2 = quotaGrid.CreateGraphics())
            {
                need = 0;
                for (int i = 0; i < 3; i++)
                {
                    if (barResets[i] == null) { continue; }
                    int w = TextRenderer.MeasureText(g2, barResets[i].Text, barResets[i].Font).Width;
                    if (w > need) { need = w; }
                }
            }
            target = need + 26F;
            if (target > 330F) { quotaGrid.ColumnStyles[3].Width = target; }
            using (Graphics g3 = quotaGrid.CreateGraphics())
            {
                need = 0;
                for (int i = 0; i < 3; i++)
                {
                    if (barTokens[i] == null) { continue; }
                    int w = TextRenderer.MeasureText(g3, barTokens[i].Text, barTokens[i].Font).Width;
                    if (w > need) { need = w; }
                }
            }
            target = need + 26F;
            quotaGrid.ColumnStyles[4].SizeType = SizeType.Absolute;
            quotaGrid.ColumnStyles[4].Width = Math.Max(240F, target);
        }

        private void RenderConn(Snapshot snap)
        {
            if (gridConn == null) { return; }

            string title = "最近 10 次请求连通性（成功 = HTTP 200，最新一条在最上面；「思考」列：Codex 取会话日志档位、Claude 取本地档位标注）　—　Codex 的耗时由 Codex 会话日志推算（带 ≈）；「开启一致(x)」需要官方 reasoning_effort 才能双源核对，v2 接口已不再提供，因此现在多显示为「开启(日志x)」；首字延迟 Codex 侧无数据；新增「请求体」（token，≥1000 用 K）与「缓存命中率」两列（失败行无 token 显示 --）";
            gridConn.Rows.Clear();
            if (snap.Conn.Count == 0)
            {
                lblConnSummary.Text = title + "　—　暂无可读记录（本机未发现 CC S / Codex / OpenCode 桌面版请求；可在「控制台日志」页导入网页导出的 JSON/CSV 作为上游基准；仅 API 密钥只能查云端额度与官方用量）。";
                lblConnSummary.ForeColor = Color.DimGray;
                return;
            }

            string claudeLevelTag = Loader.ConfigValue("claudeThinkingLevel").Trim();
            int ok = 0;
            int fail = 0;
            int seq = 0;
            foreach (ConnRow row in snap.Conn)
            {
                if (seq >= 10) { break; }   // 表格只列最新 10 条（缓存检测用更深采样）
                seq++;
                bool good = row.Ok;
                if (good) { ok++; } else { fail++; }

                string verdict = good ? "成功 200" : (row.Status.Length > 0 ? "失败 " + row.Status : "失败");
                int latencyTier = DurationTier(row.Latency);
                Color latencyTone = TierTone(latencyTier);
                string latencyText = DurationText(row.Latency, latencyTier);
                if (row.LatencyApprox && row.Latency > 0) { latencyText = "≈" + latencyText; }
                int ttftTier = DurationTier(row.FirstToken);
                Color ttftTone = TierTone(ttftTier);
                string ttftText = DurationText(row.FirstToken, ttftTier);
                // 失败轮次（429/5xx）没有 token 用量：思考档位无从判断，显示 -- 而不是红字“无记录”
                bool noUsage = row.InTokens <= 0 && row.OutTokens <= 0;
                string thinkText = row.Think.Length == 0 ? (noUsage ? "--" : "无记录") : row.Think;
                Color thinkTone;
                if (noUsage && row.Think.Length == 0) { thinkTone = TierIdle; }
                else if (row.ThinkTier == 1) { thinkTone = TierGreen; }
                else if (row.ThinkTier == 2) { thinkTone = TierYellow; }
                else { thinkTone = TierRed; }

                // 上游（官方 CSV）与本地日志（Codex 会话日志）双源核对
                string upstreamLevel = LevelOf(thinkText);
                if (upstreamLevel.Length > 0 && row.LogEffort.Length > 0)
                {
                    if (string.Equals(upstreamLevel, row.LogEffort, StringComparison.OrdinalIgnoreCase))
                    {
                        thinkText = "开启一致(" + row.LogEffort + ")";
                    }
                    else
                    {
                        thinkText = "不一致(上游" + upstreamLevel + "/日志" + row.LogEffort + ")";
                        thinkTone = TierOrange;
                    }
                }
                else if (upstreamLevel.Length == 0 && row.LogEffort.Length > 0)
                {
                    // v2 用量接口按日聚合、没有 reasoning_effort：Codex 行直接用本地会话日志档位显示
                    thinkText = "开启(日志" + row.LogEffort + ")";
                    thinkTone = TierGreen;
                }

                // Claude 侧拿不到档位：用客户端标注（如 Max）替换“未标注”
                if (claudeLevelTag.Length > 0
                    && row.AppType != null && row.AppType.StartsWith("claude", StringComparison.OrdinalIgnoreCase)
                    && thinkText.IndexOf("未标注", StringComparison.Ordinal) >= 0)
                {
                    thinkText = thinkText.Replace("未标注", claudeLevelTag);
                }

                string endpointText = !string.IsNullOrEmpty(row.Endpoint)
                    ? row.Endpoint
                    : (row.AppType != null && row.AppType.StartsWith("claude", StringComparison.OrdinalIgnoreCase)
                        ? "/inference/go/openai/v1/chat/completions"
                        : (row.AppType == "codex" ? "/inference/go/openai/v1/responses"
                            : (row.AppType == "opencode-desktop" ? "opencode zen（桌面版本机库）" : "--")));
                double hitPct = ConnHitPct(row);
                string hitText = hitPct < 0 ? "--" : hitPct.ToString("0.0", CultureInfo.InvariantCulture) + "%";
                string bodyText = BodyText(ConnBodyTokens(row));
                string billedText = BodyText(ConnBilledTokens(row));
                Color hitTone = hitPct < 0 ? TierIdle : RateBandColor(hitPct);
                int index = gridConn.Rows.Add(
                    seq.ToString(CultureInfo.InvariantCulture),
                    row.Stamp,
                    row.AppLabel,
                    endpointText,
                    Loader.SessionText(row.Session),
                    row.RequestModel,
                    row.ActualModel,
                    thinkText,
                    bodyText,
                    billedText,
                    hitText,
                    row.Status.Length == 0 ? "--" : row.Status,
                    verdict,
                    latencyText,
                    ttftText,
                    row.Streaming ? "是" : "否",
                    row.ErrorHead);
                // 黑夜底色 7 列：思考(7) / 请求体(8) / 缓存命中率(9) / HTTP状态(10) / 结果(11) / 端到端耗时(12) / 首字延迟TTFT(13)
                for (int status = 7; status <= 14; status++)
                {
                    ApplyStatusCell(gridConn.Rows[index].Cells[status]);
                }
                Color stateTone = good ? TierGreen : TierRed;
                gridConn.Rows[index].Cells[7].Style.ForeColor = thinkTone;
                gridConn.Rows[index].Cells[7].Style.SelectionForeColor = thinkTone;
                gridConn.Rows[index].Cells[7].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                gridConn.Rows[index].Cells[8].Style.ForeColor = DarkText;
                gridConn.Rows[index].Cells[8].Style.SelectionForeColor = DarkText;
                gridConn.Rows[index].Cells[9].Style.ForeColor = DarkText;
                gridConn.Rows[index].Cells[9].Style.SelectionForeColor = DarkText;
                gridConn.Rows[index].Cells[10].Style.ForeColor = hitTone;
                gridConn.Rows[index].Cells[10].Style.SelectionForeColor = hitTone;
                gridConn.Rows[index].Cells[10].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                gridConn.Rows[index].Cells[11].Style.ForeColor = stateTone;
                gridConn.Rows[index].Cells[11].Style.SelectionForeColor = stateTone;
                gridConn.Rows[index].Cells[12].Style.ForeColor = stateTone;
                gridConn.Rows[index].Cells[12].Style.SelectionForeColor = stateTone;
                gridConn.Rows[index].Cells[12].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                gridConn.Rows[index].Cells[13].Style.ForeColor = latencyTone;
                gridConn.Rows[index].Cells[13].Style.SelectionForeColor = latencyTone;
                gridConn.Rows[index].Cells[14].Style.ForeColor = ttftTone;
                gridConn.Rows[index].Cells[14].Style.SelectionForeColor = ttftTone;
                if (row.Latency > 0)
                {
                    gridConn.Rows[index].Cells[13].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                }
                if (row.FirstToken > 0)
                {
                    gridConn.Rows[index].Cells[14].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                }
                if (row.Latency >= 50000)
                {
                    gridConn.Rows[index].Cells[13].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                }
                if (row.FirstToken >= 50000)
                {
                    gridConn.Rows[index].Cells[14].Style.Font = new Font(gridConn.Font, FontStyle.Bold);
                }
                if (!good)
                {
                    Color failTint = Color.FromArgb(255, 240, 240);
                    gridConn.Rows[index].DefaultCellStyle.BackColor = failTint;
                    gridConn.Rows[index].DefaultCellStyle.SelectionBackColor = Color.FromArgb(255, 226, 226);
                }
            }

            ConnRow latest = snap.Conn[0];
            string latestText = latest.Ok ? "成功 200" : ("失败 " + (latest.Status.Length > 0 ? latest.Status : ""));
            string time = latest.Stamp.Length >= 8 ? latest.Stamp.Substring(latest.Stamp.Length - 8) : latest.Stamp;
            string cloudBlock = "";
            foreach (ConnRow recent in snap.Conn)
            {
                if (recent.AppType != "claude-desktop") { continue; }
                string err = recent.ErrorHead ?? "";
                if (err.IndexOf("requires Global regions", StringComparison.OrdinalIgnoreCase) >= 0
                    || err.IndexOf("Select Global", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    cloudBlock = "　｜　Claude 阻断：本地网关已通，但当前工作区 Privacy 未选择 Global";
                }
                break;
            }
            lblConnSummary.Text = string.Format("{0}　—　近 {1} 次：成功 {2} / 失败 {3}；最近一次 {4} {5}（{6}）{7}",
                title, snap.Conn.Count, ok, fail, time, latestText, latest.ActualModel, cloudBlock);
            lblConnSummary.ForeColor = (fail == 0 && cloudBlock.Length == 0) ? DeepGreen : Color.Firebrick;
        }

        private static string LevelOf(string thinkText)
        {
            if (string.IsNullOrEmpty(thinkText)) { return ""; }
            int open = thinkText.IndexOf('(');
            int close = thinkText.IndexOf(')', open + 1);
            if (open < 0 || close < 0) { return ""; }
            string inner = thinkText.Substring(open + 1, close - open - 1).Trim();
            if (inner == "xhigh" || inner == "high" || inner == "medium" || inner == "low") { return inner; }
            if (inner.StartsWith("xhigh", StringComparison.Ordinal)) { return "xhigh"; }
            if (inner.StartsWith("high", StringComparison.Ordinal)) { return "high"; }
            if (inner.StartsWith("medium", StringComparison.Ordinal)) { return "medium"; }
            if (inner.StartsWith("low", StringComparison.Ordinal)) { return "low"; }
            return "";
        }

        private static void MarkAlertCell(DataGridViewCell cell, Color fill)
        {
            if (cell == null) { return; }
            cell.Style.ForeColor = Color.Firebrick;
            cell.Style.SelectionForeColor = Color.Firebrick;
            Font baseFont = cell.DataGridView == null ? Control.DefaultFont : cell.DataGridView.Font;
            cell.Style.Font = new Font(baseFont, FontStyle.Bold);
            if (fill != Color.Empty)
            {
                cell.Style.BackColor = fill;
                cell.Style.SelectionBackColor = fill;
            }
        }

        private void ComputeWindowDeltas(List<WindowRow> rows)
        {
            if (rows == null) { return; }
            var groups = new Dictionary<string, List<WindowRow>>();
            foreach (WindowRow row in rows)
            {
                row.Delta = -1;
                if (string.IsNullOrEmpty(row.Session)) { continue; }
                string key = row.AppType + "|" + row.Session;
                List<WindowRow> bucket;
                if (!groups.TryGetValue(key, out bucket))
                {
                    bucket = new List<WindowRow>();
                    groups[key] = bucket;
                }
                bucket.Add(row);
            }
            foreach (KeyValuePair<string, List<WindowRow>> pair in groups)
            {
                List<WindowRow> bucket = pair.Value;
                bucket.Sort(delegate (WindowRow a, WindowRow b) { return string.CompareOrdinal(a.Stamp, b.Stamp); });
                for (int i = 1; i < bucket.Count; i++)
                {
                    long step = bucket[i].Occupancy - bucket[i - 1].Occupancy;
                    bucket[i].Delta = step < 0 ? 0 : step;
                }
            }
        }

        private const int WindowDisplayCap = 300;

        private static readonly Comparison<WindowRow> WindowSortByTime = delegate (WindowRow a, WindowRow b)
        {
            int cmp = string.CompareOrdinal(b.Stamp, a.Stamp);
            if (cmp != 0) { return cmp; }
            return b.Occupancy.CompareTo(a.Occupancy);
        };

        private static readonly Comparison<WindowRow> WindowSortByOccupancy = delegate (WindowRow a, WindowRow b)
        {
            int cmp = b.Occupancy.CompareTo(a.Occupancy);
            if (cmp != 0) { return cmp; }
            return string.CompareOrdinal(b.Stamp, a.Stamp);
        };

        private string WindowAppFilter()
        {
            if (cboWindowApp == null || cboWindowApp.SelectedIndex <= 0) { return ""; }
            return Convert.ToString(cboWindowApp.SelectedItem);
        }

        private static bool HasWindowApp(Snapshot snap, string label)
        {
            foreach (WindowRow row in snap.Windows)
            {
                if (row.AppLabel == label) { return true; }
            }
            foreach (RejectRow row in snap.Rejects)
            {
                if (row.AppLabel == label) { return true; }
            }
            return false;
        }

        private static List<string> AppLabelsOf(Snapshot snap)
        {
            var labels = new List<string>();
            foreach (CallRow row in snap.Calls)
            {
                if (!string.IsNullOrEmpty(row.AppLabel) && !labels.Contains(row.AppLabel)) { labels.Add(row.AppLabel); }
            }
            labels.Sort();
            return labels;
        }

        private void RefreshCallsAppFilter(Snapshot snap)
        {
            if (cboCallsApp == null || snap == null) { return; }
            string keep = cboCallsApp.SelectedIndex <= 0 ? "" : Convert.ToString(cboCallsApp.SelectedItem);
            callsAppFilling = true;
            try
            {
                cboCallsApp.Items.Clear();
                cboCallsApp.Items.Add("全部应用");
                foreach (string item in AppLabelsOf(snap)) { cboCallsApp.Items.Add(item); }
                int index = 0;
                if (keep.Length > 0)
                {
                    int found = cboCallsApp.Items.IndexOf(keep);
                    if (found >= 0) { index = found; }
                }
                cboCallsApp.SelectedIndex = index;
            }
            finally
            {
                callsAppFilling = false;
            }
        }

        private void RefreshCacheAppFilter(Snapshot snap)
        {
            if (cboCacheApp == null || snap == null) { return; }
            string keep = cboCacheApp.SelectedIndex <= 0 ? "" : Convert.ToString(cboCacheApp.SelectedItem);
            cacheAppFilling = true;
            try
            {
                cboCacheApp.Items.Clear();
                cboCacheApp.Items.Add("全部应用");
                foreach (string item in AppLabelsOf(snap)) { cboCacheApp.Items.Add(item); }
                int index = 0;
                if (keep.Length > 0)
                {
                    int found = cboCacheApp.Items.IndexOf(keep);
                    if (found >= 0) { index = found; }
                }
                cboCacheApp.SelectedIndex = index;
            }
            finally
            {
                cacheAppFilling = false;
            }
        }

        private string CallsAppFilter()
        {
            if (cboCallsApp == null || cboCallsApp.SelectedIndex <= 0) { return ""; }
            return Convert.ToString(cboCallsApp.SelectedItem);
        }

        private string CacheAppFilter()
        {
            if (cboCacheApp == null || cboCacheApp.SelectedIndex <= 0) { return ""; }
            return Convert.ToString(cboCacheApp.SelectedItem);
        }

        private void RefreshWindowAppFilter(Snapshot snap)
        {
            if (cboWindowApp == null || snap == null) { return; }
            string keep = WindowAppFilter();
            var labels = new List<string>();
            foreach (string known in new string[] { "Codex", "Claude 桌面版", "Claude Code" })
            {
                if (!labels.Contains(known) && HasWindowApp(snap, known)) { labels.Add(known); }
            }
            foreach (WindowRow row in snap.Windows)
            {
                if (!string.IsNullOrEmpty(row.AppLabel) && !labels.Contains(row.AppLabel)) { labels.Add(row.AppLabel); }
            }
            foreach (RejectRow row in snap.Rejects)
            {
                if (!string.IsNullOrEmpty(row.AppLabel) && !labels.Contains(row.AppLabel)) { labels.Add(row.AppLabel); }
            }

            windowAppFilling = true;
            try
            {
                cboWindowApp.Items.Clear();
                cboWindowApp.Items.Add("全部应用");
                foreach (string label in labels) { cboWindowApp.Items.Add(label); }
                int index = 0;
                if (keep.Length > 0)
                {
                    int found = cboWindowApp.Items.IndexOf(keep);
                    if (found >= 0) { index = found; }
                }
                cboWindowApp.SelectedIndex = index;
            }
            finally
            {
                windowAppFilling = false;
            }
        }

        private void RenderWindow()
        {
            if (gridWindows == null) { return; }
            gridWindows.Rows.Clear();
            if (gridRejects == null) { return; }
            gridRejects.Rows.Clear();

            if (lastSnap == null)
            {
                if (txtWindowSummary != null) { txtWindowSummary.Text = "还没有查询结果，请先点“刷新查询”。"; }
                return;
            }

            Snapshot snap = lastSnap;
            long reserve = WindowReserveValue(snap);
            string reserveText = reserve.ToString("N0", CultureInfo.InvariantCulture);
            if (gridWindows.Columns.Contains("room"))
            {
                gridWindows.Columns["room"].HeaderText = "按预留 " + reserveText + " 推算余量";
            }

            ComputeWindowDeltas(snap.Windows);
            RefreshWindowAppFilter(snap);
            string appFilter = WindowAppFilter();
            string appText = appFilter.Length == 0 ? "全部应用" : appFilter;
            int windowSortMode = cboWindowSort == null ? 0 : cboWindowSort.SelectedIndex;
            string sortText = windowSortMode == 0 ? "时间 新→旧" : "占用 大→小";
            var rows = new List<WindowRow>();
            foreach (WindowRow item in snap.Windows)
            {
                if (appFilter.Length > 0 && item.AppLabel != appFilter) { continue; }
                rows.Add(item);
            }
            rows.Sort(windowSortMode == 0 ? WindowSortByTime : WindowSortByOccupancy);

            long deltaOver = 0;
            long deltaMax = 0;
            string deltaMaxWhere = "";
            long occWarn = 0;
            long occNear = 0;
            long occMax = 0;
            string occMaxWhere = "";

            int shown = 0;
            foreach (WindowRow row in rows)
            {
                long room = ContextWindow - reserve - row.Occupancy;
                bool fits = room >= 0;
                if (row.Delta >= WindowDeltaWarn)
                {
                    deltaOver++;
                    if (row.Delta > deltaMax)
                    {
                        deltaMax = row.Delta;
                        deltaMaxWhere = row.Stamp + " · " + Loader.SessionText(row.Session);
                    }
                }
                if (row.Occupancy >= WindowOccWarn) { occWarn++; }
                if (row.Occupancy >= WindowSafe128) { occNear++; }
                if (row.Occupancy > occMax)
                {
                    occMax = row.Occupancy;
                    occMaxWhere = row.Stamp + " · " + Loader.SessionText(row.Session);
                }
                if (shown >= WindowDisplayCap) { continue; }
                shown++;
                int index = gridWindows.Rows.Add(
                    row.Stamp,
                    Loader.SessionText(row.Session),
                    row.AppLabel,
                    row.RequestModel,
                    row.ActualModel,
                    row.Occupancy.ToString("N0", CultureInfo.InvariantCulture),
                    row.Delta < 0 ? "--" : row.Delta.ToString("N0", CultureInfo.InvariantCulture),
                    row.Remain.ToString("N0", CultureInfo.InvariantCulture),
                    WindowRateText(row.Occupancy),
                    WindowCeilingText(row.Occupancy),
                    room.ToString("N0", CultureInfo.InvariantCulture),
                    fits ? "通过" : "会被拒",
                    row.OutTokens.ToString("N0", CultureInfo.InvariantCulture),
                    row.Input.ToString("N0", CultureInfo.InvariantCulture),
                    row.CacheRead.ToString("N0", CultureInfo.InvariantCulture),
                    row.CacheCreate.ToString("N0", CultureInfo.InvariantCulture),
                    row.Status);

                double rate = WindowRate(row.Occupancy);
                Color tone;
                if (rate < 0) { tone = Color.DimGray; }
                else if (rate >= 95.0) { tone = Color.Firebrick; }
                else if (rate >= 80.0) { tone = Color.DarkGoldenrod; }
                else { tone = DeepGreen; }
                gridWindows.Rows[index].Cells[8].Style.ForeColor = tone;
                gridWindows.Rows[index].Cells[8].Style.Font = new Font(gridWindows.Font, FontStyle.Bold);

                Color fitTone = fits ? DeepGreen : Color.Firebrick;
                gridWindows.Rows[index].Cells[10].Style.ForeColor = fitTone;
                gridWindows.Rows[index].Cells[11].Style.ForeColor = fitTone;
                gridWindows.Rows[index].Cells[11].Style.Font = new Font(gridWindows.Font, FontStyle.Bold);
                Color ceilTone = WindowCeilingTone(row.Occupancy);
                gridWindows.Rows[index].Cells[9].Style.ForeColor = ceilTone;
                gridWindows.Rows[index].Cells[9].Style.Font = new Font(gridWindows.Font, FontStyle.Bold);

                if (row.Occupancy >= WindowSafe128)
                {
                    MarkAlertCell(gridWindows.Rows[index].Cells[5], Color.FromArgb(255, 226, 226));
                }
                else if (row.Occupancy >= WindowOccWarn)
                {
                    MarkAlertCell(gridWindows.Rows[index].Cells[5], Color.Empty);
                }
                if (row.Delta >= WindowDeltaWarn)
                {
                    MarkAlertCell(gridWindows.Rows[index].Cells[6], Color.Empty);
                }
            }

            if (lblWindowCaption != null)
            {
                lblWindowCaption.Text = string.Format("单次请求窗口占用（应用：{0}；排序：{1}；匹配 {2} 条，显示前 {3} 条；源数据每应用最多 {4} 条）",
                    appText, sortText, rows.Count, shown, WindowDisplayCap);
            }

            if (lblWindowAlert != null)
            {
                if (deltaOver > 0 || occNear > 0 || occWarn > 0)
                {
                    var alert = new StringBuilder();
                    alert.Append("越线预警（应用：" + appText + "）：");
                    alert.Append(string.Format("单轮增量 ≥ {0} 的有 {1} 条（最大 {2}",
                        WindowDeltaWarn.ToString("N0", CultureInfo.InvariantCulture),
                        deltaOver.ToString(CultureInfo.InvariantCulture),
                        deltaMax.ToString("N0", CultureInfo.InvariantCulture)));
                    if (deltaOver > 0) { alert.Append("，出现在 " + deltaMaxWhere); }
                    alert.Append(string.Format("）；占用 ≥ {0}（128K 预留安全线）的有 {1} 条；占用 ≥ {2} 的有 {3} 条（最大 {4}",
                        WindowSafe128.ToString("N0", CultureInfo.InvariantCulture),
                        occNear.ToString(CultureInfo.InvariantCulture),
                        WindowOccWarn.ToString("N0", CultureInfo.InvariantCulture),
                        occWarn.ToString(CultureInfo.InvariantCulture),
                        occMax.ToString("N0", CultureInfo.InvariantCulture)));
                    if (occMax > 0) { alert.Append("，出现在 " + occMaxWhere); }
                    alert.Append("）。单轮增量过大 = 某一轮工具读入太多内容，可能赶在自动压缩之前越过安全输入线。");
                    lblWindowAlert.Text = alert.ToString();
                    lblWindowAlert.ForeColor = (occNear > 0 || deltaOver > 0) ? Color.Firebrick : Color.DarkGoldenrod;
                }
                else
                {
                    lblWindowAlert.Text = string.Format("越线预警（应用：{0}）：本区间没有单轮灌入过大或逼近安全线的请求。单轮增量警戒 {1}；占用警戒 {2}；128K 预留安全线 {3}；自动压缩实际触发点约 {4}；64K 预留下单轮余量 {5}。",
                        appText,
                        WindowDeltaWarn.ToString("N0", CultureInfo.InvariantCulture),
                        WindowOccWarn.ToString("N0", CultureInfo.InvariantCulture),
                        WindowSafe128.ToString("N0", CultureInfo.InvariantCulture),
                        WindowCompactPoint.ToString("N0", CultureInfo.InvariantCulture),
                        (WindowSafe64 - WindowCompactPoint).ToString("N0", CultureInfo.InvariantCulture));
                    lblWindowAlert.ForeColor = DeepGreen;
                }
            }

            foreach (RejectRow row in snap.Rejects)
            {
                if (appFilter.Length > 0 && row.AppLabel != appFilter) { continue; }
                int index = gridRejects.Rows.Add(
                    row.Stamp,
                    Loader.SessionText(row.Session),
                    row.AppLabel,
                    row.Model,
                    row.Limit.ToString("N0", CultureInfo.InvariantCulture),
                    row.Total.ToString("N0", CultureInfo.InvariantCulture),
                    row.Input.ToString("N0", CultureInfo.InvariantCulture),
                    row.Completion.ToString("N0", CultureInfo.InvariantCulture),
                    row.Over.ToString("N0", CultureInfo.InvariantCulture),
                    row.Raw);
                gridRejects.Rows[index].Cells[8].Style.ForeColor = Color.Firebrick;
                gridRejects.Rows[index].Cells[8].Style.Font = new Font(gridRejects.Font, FontStyle.Bold);
            }

            var text = new StringBuilder();
            text.AppendLine("口径：上下文窗口 = 1,048,576（1024×1024）；判定对象是「单个请求」的输入 + 预留输出，与会话累计无关。");
            text.AppendLine(string.Format("当前筛选：应用 = {0}；排序 = {1}；本轮匹配 {2} 条，表格显示前 {3} 条。",
                appText, sortText, rows.Count, shown));
            text.AppendLine(string.Format("本次区间（{0} 起）：{1} 次请求有窗口占用记录；最大单次占用 {2}（占窗口 {3}，余量 {4}）；占用 ≥ 95%（{5}）的有 {6} 条。",
                snap.SinceText,
                snap.WindowRequests.ToString(CultureInfo.InvariantCulture),
                snap.WindowMax.ToString("N0", CultureInfo.InvariantCulture),
                WindowRateText(snap.WindowMax),
                (ContextWindow - snap.WindowMax).ToString("N0", CultureInfo.InvariantCulture),
                (ContextWindow * 95 / 100).ToString("N0", CultureInfo.InvariantCulture),
                snap.WindowOver95.ToString(CultureInfo.InvariantCulture)));

            if (snap.Rejects.Count > 0)
            {
                RejectRow worst = snap.Rejects[0];
                foreach (RejectRow row in snap.Rejects)
                {
                    if (row.Total > worst.Total) { worst = row; }
                }
                text.AppendLine(string.Format("被拒请求：{0} 条；最大一条 {1}，{2} 条消息 + {3} 预留输出 = {4}，超出 {5}。",
                    snap.Rejects.Count.ToString(CultureInfo.InvariantCulture),
                    worst.Stamp,
                    worst.Input.ToString("N0", CultureInfo.InvariantCulture),
                    worst.Completion.ToString("N0", CultureInfo.InvariantCulture),
                    worst.Total.ToString("N0", CultureInfo.InvariantCulture),
                    worst.Over.ToString("N0", CultureInfo.InvariantCulture)));
            }
            else
            {
                text.AppendLine("被拒请求：0 条（本区间没有超窗口被拒记录）。");
            }
            text.AppendLine("按预留推算余量 = 1,048,576 − 预留输出 − 窗口占用；负值（红色）表示在那个预留值下这条请求会被上游拒。");
            text.AppendLine(string.Format("安全输入上限 = 1,048,576 − 当次预留值。本页固定并列两档：64K 预留时上限 {0}，128K 预留时上限 {1}；单元格里的“余”= 上限 − 该行窗口占用，为负即那条请求在那个预留下会被上游拒。",
                (ContextWindow - 64000L).ToString("N0", CultureInfo.InvariantCulture),
                (ContextWindow - 131072L).ToString("N0", CultureInfo.InvariantCulture)));
            int failAll = reserve == 32768L ? snap.WindowFail32K
                : (reserve == 64000L ? snap.WindowFail64K
                : (reserve == 131072L ? snap.WindowFail128K : -1));
            if (failAll >= 0)
            {
                text.AppendLine(string.Format("在预留 {0} 的假设下：本区间 {1} 条请求会被上游拒绝（区间内共 {2} 条有占用记录）。",
                    reserveText,
                    failAll.ToString(CultureInfo.InvariantCulture),
                    snap.WindowRequests.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                text.AppendLine("在预留 " + reserveText + " 的假设下：该值不在标准档位内，未统计全量条数（只看得到前 300 条的判定列）。");
            }
            if ((cboWindowReserve == null ? 0 : cboWindowReserve.SelectedIndex) == 0)
            {
                text.AppendLine(snap.Rejects.Count > 0
                    ? "自动取值来源：最近一条被拒记录的预留输出 " + reserveText + "。"
                    : "自动取值来源：本区间没有被拒记录，按 64,000 估算。");
            }
            text.AppendLine(string.Format("参考：三档预留值下的被拒条数 —— 32K 预留 {0} 条，64K 预留 {1} 条，128K 预留 {2} 条（预留越大，留给输入的窗口越小）。",
                snap.WindowFail32K.ToString(CultureInfo.InvariantCulture),
                snap.WindowFail64K.ToString(CultureInfo.InvariantCulture),
                snap.WindowFail128K.ToString(CultureInfo.InvariantCulture)));
            text.AppendLine(string.Format("Claude 侧实测（2026.09.19）：窗口 = {0}，是客户端默认解析值——新会话、旧会话、重启后实测一致，不需逐会话设置。",
                WindowThreshold.ToString("N0", CultureInfo.InvariantCulture)));
            text.AppendLine(string.Format("自动压缩实际触发点 ≈ {0}（= 窗口 {1} − Autocompact buffer {2}，/context 面板可见）。",
                WindowCompactPoint.ToString("N0", CultureInfo.InvariantCulture),
                WindowThreshold.ToString("N0", CultureInfo.InvariantCulture),
                WindowCompactBuffer.ToString("N0", CultureInfo.InvariantCulture)));
            text.AppendLine(string.Format("单轮增量安全线：128K 预留下安全输入上限 {0}，减去触发点 {1}，得 {2}——单轮新增超过这条线就可能赶在自动压缩之前越过安全线。",
                WindowSafe128.ToString("N0", CultureInfo.InvariantCulture),
                WindowCompactPoint.ToString("N0", CultureInfo.InvariantCulture),
                (WindowSafe128 - WindowCompactPoint).ToString("N0", CultureInfo.InvariantCulture)));
            text.AppendLine(string.Format("对照：64K 预留时安全输入上限 {0}（单轮余量 {1}）。换算成文件大小（粗略）：代码 / 英文文本约 250KB 以内，中文文本约 100KB 以内；超过就分段读。",
                WindowSafe64.ToString("N0", CultureInfo.InvariantCulture),
                (WindowSafe64 - WindowCompactPoint).ToString("N0", CultureInfo.InvariantCulture)));
            text.AppendLine("阈值救不了的情况：恢复一个从未压缩过的重会话——历史已在上下文里，第一个请求就会带着它出去；打开这类会话请先 /compact 再干活。");
            text.AppendLine("Codex 侧：config.toml 的 model_context_window = 1,048,576；Codex 上报的 model_context_window = 996,147（= 95%），压缩阈值 = " + WindowSoftLimit.ToString("N0", CultureInfo.InvariantCulture) + "。");
            text.AppendLine("数据来源：CC Switch 数据库 proxy_request_logs。被拒请求的 input_tokens 记为 0，真实尺寸只能从报错文本解析，因此单独一栏列出。");
            text.AppendLine("提示：880k 是客户端默认值，一般不用手动设；只有 /context 里窗口不是 880k 时才需要 /autocompact 880000。看到 Context 到 ~85% 就主动 /compact 作双保险。");
            txtWindowSummary.Text = text.ToString();
        }
        private TabPage BuildConsoleTab()
        {
            var page = new TabPage("控制台日志");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 4;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150F));

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            bar.AutoScroll = false;   // 这里只放 3 个按钮（约 746px），不再塞长说明文字；否则会出现横向滚动条吃掉行高，按钮被压扁/被裁切
            bar.BackColor = Color.White;

            btnConsoleOpen = new Button();
            btnConsoleOpen.Text = "打开控制台日志页（已登录浏览器）";
            btnConsoleOpen.Size = new Size(288, 28);
            btnConsoleOpen.Margin = new Padding(0, 4, 10, 0);
            btnConsoleOpen.BackColor = DeepGreen;
            btnConsoleOpen.ForeColor = Color.White;
            btnConsoleOpen.FlatStyle = FlatStyle.Flat;
            btnConsoleOpen.Click += delegate { OpenConsolePage("https://opencode.ai/console/"); };
            bar.Controls.Add(btnConsoleOpen);

            btnConsoleImport = new Button();
            btnConsoleImport.Text = "导入日志导出文件（CSV / JSON）";
            btnConsoleImport.Size = new Size(288, 28);
            btnConsoleImport.Margin = new Padding(0, 4, 10, 0);
            btnConsoleImport.FlatStyle = FlatStyle.Flat;
            btnConsoleImport.FlatAppearance.BorderSize = 1;
            btnConsoleImport.FlatAppearance.BorderColor = DeepGreen;
            btnConsoleImport.BackColor = Color.FromArgb(238, 243, 240);
            btnConsoleImport.ForeColor = DeepGreen;
            btnConsoleImport.UseVisualStyleBackColor = false;
            btnConsoleImport.Click += delegate { ImportConsoleLogs(); };
            bar.Controls.Add(btnConsoleImport);

            var btnConsoleSample = new Button();
            btnConsoleSample.Text = "生成本机对照样例";
            btnConsoleSample.Size = new Size(140, 28);
            btnConsoleSample.Margin = new Padding(0, 4, 10, 0);
            btnConsoleSample.FlatStyle = FlatStyle.Flat;
            btnConsoleSample.FlatAppearance.BorderSize = 1;
            btnConsoleSample.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
            btnConsoleSample.BackColor = Color.White;
            btnConsoleSample.ForeColor = Color.FromArgb(17, 17, 17);
            btnConsoleSample.UseVisualStyleBackColor = false;
            btnConsoleSample.Click += delegate { BuildConsoleSample(); };
            bar.Controls.Add(btnConsoleSample);

            layout.Controls.Add(bar, 0, 0);

            lblConsoleStatus = new Label();
            lblConsoleStatus.AutoSize = false;
            lblConsoleStatus.Dock = DockStyle.Fill;
            lblConsoleStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblConsoleStatus.ForeColor = Color.DimGray;
            lblConsoleStatus.AutoEllipsis = true;
            lblConsoleStatus.Text = "还没导入控制台日志。点「打开控制台日志页」登录后导出，再点「导入日志导出文件」。程序读不到浏览器登录 Cookie（API 密钥对网页私有 /console/api/request-logs 返回 403），需从网页导出 JSON/CSV 后导入；导入后作为无 CC S 时的上游监控基准。";
            layout.Controls.Add(lblConsoleStatus, 0, 1);

            gridConsoleLogs = new DataGridView();
            gridConsoleLogs.Dock = DockStyle.Fill;
            StyleGrid(gridConsoleLogs);
            AddColumnTo(gridConsoleLogs, "when", "时间（本机）", 165);
            AddColumnTo(gridConsoleLogs, "status", "状态", 62);
            AddColumnTo(gridConsoleLogs, "endpoint", "上游端点（Endpoint）", 250);
            AddColumnTo(gridConsoleLogs, "ua", "客户端 User agent", 240);
            AddColumnTo(gridConsoleLogs, "gwttft", "网关侧首字(s)", 110);
            AddColumnTo(gridConsoleLogs, "gwtime", "网关侧耗时(s)", 110);
            AddColumnTo(gridConsoleLogs, "model", "模型", 190);
            AddColumnTo(gridConsoleLogs, "in", "输入", 90);
            AddColumnTo(gridConsoleLogs, "out", "输出", 90);
            AddColumnTo(gridConsoleLogs, "localttft", "本机同请求首字(s)", 140);
            AddColumnTo(gridConsoleLogs, "localnote", "对照结果", 160);
            layout.Controls.Add(gridConsoleLogs, 0, 2);

            txtConsoleNote = new TextBox();
            txtConsoleNote.Dock = DockStyle.Fill;
            txtConsoleNote.Multiline = true;
            txtConsoleNote.ReadOnly = true;
            txtConsoleNote.ScrollBars = ScrollBars.Vertical;
            txtConsoleNote.WordWrap = false;
            txtConsoleNote.BackColor = Color.White;
            txtConsoleNote.ForeColor = Color.FromArgb(17, 17, 17);
            txtConsoleNote.BorderStyle = BorderStyle.FixedSingle;
            txtConsoleNote.Text = "口径：控制台日志页（Logs）右上角「下载」图标里是 Export → CSV / JSON，最多 1,000 条，每条带 endpoint / userAgent / timeToFirstTokenMs / durationMs / modelName / inputTokens / outputTokens（如导出里含 cacheReadTokens 也会一起读取）。" + Environment.NewLine
                + "同步规则：OpenCode 官方用量 CSV 用 API 密钥自动拉取（每日按模型汇总）；逐条请求日志网页接口需要浏览器登录 Cookie，API 密钥无权读取（401/403），因此由本页导入。导入后保存为 history\\console-logs.tsv：" + Environment.NewLine
                + "· 本机有 CC S / Codex / OpenCode 桌面版记录 → 以本机数据为主，与 CC S 交叉核对；" + Environment.NewLine
                + "· 本机没有 CC S 记录 → 自动用已导入的上游控制台日志作为「最近 10 次请求连通性」与缓存命中告警的基准。";
            layout.Controls.Add(txtConsoleNote, 0, 3);

            page.Controls.Add(layout);
            return page;
        }

        private void BuildConsoleSample()
        {
            if (gridConsoleLogs == null) { return; }
            gridConsoleLogs.Rows.Clear();
            string[] endpoints = new string[] { "/inference/go/openai/v1/responses", "/inference/go/openai/v1/chat/completions" };
            string[] agents = new string[] { "codex-cockpit/1.0", "claude-cli/2.1.271 (external, claude-desktop-3p, agent-sdk/0.3.271)" };
            for (int i = 0; i < 4; i++)
            {
                gridConsoleLogs.Rows.Add("(样例) " + DateTime.Now.ToString("HH:mm:ss"), "200", endpoints[i % 2], agents[i % 2],
                    (4.0 + i * 0.3).ToString("N3", CultureInfo.InvariantCulture), (15.0 + i * 2).ToString("N3", CultureInfo.InvariantCulture),
                    "deepseek-v4.1-flash", "--", "--", "--", "样例行");
            }
            if (lblConsoleStatus != null) { lblConsoleStatus.Text = "以上是样例行，用于说明格式；真实数据请从控制台日志页导出后导入。"; lblConsoleStatus.ForeColor = Color.DarkGoldenrod; }
        }

        private void ImportConsoleLogs()
        {
            if (gridConsoleLogs == null) { return; }
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "选择控制台日志导出文件";
                dialog.Filter = "日志导出 (*.csv;*.json;*.txt)|*.csv;*.json;*.txt|所有文件 (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) { return; }
                string body;
                try { body = File.ReadAllText(dialog.FileName, Encoding.UTF8); }
                catch (Exception ex)
                {
                    lblConsoleStatus.Text = "读取失败：" + ex.Message;
                    lblConsoleStatus.ForeColor = Color.Firebrick;
                    return;
                }

                var records = ParseConsoleLogs(body);
                gridConsoleLogs.Rows.Clear();
                foreach (ConsoleLogRow item in records)
                {
                    string localTtft, note;
                    MatchLocalRequest(item, out localTtft, out note);
                    int index = gridConsoleLogs.Rows.Add(item.Stamp, item.Status, item.Endpoint, item.Agent, item.FirstToken,
                        item.Duration, item.Model, item.Input, item.Output, localTtft, note);
                    if (item.Status.Length > 0 && !item.Status.StartsWith("2"))
                    {
                        gridConsoleLogs.Rows[index].Cells[1].Style.ForeColor = Color.Firebrick;
                    }
                    if (item.Endpoint.IndexOf("chat/completions", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        gridConsoleLogs.Rows[index].Cells[2].Style.ForeColor = Color.FromArgb(180, 95, 0);
                    }
                    else if (item.Endpoint.IndexOf("responses", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        gridConsoleLogs.Rows[index].Cells[2].Style.ForeColor = DeepGreen;
                    }
                }
                int cntEndpoint = 0, cntAgent = 0, cntTtft = 0;
                foreach (ConsoleLogRow stat in records)
                {
                    if (stat.Endpoint.Length > 0) { cntEndpoint++; }
                    if (stat.Agent.Length > 0) { cntAgent++; }
                    if (stat.FirstToken.Length > 0) { cntTtft++; }
                }
                SaveConsoleLogRows(records);
                lblConsoleStatus.Text = string.Format("已导入 {0} 条（文件：{1}）｜含端点 {2}、User agent {3}、网关首字 {4}｜已保存为上游基线（无 CC S 时用于最近 10 次 / 缓存命中告警）",
                    records.Count, Path.GetFileName(dialog.FileName), cntEndpoint, cntAgent, cntTtft);
                lblConsoleStatus.ForeColor = records.Count > 0 ? DeepGreen : Color.DarkGoldenrod;
                txtConsoleNote.Text = "导入文件：" + dialog.FileName + Environment.NewLine
                    + "说明：Codex 走 /responses（User agent 一般是 codex-cockpit/…），Claude 桌面版走 /chat/completions（User agent 是 claude-cli/…）。"
                    + "「本机同请求首字」是按 token 精确匹配到的本地 CC Switch 实测首字，「对照结果」会说明是否匹配到。" + Environment.NewLine
                    + "上游基线：导入的日志已保存到 history\\console-logs.tsv。当本机没有 CC S 数据库 / Codex 日志 / OpenCode 桌面版记录时，程序会用这份上游控制台日志作为「最近 10 次请求连通性」和缓存命中告警的基准。";
            }
        }

        private static List<ConsoleLogRow> ParseConsoleLogs(string body)
        {
            var list = new List<ConsoleLogRow>();
            string text = body == null ? "" : body.Trim();
            if (text.Length == 0) { return list; }

            if (text.StartsWith("{") || text.StartsWith("["))
            {
                foreach (string obj in SplitJsonObjects(text))
                {
                    var row = new ConsoleLogRow();
                    row.Stamp = ConsoleField(obj, "createdAt", "created_at", "timestamp", "time", "datetime", "startedAt", "started_at");
                    row.Endpoint = ConsoleField(obj, "endpoint", "path", "url", "route");
                    row.Agent = ConsoleField(obj, "userAgent", "user_agent", "ua");
                    string ttftMs = ConsoleField(obj, "timeToFirstTokenMs", "time_to_first_token_ms", "ttftMs", "ttft_ms");
                    row.FirstToken = ttftMs.Length > 0 ? ConsoleScale(ttftMs, 1000.0) : ConsoleField(obj, "timeToFirstToken", "firstToken", "first_token", "ttft");
                    string durMs = ConsoleField(obj, "durationMs", "duration_ms", "latencyMs", "latency_ms");
                    row.Duration = durMs.Length > 0 ? ConsoleScale(durMs, 1000.0) : ConsoleField(obj, "duration", "latency");
                    row.Model = ConsoleField(obj, "modelName", "requestedModel", "servedModel", "model");
                    row.Status = ConsoleField(obj, "statusCode", "status", "httpStatus", "http_status");
                    row.Input = ConsoleField(obj, "inputTokens", "input_tokens");
                    row.Output = ConsoleField(obj, "outputTokens", "output_tokens");
                    string crTxt = ConsoleField(obj, "cacheReadTokens", "cache_read_tokens", "cacheRead", "cache_read", "cachedTokens", "cached_tokens");
                    long crVal;
                    if (long.TryParse(crTxt, out crVal)) { row.CacheRead = crVal; }
                    string cwTxt = ConsoleField(obj, "cacheWriteTokens", "cache_write_tokens", "cacheWrite", "cache_write");
                    long cwVal;
                    if (long.TryParse(cwTxt, out cwVal)) { row.CacheWrite = cwVal; }
                    row.Epoch = ParseConsoleEpoch(row.Stamp);
                    if (row.Epoch > 0) { row.Stamp = DateTimeOffset.FromUnixTimeSeconds(row.Epoch).ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture); }
                    if (row.Stamp.Length > 0 || row.Endpoint.Length > 0) { list.Add(row); }
                }
                return list;
            }

            string[] lines = text.Split(new char[] { '\n' });
            if (lines.Length < 2) { return list; }
            string[] head = SplitCsvLine(lines[0]);
            for (int i = 0; i < head.Length; i++) { head[i] = head[i].Trim().Trim('"'); }
            for (int r = 1; r < lines.Length; r++)
            {
                string line = lines[r].TrimEnd('\r');
                if (line.Trim().Length == 0) { continue; }
                string[] cells = SplitCsvLine(line);
                var row = new ConsoleLogRow();
                row.Stamp = ConsoleCell(head, cells, "created_at", "createdAt", "timestamp", "time", "datetime", "started_at");
                row.Endpoint = ConsoleCell(head, cells, "endpoint", "path", "url", "route");
                row.Agent = ConsoleCell(head, cells, "user_agent", "userAgent", "ua");
                string ttftMsCsv = ConsoleCell(head, cells, "time_to_first_token_ms", "timeToFirstTokenMs", "ttft_ms", "ttftMs");
                row.FirstToken = ttftMsCsv.Length > 0 ? ConsoleScale(ttftMsCsv, 1000.0) : ConsoleCell(head, cells, "time_to_first_token", "first_token", "ttft");
                string durMsCsv = ConsoleCell(head, cells, "duration_ms", "durationMs", "latency_ms", "latencyMs");
                row.Duration = durMsCsv.Length > 0 ? ConsoleScale(durMsCsv, 1000.0) : ConsoleCell(head, cells, "duration", "latency");
                row.Model = ConsoleCell(head, cells, "model_name", "modelName", "requested_model", "requestedModel", "model");
                row.Status = ConsoleCell(head, cells, "status_code", "statusCode", "status", "http_status");
                row.Input = ConsoleCell(head, cells, "input_tokens", "inputTokens");
                row.Output = ConsoleCell(head, cells, "output_tokens", "outputTokens");
                string crCsv = ConsoleCell(head, cells, "cache_read_tokens", "cacheReadTokens", "cache_read", "cacheRead");
                long crCsvVal;
                if (long.TryParse(crCsv, out crCsvVal)) { row.CacheRead = crCsvVal; }
                string cwCsv = ConsoleCell(head, cells, "cache_write_tokens", "cacheWriteTokens", "cache_write", "cacheWrite");
                long cwCsvVal;
                if (long.TryParse(cwCsv, out cwCsvVal)) { row.CacheWrite = cwCsvVal; }
                row.Epoch = ParseConsoleEpoch(row.Stamp);
                if (row.Epoch > 0) { row.Stamp = DateTimeOffset.FromUnixTimeSeconds(row.Epoch).ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture); }
                list.Add(row);
            }
            return list;
        }

        private static long ParseConsoleEpoch(string stamp)
        {
            if (string.IsNullOrEmpty(stamp)) { return 0; }
            string t = stamp.Trim();
            long n;
            if (long.TryParse(t, out n)) { return n > 100000000000L ? n / 1000 : n; }
            DateTimeOffset dto;
            if (DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dto))
            {
                return dto.ToUnixTimeSeconds();
            }
            DateTime dt;
            if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                return new DateTimeOffset(dt).ToUnixTimeSeconds();
            }
            return 0;
        }

        private static long ConsoleSecondsToMs(string secondsText)
        {
            if (string.IsNullOrEmpty(secondsText)) { return 0; }
            double v;
            if (double.TryParse(secondsText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0)
            {
                return (long)Math.Round(v * 1000.0);
            }
            return 0;
        }

        private static string CleanTsv(string text)
        {
            if (string.IsNullOrEmpty(text)) { return ""; }
            return text.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private void SaveConsoleLogRows(List<ConsoleLogRow> records)
        {
            try
            {
                string dir = Path.Combine(Loader.ToolsDir(), "history");
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                string path = Path.Combine(dir, "console-logs.tsv");
                var sb = new StringBuilder();
                foreach (ConsoleLogRow r in records)
                {
                    long epoch = r.Epoch;
                    if (epoch <= 0) { epoch = ParseConsoleEpoch(r.Stamp); }
                    long inTok, outTok;
                    long.TryParse(r.Input, out inTok);
                    long.TryParse(r.Output, out outTok);
                    sb.Append(epoch).Append('\t')
                      .Append(CleanTsv(r.Status)).Append('\t')
                      .Append(CleanTsv(r.Endpoint)).Append('\t')
                      .Append(CleanTsv(r.Agent)).Append('\t')
                      .Append(ConsoleSecondsToMs(r.FirstToken)).Append('\t')
                      .Append(ConsoleSecondsToMs(r.Duration)).Append('\t')
                      .Append(CleanTsv(r.Model)).Append('\t')
                      .Append(inTok).Append('\t')
                      .Append(outTok).Append('\t')
                      .Append(r.CacheRead).Append('\t')
                      .Append(r.CacheWrite).Append('\n');
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static List<string> SplitJsonObjects(string text)
        {
            var arrayObjects = new List<string>();
            var topObjects = new List<string>();
            var stack = new Stack<char>();
            int arrStart = -1;
            int arrDepth = -1;
            int topStart = -1;
            int topDepth = -1;
            bool inString = false;
            bool escaped = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escaped) { escaped = false; }
                    else if (c == '\\') { escaped = true; }
                    else if (c == '"') { inString = false; }
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '{')
                {
                    if (stack.Count == 0 && topStart < 0) { topStart = i; topDepth = 1; }
                    if (stack.Count > 0 && stack.Peek() == '[' && arrStart < 0) { arrStart = i; arrDepth = stack.Count + 1; }
                    stack.Push('{');
                }
                else if (c == '[')
                {
                    stack.Push('[');
                }
                else if (c == '}')
                {
                    if (stack.Count > 0 && stack.Peek() == '{') { stack.Pop(); }
                    if (arrStart >= 0 && stack.Count + 1 == arrDepth)
                    {
                        arrayObjects.Add(text.Substring(arrStart, i - arrStart + 1));
                        arrStart = -1;
                        arrDepth = -1;
                    }
                    if (topStart >= 0 && stack.Count + 1 == topDepth)
                    {
                        topObjects.Add(text.Substring(topStart, i - topStart + 1));
                        topStart = -1;
                        topDepth = -1;
                    }
                }
                else if (c == ']')
                {
                    if (stack.Count > 0 && stack.Peek() == '[') { stack.Pop(); }
                }
            }
            return arrayObjects.Count > 0 ? arrayObjects : topObjects;
        }

        private static string[] SplitCsvLine(string line)
        {
            var cells = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else { inQuotes = false; }
                    }
                    else { sb.Append(c); }
                }
                else
                {
                    if (c == '"') { inQuotes = true; }
                    else if (c == ',') { cells.Add(sb.ToString()); sb.Length = 0; }
                    else { sb.Append(c); }
                }
            }
            cells.Add(sb.ToString());
            return cells.ToArray();
        }

        private static string ConsoleScale(string value, double divisor)
        {
            double parsed;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                return (parsed / divisor).ToString("N3", CultureInfo.InvariantCulture);
            }
            return value;
        }

        private static string ConsoleField(string obj, params string[] names)
        {
            foreach (string name in names)
            {
                Match m = Regex.Match(obj, "\"" + Regex.Escape(name) + "\"\\s*:\\s*(\"[^\"]*\"|[0-9.]+)");
                if (m.Success)
                {
                    string value = m.Groups[1].Value.Trim('"');
                    return value == "null" ? "" : value;
                }
            }
            return "";
        }

        private static string ConsoleCell(string[] head, string[] cells, params string[] names)
        {
            foreach (string name in names)
            {
                for (int i = 0; i < head.Length && i < cells.Length; i++)
                {
                    if (string.Equals(head[i], name, StringComparison.OrdinalIgnoreCase))
                    {
                        return cells[i].Trim().Trim('"');
                    }
                }
            }
            return "";
        }

        private void MatchLocalRequest(ConsoleLogRow item, out string localTtft, out string note)
        {
            localTtft = "--";
            note = "";
            if (lastSnap == null) { note = "本机还没查询"; return; }
            long inp = -1, outp = -1;
            bool hasTokens = long.TryParse(item.Input, out inp) && long.TryParse(item.Output, out outp);
            foreach (ConnRow row in lastSnap.Conn)
            {
                bool hit = hasTokens && row.OutTokens == outp
                    && (row.InTokens == inp || row.InTokens - row.CacheRead == inp);
                if (hit)
                {
                    localTtft = row.FirstToken > 0 ? (row.FirstToken / 1000.0).ToString("N3", CultureInfo.InvariantCulture) + " s" : "--";
                    note = row.FirstToken > 0 ? "已匹配（" + row.AppLabel + "）" : "已匹配，但本机无首字数据";
                    return;
                }
            }
            note = "本机最近 10 次里没匹配到";
        }

        private TabPage BuildOfficialTab()
        {
            var page = new TabPage("官方用量");
            page.Padding = new Padding(10, 8, 10, 8);

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 8;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));   // 工具栏：窗口窄时自动换成两行，避免横向滚动条压扁控件
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 176F));

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = true;    // 输入框 + 下拉框 + 按钮太多，宽度不够时自动换行
            bar.AutoScroll = false;     // 不用横向滚动条：滚动条会吃掉行高，把按钮/输入框压扁裁切
            bar.BackColor = Color.White;

            bar.Controls.Add(PlainLabel("API 密钥 oc_sk_（用量 / 推理 同一把）", 8));
            txtOfficialKey = new TextBox();
            txtOfficialKey.Width = 236;
            txtOfficialKey.Margin = new Padding(0, 5, 14, 0);
            txtOfficialKey.UseSystemPasswordChar = true;
            txtOfficialKey.Text = Loader.ConfigValue("serviceKey");
            bar.Controls.Add(txtOfficialKey);

            bar.Controls.Add(PlainLabel("范围", 8));
            cboOfficialRange = new ComboBox();
            cboOfficialRange.DropDownStyle = ComboBoxStyle.DropDownList;
            cboOfficialRange.Width = 190;
            cboOfficialRange.Items.Add("7 天");
            cboOfficialRange.Items.Add("30 天");
            cboOfficialRange.Items.Add("90 天（覆盖整个订阅期）");
            cboOfficialRange.SelectedIndex = 2;
            cboOfficialRange.Margin = new Padding(0, 5, 14, 0);
            bar.Controls.Add(cboOfficialRange);

            bar.Controls.Add(PlainLabel("维度（v2）", 8));
            cboOfficialScope = new ComboBox();
            cboOfficialScope.DropDownStyle = ComboBoxStyle.DropDownList;
            cboOfficialScope.Width = 130;
            cboOfficialScope.Items.Add("全部成员");
            cboOfficialScope.Items.Add("指定 user_id");
            cboOfficialScope.SelectedIndex = 0;
            cboOfficialScope.Margin = new Padding(0, 5, 14, 0);
            bar.Controls.Add(cboOfficialScope);

            bar.Controls.Add(PlainLabel("user_id（该维度必填）", 8));
            txtOfficialAccount = new TextBox();
            txtOfficialAccount.Width = 240;
            txtOfficialAccount.Margin = new Padding(0, 5, 14, 0);
            txtOfficialAccount.Text = Loader.ConfigValue("serviceAccountId");
            bar.Controls.Add(txtOfficialAccount);

            btnOfficialFetch = new Button();
            btnOfficialFetch.Text = "拉取官方用量";
            btnOfficialFetch.Size = new Size(130, 28);
            btnOfficialFetch.Margin = new Padding(0, 4, 10, 0);
            btnOfficialFetch.BackColor = DeepGreen;
            btnOfficialFetch.ForeColor = Color.White;
            btnOfficialFetch.FlatStyle = FlatStyle.Flat;
            btnOfficialFetch.Click += delegate { FetchOfficialUsage(); };
            bar.Controls.Add(btnOfficialFetch);

            btnOfficialConsole = new Button();
            btnOfficialConsole.Text = "打开控制台";
            btnOfficialConsole.Size = new Size(110, 28);
            btnOfficialConsole.Margin = new Padding(0, 4, 10, 0);
            btnOfficialConsole.FlatStyle = FlatStyle.Flat;
            btnOfficialConsole.FlatAppearance.BorderSize = 1;
            btnOfficialConsole.FlatAppearance.BorderColor = DeepGreen;
            btnOfficialConsole.BackColor = Color.FromArgb(238, 243, 240);
            btnOfficialConsole.ForeColor = DeepGreen;
            btnOfficialConsole.UseVisualStyleBackColor = false;
            btnOfficialConsole.Click += delegate { OpenConsolePage("https://opencode.ai/console/"); };
            bar.Controls.Add(btnOfficialConsole);

            var btnOfficialReplay = new Button();
            btnOfficialReplay.Text = "重算最新留档 CSV";
            btnOfficialReplay.Size = new Size(150, 28);
            btnOfficialReplay.Margin = new Padding(0, 4, 10, 0);
            btnOfficialReplay.FlatStyle = FlatStyle.Flat;
            btnOfficialReplay.FlatAppearance.BorderSize = 1;
            btnOfficialReplay.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
            btnOfficialReplay.BackColor = Color.White;
            btnOfficialReplay.ForeColor = Color.FromArgb(17, 17, 17);
            btnOfficialReplay.UseVisualStyleBackColor = false;
            btnOfficialReplay.Click += delegate { ReplayLatestOfficialCsv(); };
            bar.Controls.Add(btnOfficialReplay);
            layout.Controls.Add(bar, 0, 0);

            lblOfficialHead = new Label();
            lblOfficialHead.AutoSize = false;
            lblOfficialHead.Dock = DockStyle.Fill;
            lblOfficialHead.TextAlign = ContentAlignment.MiddleLeft;
            lblOfficialHead.ForeColor = Color.DimGray;
            lblOfficialHead.Text = "接口：GET https://opencode.ai/console/api/v2/usage/export?range=7d|30d|90d（Authorization: Bearer <oc_sk_…>、Accept: text/csv），返回按「日 × 模型」聚合的 CSV（day / model / requests / input_tokens / output_tokens / cache_read_tokens / cache_write_*_tokens / cost_micro_cents / last_active_at）。v1 接口已被官方废弃：已迁移 v2 的组织调用 v1 一律 403，所以本程序改用 v2；可选 user_id 过滤。密钥不需要跑过推理流量，只要能读用量即可。";
            layout.Controls.Add(lblOfficialHead, 0, 1);

            lblOfficialStatus = new Label();
            lblOfficialStatus.AutoSize = false;
            lblOfficialStatus.Dock = DockStyle.Fill;
            lblOfficialStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblOfficialStatus.ForeColor = Color.DimGray;
            lblOfficialStatus.Text = "等待拉取：填写新账号的 oc_sk_ 统一密钥，再点「拉取官方用量」。";
            layout.Controls.Add(lblOfficialStatus, 0, 2);

            layout.Controls.Add(CaptionLabel("官方口径 · 按模型（管理推理计费；免费 / BYOK / 未分类历史用量金额记 0）"), 0, 3);

            gridOfficial = new DataGridView();
            gridOfficial.Dock = DockStyle.Fill;
            StyleGrid(gridOfficial);
            AddColumnTo(gridOfficial, "model", "模型", 260);
            AddColumnTo(gridOfficial, "reqs", "请求数", 90);
            AddColumnTo(gridOfficial, "in", "输入 tokens", 120);
            AddColumnTo(gridOfficial, "out", "输出 tokens", 120);
            AddColumnTo(gridOfficial, "cr", "缓存读取", 120);
            AddColumnTo(gridOfficial, "cw", "缓存写入", 110);
            AddColumnTo(gridOfficial, "total", "合计 tokens", 130);
            AddColumnTo(gridOfficial, "cost", "官方计费($)", 110);
            AddColumnTo(gridOfficial, "price", "按价目折算($)", 120);
            layout.Controls.Add(gridOfficial, 0, 4);

            layout.Controls.Add(CaptionLabel("官方口径 · 按天（同源数据，可和网站 Usage 页的 Daily Cost 对照）"), 0, 5);

            gridOfficialDays = new DataGridView();
            gridOfficialDays.Dock = DockStyle.Fill;
            StyleGrid(gridOfficialDays);
            AddColumnTo(gridOfficialDays, "day", "日期", 140);
            AddColumnTo(gridOfficialDays, "reqs", "请求数", 90);
            AddColumnTo(gridOfficialDays, "total", "合计 tokens", 150);
            AddColumnTo(gridOfficialDays, "cost", "官方金额($)", 120);
            AddColumnTo(gridOfficialDays, "share", "占本区间金额", 130);
            layout.Controls.Add(gridOfficialDays, 0, 6);

            txtOfficialSummary = new TextBox();
            txtOfficialSummary.Dock = DockStyle.Fill;
            txtOfficialSummary.Multiline = true;
            txtOfficialSummary.ReadOnly = true;
            txtOfficialSummary.ScrollBars = ScrollBars.Vertical;
            txtOfficialSummary.WordWrap = false;
            txtOfficialSummary.BackColor = Color.White;
            txtOfficialSummary.ForeColor = Color.FromArgb(17, 17, 17);
            txtOfficialSummary.BorderStyle = BorderStyle.FixedSingle;
            txtOfficialSummary.Text = "点「拉取官方用量」按官方口径取真实 token / 请求数 / 金额，并与本机 CC Switch 记录对账。";
            layout.Controls.Add(txtOfficialSummary, 0, 7);

            page.Controls.Add(layout);
            return page;
        }

        private void OpenConsolePage(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                SetOfficialStatus("打开浏览器失败：" + ex.Message, Color.Firebrick);
            }
        }

        private void SetOfficialStatus(string text, Color tone)
        {
            if (lblOfficialStatus == null) { return; }
            lblOfficialStatus.Text = text;
            lblOfficialStatus.ForeColor = tone;
        }

        private string FetchOfficialUsageIfConfigured()
        {
            string key = txtOfficialKey == null ? "" : txtOfficialKey.Text.Trim();
            if (key.Length == 0) { key = Loader.ConfigValue("serviceKey"); }
            if (key.Length == 0 || txtOfficialSummary == null) { return "未配置服务密钥，跳过官方用量"; }
            FetchOfficialUsage();
            string status = lblOfficialStatus == null ? "" : lblOfficialStatus.Text;
            return status.Length == 0 ? "官方用量已拉取" : status;
        }

        private void FetchOfficialUsage()
        {
            if (gridOfficial == null) { return; }
            gridOfficial.Rows.Clear();
            gridOfficialDays.Rows.Clear();

            string key = txtOfficialKey == null ? "" : txtOfficialKey.Text.Trim();
            if (key.Length == 0) { key = Loader.ConfigValue("serviceKey"); }
            // 与「API 密钥」输入框同步：这是同一把 oc_sk_ 统一密钥（推理 / 额度 / 官方用量 通用）
            if (key.Length > 0)
            {
                Loader.SaveConfigValue("apiKey", key);
                Loader.SaveConfigValue("serviceKey", key);
                if (txtCfgKey != null && txtCfgKey.Text.Trim() != key) { txtCfgKey.Text = key; }
                if (txtServiceKey != null && txtServiceKey.Text.Trim() != key) { txtServiceKey.Text = key; }
            }
            int days = cboOfficialRange == null ? 90 : (cboOfficialRange.SelectedIndex == 0 ? 7 : (cboOfficialRange.SelectedIndex == 1 ? 30 : 90));
            string range = days == 7 ? "7d" : (days == 30 ? "30d" : "90d");
            bool byUserId = cboOfficialScope != null && cboOfficialScope.SelectedIndex == 1;
            string userId = txtOfficialAccount == null ? "" : txtOfficialAccount.Text.Trim();

            var text = new StringBuilder();
            text.AppendLine("接口：v2（按「日 × 模型」聚合）　范围：" + range + "（" + days.ToString(CultureInfo.InvariantCulture) + " 天，按 UTC 零点对齐）　维度：" + (byUserId ? "指定 user_id" : "全部成员"));
            text.AppendLine("本机时间：" + DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss"));

            if (key.Length == 0)
            {
                SetOfficialStatus("请先填写 OpenCode API 密钥。新账号通常只有 oc_sk_ 统一密钥，可同时用于推理、额度和官方用量。", Color.Firebrick);
                text.AppendLine("没有 API 密钥时取不到官方用量。旧账号可能仍有 sk- 推理密钥；新账号直接使用 oc_sk_ 即可。");
                if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
                return;
            }

            if (byUserId && userId.Length == 0)
            {
                SetOfficialStatus("选了「指定 user_id」时必须填 user_id（acc_… / svcacct_…）：控制台地址栏 /service-accounts/svcacct_… 里那段就是它。", Color.Firebrick);
                text.AppendLine("v2 的 user_id 过滤不能为空；也可以把维度切回「全部成员」。填好后再点一次「拉取官方用量」。");
                if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
                return;
            }

            string url = "https://opencode.ai/console/api/v2/usage/export?range=" + range;
            if (byUserId)
            {
                url += "&user_id=" + Uri.EscapeDataString(userId);
            }
            string body = "";
            string httpNote = "";
            try
            {
                try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072; } catch { }
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "opencode-go-usage/2.2";
                request.Accept = "text/csv";
                request.Headers["Authorization"] = "Bearer " + key;
                request.Timeout = probeTimeoutMs;
                request.ReadWriteTimeout = probeTimeoutMs;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    body = reader.ReadToEnd();
                    httpNote = "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                }
            }
            catch (WebException ex)
            {
                var http = ex.Response as HttpWebResponse;
                int code = http == null ? 0 : (int)http.StatusCode;
                string hint;
                if (code == 401) { hint = "密钥缺失 / 无效 / 过期 / 已撤销。"; }
                else if (code == 403) { hint = "403：v1 用量接口已被官方废弃（迁移到 v2 的组织调用 v1 一律 403），或这把密钥没有读用量权限——本程序已改用 v2；若仍 403，请到控制台 Keys 把该密钥权限设为 All。"; }
                else if (code == 400) { hint = "参数不合法（scope 与筛选条件不匹配）。"; }
                else { hint = "网络或上游异常，稍后重试。"; }
                if (autoSuppressErrors)
                {
                    SetOfficialStatus("自动拉取官方用量失败（" + DateTime.Now.ToString("HH:mm:ss") + "），转为下一轮重试：" + hint, Color.DarkGoldenrod);
                    return;
                }
                SetOfficialStatus("拉取失败：" + hint, Color.Firebrick);
                text.AppendLine("拉取失败：HTTP " + code.ToString(CultureInfo.InvariantCulture) + "　" + ex.Message);
                text.AppendLine("处理建议：" + hint);
                if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
                return;
            }
            catch (Exception ex)
            {
                if (autoSuppressErrors)
                {
                    SetOfficialStatus("自动拉取官方用量失败（" + DateTime.Now.ToString("HH:mm:ss") + "），转为下一轮重试：" + ex.Message, Color.DarkGoldenrod);
                    return;
                }
                SetOfficialStatus("拉取失败：" + ex.Message, Color.Firebrick);
                text.AppendLine("拉取失败：" + ex.Message);
                if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
                return;
            }

            AnalyzeOfficialCsv(body, range, days, text, null, httpNote);
            if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
            RefreshThinkColumn();
            // 官方用量拉完后，「本账号正常基准缓存读占比」才有值：立刻重画一次额度页，让推算②当轮就显示
            if (lastSnap != null) { Apply(lastSnap); }
        }

        private void RefreshThinkColumn()
        {
            if (lastSnap == null) { return; }
            Loader.ApplyThink(lastSnap.Conn, Loader.LoadThinkSamples());
            RenderConn(lastSnap);
        }

        private void AnalyzeOfficialCsv(string body, string range, int days, StringBuilder text, string reuseCsvPath, string httpNote)
        {
            List<string[]> rows = ParseCsvRows(body);
            if (rows.Count == 0)
            {
                SetOfficialStatus("接口返回空内容：该范围没有匹配的用量记录。", Color.DarkGoldenrod);
                text.AppendLine("接口返回空内容。筛选条件合法但没有记录时，官方会返回只有表头的 CSV，这是正常现象。");
                return;
            }

            string[] headers = rows[0];
            string[] norms = new string[headers.Length];
            for (int i = 0; i < headers.Length; i++) { norms[i] = NormHeader(headers[i]); }

            int colReq = FindColumn(norms, new string[] { "requests", "requestcount", "totalrequests", "count", "requesttotal" });
            int colIn = FindColumn(norms, new string[] { "inputtokens", "totalinputtokens", "input" });
            int colOut = FindColumn(norms, new string[] { "outputtokens", "totaloutputtokens", "output" });
            int colCr = FindColumn(norms, new string[] { "cachereadtokens", "totalcachereadtokens", "cacheread" });
            int colCw5 = FindColumn(norms, new string[] { "cachewrite5mtokens", "cachewritetokens", "totalcachewrite5mtokens", "totalcachewritetokens" });
            int colCw1 = FindColumn(norms, new string[] { "cachewrite1htokens", "totalcachewrite1htokens" });
            int colCost = FindColumn(norms, new string[] { "costmicrocents", "totalcostmicrocents" });
            int colModel = FindColumn(norms, new string[] { "model" });
            int colDay = FindColumn(norms, new string[] { "date", "day", "createdat", "timestamp", "time", "period", "usagedate" });
            int colService = FindColumn(norms, new string[] { "service" });
            int colEffort = FindColumn(norms, new string[] { "reasoningeffort" });
            int colReason = FindColumn(norms, new string[] { "reasoningtokens" });

            var perModel = new Dictionary<string, OfficialModelRow>();
            var perDay = new Dictionary<string, OfficialDayRow>();
            long totReq = 0, totIn = 0, totOut = 0, totCr = 0, totCw = 0, totReason = 0;
            double totCost = 0;
            int skipped = 0;
            var effort = new Dictionary<string, int>();

            for (int r = 1; r < rows.Count; r++)
            {
                string[] cells = rows[r];
                if (cells.Length == 0) { continue; }
                bool blank = true;
                foreach (string c in cells) { if (!string.IsNullOrEmpty(c)) { blank = false; break; } }
                if (blank) { continue; }

                string service = colService >= 0 && colService < cells.Length ? cells[colService] : "";
                string model = colModel >= 0 && colModel < cells.Length ? cells[colModel] : "";
                if (model.Length == 0 && service.Length == 0) { skipped++; continue; }
                if (model.Length == 0) { model = "(" + service + ")"; }

                long reqs = ReadLong(cells, colReq);
                if (colReq < 0) { reqs = 1; }
                long inTok = ReadLong(cells, colIn);
                long outTok = ReadLong(cells, colOut);
                long crTok = ReadLong(cells, colCr);
                long cwTok = ReadLong(cells, colCw5) + ReadLong(cells, colCw1);
                double cost = ReadDouble(cells, colCost) / 100000000.0;
                long total = inTok + outTok + crTok + cwTok;

                totReq += reqs; totIn += inTok; totOut += outTok; totCr += crTok; totCw += cwTok; totCost += cost;
                totReason += ReadLong(cells, colReason);
                string effortKey = colEffort >= 0 && colEffort < cells.Length && cells[colEffort].Trim().Length > 0
                    ? cells[colEffort].Trim() : "(未提供)";
                int effortCount;
                effort.TryGetValue(effortKey, out effortCount);
                effort[effortKey] = effortCount + 1;

                OfficialModelRow row;
                if (!perModel.TryGetValue(model, out row)) { row = new OfficialModelRow(); row.Model = model; perModel[model] = row; }
                row.Requests += reqs; row.In += inTok; row.Out += outTok; row.CacheRead += crTok; row.CacheWrite += cwTok;
                row.Total += total; row.Cost += cost;

                string day = colDay >= 0 && colDay < cells.Length ? DayText(cells[colDay]) : "(未提供日期)";
                OfficialDayRow dayRow;
                if (!perDay.TryGetValue(day, out dayRow)) { dayRow = new OfficialDayRow(); dayRow.Day = day; perDay[day] = dayRow; }
                dayRow.Requests += reqs; dayRow.Total += total; dayRow.Cost += cost; dayRow.CacheRead += crTok;
            }

            // 自动量出「本账号正常基准缓存读占比」：只剔除“大异常日”（单日缓存读 < 50%，即掉 0% 那种），
            // 保留 94%~97% 这类正常波动日，其余按 token 加权——无需手动设置
            {
                Loader.OfficialAbnormalDays.Clear();
                Loader.OfficialAbnormalDayKeys.Clear();
                long normTok = 0, normCr = 0;
                int normDays = 0;
                foreach (OfficialDayRow dr in perDay.Values)
                {
                    if (dr.Total <= 0) { continue; }
                    double share = (double)dr.CacheRead / dr.Total;
                    if (share < 0.50)
                    {
                        // 记录“大异常日”（掉缓存那天），供额度页与 Token 曲线展示
                        Loader.OfficialAbnormalDayKeys.Add(dr.Day);
                        string shortDay = dr.Day.Length >= 10 ? dr.Day.Substring(5) : dr.Day;
                        Loader.OfficialAbnormalDays.Add(shortDay + " 缓存读" + (share * 100).ToString("N0", CultureInfo.InvariantCulture) + "%");
                        continue;
                    }
                    normTok += dr.Total;
                    normCr += dr.CacheRead;
                    normDays++;
                }
                Loader.OfficialNormalShare = (normDays >= 3 && normTok > 0) ? (double)normCr / normTok : -1;
                Loader.OfficialNormalDays = normDays;
            }

            string csvPath = reuseCsvPath == null ? "" : reuseCsvPath;
            if (csvPath.Length == 0)
            {
                try
                {
                    string dir = Path.Combine(Loader.ToolsDir(), "history");
                    if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                    // 内容与最近一份同 range 留档完全一致时复用旧文件，避免每次自动刷新都堆一份副本
                    string latestSameRange = "";
                    foreach (string file in Directory.GetFiles(dir, "official-usage-*-" + range + ".csv"))
                    {
                        if (latestSameRange.Length == 0 || File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(latestSameRange)) { latestSameRange = file; }
                    }
                    bool sameBody = false;
                    if (latestSameRange.Length > 0)
                    {
                        try { sameBody = File.ReadAllText(latestSameRange, Encoding.UTF8) == body; }
                        catch { sameBody = false; }
                    }
                    if (sameBody)
                    {
                        csvPath = latestSameRange;
                    }
                    else
                    {
                        csvPath = Path.Combine(dir, "official-usage-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + range + ".csv");
                        File.WriteAllText(csvPath, body, new UTF8Encoding(false));
                        int prunedCount = Loader.PruneOfficialArchives(dir);
                        if (prunedCount > 0)
                        {
                            text.AppendLine("留档轮转：保留最新 " + Loader.ArchiveKeepValue.ToString(CultureInfo.InvariantCulture) + " 份，已清理 "
                                + prunedCount.ToString(CultureInfo.InvariantCulture) + " 份更旧的 official-usage-*.csv（可从官方接口重新拉取）。");
                        }
                    }
                }
                catch (Exception ex)
                {
                    csvPath = "";
                    text.AppendLine("原始 CSV 留档失败：" + ex.Message);
                }
            }

            var priceByModel = new Dictionary<string, double>();
            long officialRows = 0, officialPriceUnknown = 0, officialFirst = 0, officialLast = 0;
            double officialPrice = 0;
            var officialEffort = new List<string>();
            long endEpochForCompare = 0;
            if (csvPath.Length > 0)
            {
                string note = LoadOfficialPricing(csvPath, priceByModel, officialEffort,
                    ref officialRows, ref officialPrice, ref officialPriceUnknown, ref officialFirst, ref officialLast);
                if (note.Length > 0) { text.AppendLine(note); }
            }

            var modelList = new List<OfficialModelRow>(perModel.Values);
            modelList.Sort(delegate (OfficialModelRow a, OfficialModelRow b) { return b.Total.CompareTo(a.Total); });
            foreach (OfficialModelRow row in modelList)
            {
                int index = gridOfficial.Rows.Add(
                    row.Model,
                    row.Requests.ToString("N0", CultureInfo.InvariantCulture),
                    row.In.ToString("N0", CultureInfo.InvariantCulture),
                    row.Out.ToString("N0", CultureInfo.InvariantCulture),
                    row.CacheRead.ToString("N0", CultureInfo.InvariantCulture),
                    row.CacheWrite.ToString("N0", CultureInfo.InvariantCulture),
                    row.Total.ToString("N0", CultureInfo.InvariantCulture),
                    row.Cost.ToString("N4", CultureInfo.InvariantCulture),
                    PriceText(priceByModel, row.Model));
                gridOfficial.Rows[index].Cells[7].Style.ForeColor = DeepGreen;
                gridOfficial.Rows[index].Cells[7].Style.Font = new Font(gridOfficial.Font, FontStyle.Bold);
                gridOfficial.Rows[index].Cells[8].Style.ForeColor = Color.FromArgb(17, 17, 17);
            }

            var dayList = new List<OfficialDayRow>(perDay.Values);
            dayList.Sort(delegate (OfficialDayRow a, OfficialDayRow b) { return string.CompareOrdinal(b.Day, a.Day); });
            foreach (OfficialDayRow row in dayList)
            {
                double share = totCost > 0 ? row.Cost * 100.0 / totCost : 0;
                int index = gridOfficialDays.Rows.Add(
                    row.Day,
                    row.Requests.ToString("N0", CultureInfo.InvariantCulture),
                    row.Total.ToString("N0", CultureInfo.InvariantCulture),
                    row.Cost.ToString("N4", CultureInfo.InvariantCulture),
                    share.ToString("N2", CultureInfo.InvariantCulture) + "%");
                if (share >= 50) { gridOfficialDays.Rows[index].Cells[4].Style.ForeColor = Color.Firebrick; }
            }

            long grandTotal = totIn + totOut + totCr + totCw;
            SetOfficialStatus(string.Format("{0}　CSV 行数 {1}（跳过 {2} 行）　请求数 {3}　合计 token {4}　官方计费 ${5:N4}",
                httpNote, (rows.Count - 1).ToString(CultureInfo.InvariantCulture), skipped.ToString(CultureInfo.InvariantCulture),
                totReq.ToString("N0", CultureInfo.InvariantCulture), Loader.TokenText(grandTotal), totCost), DeepGreen);

            text.AppendLine("官方计费金额（CSV 的 cost_micro_cents）合计 $" + totCost.ToString("N4", CultureInfo.InvariantCulture)
                + "：Go 套餐内用量不按 token 计费，所以这里通常是 0；控制台卡片上的 Cost 是按官方价目折算的口径，本页「按价目折算」列就是它。");
            if (officialPrice > 0)
            {
                text.AppendLine(string.Format("按官方价目折算（含 Peak 翻倍）：${0:N4}；其中 {1} 行模型不在价目表内（按 0 计）。",
                    officialPrice, officialPriceUnknown.ToString(CultureInfo.InvariantCulture)));
            }
            if (officialEffort.Count > 0)
            {
                text.AppendLine("官方 CSV 里的思考强度分布（reasoning_effort）：" + string.Join("　", officialEffort.ToArray())
                    + "　—— 说明思考强度确实传到了上游并按请求记录。");
            }
            else
            {
                text.AppendLine("说明：v2 用量接口按「日 × 模型」聚合，不再提供 reasoning_effort 与逐条请求明细；思考档位改用 Codex 会话日志与「Claude 档位标注」，单条请求的端点/UA/首字到控制台 Logs 页看。");
            }
            text.AppendLine("推理 token（reasoning_tokens）合计 " + Loader.TokenText(totReason) + "，占输出 " +
                (totOut > 0 ? (totReason * 100.0 / totOut).ToString("N1", CultureInfo.InvariantCulture) : "0") + "%。");
            text.AppendLine("解析到的 CSV 表头：" + string.Join(" | ", headers));
            if (colReq < 0) { text.AppendLine("注意：CSV 里没有请求数列，请求数按行数计。"); }
            if (colCost < 0) { text.AppendLine("注意：CSV 里没有 cost_micro_cents 列，官方金额显示为 0。"); }
            if (colIn < 0 && colOut < 0 && colCr < 0) { text.AppendLine("注意：CSV 里没有识别到 token 列，token 合计显示为 0。"); }
            text.AppendLine(string.Format("官方合计（{0}）：请求 {1}；输入 {2}；输出 {3}；缓存读取 {4}；缓存写入 {5}；合计 token {6}；金额 ${7:N4}",
                range, totReq.ToString("N0", CultureInfo.InvariantCulture),
                Loader.TokenText(totIn), Loader.TokenText(totOut), Loader.TokenText(totCr), Loader.TokenText(totCw),
                Loader.TokenText(grandTotal), totCost));

            DateTime nowUtc = DateTime.UtcNow;
            DateTime startUtc = nowUtc.Date.AddDays(-(days - 1));
            if (officialFirst > 0 && officialLast > 0)
            {
                DateTime spanStart = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(officialFirst);
                DateTime spanEnd = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(officialLast);
                text.AppendLine(string.Format("官方数据实际覆盖：{0:yyyy.MM.dd HH:mm:ss} ~ {1:yyyy.MM.dd HH:mm:ss}（本机时间）—— 套餐开始前的本机记录不会被官方统计，所以下面按这个范围对账。",
                    spanStart.ToLocalTime(), spanEnd.ToLocalTime()));
                startUtc = spanStart;
                endEpochForCompare = (long)(spanEnd - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            }
            long startEpoch = (long)(startUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            long endEpoch = endEpochForCompare > 0 ? endEpochForCompare
                : (long)(nowUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            text.AppendLine(string.Format("对账窗口（本机时间）：{0:yyyy.MM.dd HH:mm:ss} ~ {1:yyyy.MM.dd HH:mm:ss}",
                startUtc.ToLocalTime(), new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(endEpoch).ToLocalTime()));

            long localReq = -1, localTok = -1;
            double localCost = -1;
            string localNote = LocalUsageForRange(startEpoch, endEpoch, out localReq, out localTok, out localCost);
            if (localNote.Length == 0)
            {
                text.AppendLine(string.Format("本机 CC Switch 同窗口：请求 {0}；合计 token {1}；按官方价估算 ${2:N4}",
                    localReq.ToString("N0", CultureInfo.InvariantCulture), Loader.TokenText(localTok), localCost));
                double officialMoney = officialPrice > 0 ? officialPrice : totCost;
                text.AppendLine(string.Format("差额（官方 − 本机）：请求 {0}；token {1}；金额 {2:N4} 美元（官方按价目折算 ${3:N4} − 本机估算 ${4:N4}）",
                    (totReq - localReq).ToString("N0", CultureInfo.InvariantCulture),
                    Loader.TokenText(grandTotal - localTok),
                    officialMoney - localCost, officialMoney, localCost));
                text.AppendLine("差额来源：官方只统计真正到达上游并计费的请求，本机记录包含失败重试、被拒请求和未出网的调用；免费 / BYOK / 未分类历史用量官方金额记 0，本机是按官方价目估算的。");
            }
            else
            {
                text.AppendLine("本机对账失败：" + localNote);
            }

            if (csvPath.Length > 0) { text.AppendLine("原始 CSV 已留档：" + csvPath); }

            if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
        }

        private void ReplayLatestOfficialCsv()
        {
            if (gridOfficial == null || gridOfficialDays == null) { return; }
            string dir = Path.Combine(Loader.ToolsDir(), "history");
            string newest = "";
            try
            {
                foreach (string file in Directory.GetFiles(dir, "official-usage-*.csv"))
                {
                    if (newest.Length == 0 || File.GetLastWriteTime(file) > File.GetLastWriteTime(newest)) { newest = file; }
                }
            }
            catch (Exception ex)
            {
                SetOfficialStatus("找留档 CSV 失败：" + ex.Message, Color.Firebrick);
                return;
            }
            if (newest.Length == 0)
            {
                SetOfficialStatus("history 里还没有 official-usage-*.csv，先点一次「拉取官方用量」。", Color.DarkGoldenrod);
                return;
            }

            string range = "30d";
            int days = 30;
            string name = Path.GetFileNameWithoutExtension(newest);
            if (name.EndsWith("-24h")) { range = "24h"; days = 1; }
            else if (name.EndsWith("-7d")) { range = "7d"; days = 7; }

            var text = new StringBuilder();
            text.AppendLine("离线重算：" + newest);
            text.AppendLine("本机时间：" + DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss"));
            gridOfficial.Rows.Clear();
            gridOfficialDays.Rows.Clear();
            try
            {
                AnalyzeOfficialCsv(File.ReadAllText(newest, Encoding.UTF8), range, days, text, newest, "离线重算");
            }
            catch (Exception ex)
            {
                SetOfficialStatus("重算失败：" + ex.Message, Color.Firebrick);
                return;
            }
            if (txtOfficialSummary != null) { txtOfficialSummary.Text = text.ToString(); }
            SetOfficialStatus("已重算留档 CSV：" + Path.GetFileName(newest) + "（未联网，按当前价目表重新折算）", DeepGreen);
        }

        private static string PriceText(Dictionary<string, double> priceByModel, string model)
        {
            double value;
            if (priceByModel != null && priceByModel.TryGetValue(model, out value))
            {
                return value.ToString("N4", CultureInfo.InvariantCulture);
            }
            return "--";
        }

        private string LoadOfficialPricing(string csvPath, Dictionary<string, double> priceByModel, List<string> effortLines,
            ref long rows, ref double price, ref long unknown, ref long first, ref long last)
        {
            string python = Proc.FindPython();
            if (python == null) { return "按价目折算失败：没有找到 python.exe"; }
            string helper = Path.Combine(Loader.ToolsDir(), "ccswitch-claude-calls.py");
            if (!File.Exists(helper)) { return "按价目折算失败：缺少 " + helper; }
            try
            {
                string stdout, stderr;
                string args = Proc.Quote(helper) + " " + Proc.Quote(Loader.DbPath()) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " official " + Proc.Quote(csvPath);
                Proc.Run(python, args, out stdout, out stderr);
                foreach (string line in stdout.Split(new char[] { '\n' }))
                {
                    string body = line.TrimEnd('\r');
                    string[] f = body.Split('\t');
                    if (f.Length < 2) { continue; }
                    if (f[0] == "OFFTOT" && f.Length >= 12)
                    {
                        long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out rows);
                        double.TryParse(f[8], NumberStyles.Float, CultureInfo.InvariantCulture, out price);
                        long.TryParse(f[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out unknown);
                        long.TryParse(f[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out first);
                        long.TryParse(f[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out last);
                        continue;
                    }
                    if (f[0] == "OFFEFFORT" && f.Length >= 3)
                    {
                        effortLines.Add(f[1] + " " + f[2]);
                        continue;
                    }
                    if (f[0] == "OFFMODEL" && f.Length >= 10)
                    {
                        double value;
                        if (double.TryParse(f[9], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                        {
                            priceByModel[f[1]] = value;
                        }
                        continue;
                    }
                }
                return "";
            }
            catch (Exception ex)
            {
                return "按价目折算失败：" + ex.Message;
            }
        }

        private string LocalUsageForRange(long startEpoch, long endEpoch, out long requests, out long tokens, out double cost)
        {
            requests = -1; tokens = -1; cost = -1;
            string python = Proc.FindPython();
            if (python == null) { return "没有找到 python.exe"; }
            string helper = Path.Combine(Loader.ToolsDir(), "ccswitch-claude-calls.py");
            string db = Loader.DbPath();
            if (!File.Exists(helper)) { return "缺少 " + helper; }
            if (!File.Exists(db)) { return "没有找到 CC Switch 数据库"; }
            try
            {
                string stdout, stderr;
                string args = Proc.Quote(helper) + " " + Proc.Quote(db) + " "
                    + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " usage "
                    + startEpoch.ToString(CultureInfo.InvariantCulture) + " " + endEpoch.ToString(CultureInfo.InvariantCulture);
                Proc.Run(python, args, out stdout, out stderr);
                foreach (string line in stdout.Split(new char[] { '\n' }))
                {
                    string body = line.TrimEnd('\r');
                    if (!body.StartsWith("USAGE\t")) { continue; }
                    string[] f = body.Split('\t');
                    if (f.Length < 10) { continue; }
                    long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out requests);
                    long.TryParse(f[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out tokens);
                    double.TryParse(f[9], NumberStyles.Float, CultureInfo.InvariantCulture, out cost);
                    return "";
                }
                return "助手脚本没有返回 USAGE 行";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private static long ReadLong(string[] cells, int index)
        {
            if (index < 0 || index >= cells.Length) { return 0; }
            long value;
            long.TryParse(cells[index].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
            return value;
        }

        private static double ReadDouble(string[] cells, int index)
        {
            if (index < 0 || index >= cells.Length) { return 0; }
            double value;
            double.TryParse(cells[index].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
            return value;
        }

        private static string DayText(string value)
        {
            if (string.IsNullOrEmpty(value)) { return "(未提供日期)"; }
            DateTime when;
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out when))
            {
                return when.ToString("yyyy.MM.dd");
            }
            string text = value.Trim();
            return text.Length > 19 ? text.Substring(0, 19) : text;
        }

        private static string NormHeader(string value)
        {
            var sb = new StringBuilder();
            foreach (char c in value)
            {
                if (char.IsLetterOrDigit(c)) { sb.Append(char.ToLowerInvariant(c)); }
            }
            return sb.ToString();
        }

        private static int FindColumn(string[] norms, string[] aliases)
        {
            foreach (string alias in aliases)
            {
                for (int i = 0; i < norms.Length; i++)
                {
                    if (norms[i] == alias) { return i; }
                }
            }
            return -1;
        }

        private static List<string[]> ParseCsvRows(string body)
        {
            var rows = new List<string[]>();
            if (string.IsNullOrEmpty(body)) { return rows; }
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < body.Length && body[i + 1] == '"') { cell.Append('"'); i++; }
                        else { quoted = false; }
                    }
                    else { cell.Append(c); }
                    continue;
                }
                if (c == '"') { quoted = true; continue; }
                if (c == ',') { cells.Add(cell.ToString()); cell.Length = 0; continue; }
                if (c == '\r') { continue; }
                if (c == '\n')
                {
                    cells.Add(cell.ToString());
                    cell.Length = 0;
                    rows.Add(cells.ToArray());
                    cells.Clear();
                    continue;
                }
                cell.Append(c);
            }
            if (cell.Length > 0 || cells.Count > 0)
            {
                cells.Add(cell.ToString());
                rows.Add(cells.ToArray());
            }
            return rows;
        }

        private TabPage BuildOnboardingTab()
        {
            var page = new TabPage("新手引导");
            page.Padding = new Padding(10, 8, 10, 8);
            page.BackColor = Color.White;
            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            var btnOpenConsole = new Button();
            btnOpenConsole.Text = "打开 OpenCode 控制台创建密钥";
            btnOpenConsole.AutoSize = true;
            btnOpenConsole.Margin = new Padding(0, 4, 10, 0);
            btnOpenConsole.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("https://opencode.ai/console") { UseShellExecute = true }); } catch { }
            };
            bar.Controls.Add(btnOpenConsole);
            var btnGoKey = new Button();
            btnGoKey.Text = "带我去填写 API 密钥";
            btnGoKey.AutoSize = true;
            btnGoKey.Margin = new Padding(0, 4, 10, 0);
            btnGoKey.Click += delegate { SelectDoctorTabAndFocusKey(); };
            bar.Controls.Add(btnGoKey);
            var btnWizard = new Button();
            btnWizard.Text = "打开 4 步向导窗口";
            btnWizard.AutoSize = true;
            btnWizard.Margin = new Padding(0, 4, 10, 0);
            btnWizard.Click += delegate
            {
                try
                {
                    using (OnboardingForm f = new OnboardingForm())
                    {
                        f.ShowDialog(this);
                        if (f.GoToKeyEntry) { SelectDoctorTabAndFocusKey(); }
                    }
                }
                catch { }
            };
            bar.Controls.Add(btnWizard);
            layout.Controls.Add(bar, 0, 0);

            var txt = new TextBox();
            txt.Multiline = true;
            txt.ReadOnly = true;
            txt.ScrollBars = ScrollBars.Both;
            txt.WordWrap = false;
            txt.Dock = DockStyle.Fill;
            txt.BackColor = Color.FromArgb(250, 252, 251);
            txt.ForeColor = Color.FromArgb(17, 17, 17);
            txt.Font = new Font("Microsoft YaHei UI", 10F);
            txt.Text = GuideTexts.MainText();
            layout.Controls.Add(txt, 0, 1);

            var lblTip = new Label();
            lblTip.Dock = DockStyle.Fill;
            lblTip.TextAlign = ContentAlignment.MiddleLeft;
            lblTip.AutoSize = false;
            lblTip.ForeColor = Color.DimGray;
            lblTip.Text = "提示：首次运行自动切到本页；右侧「事件警告」页专门记录图片校验 400 等事件。本页和 4 步向导包含：API 密钥填写、首次使用与一键监测、全部功能/边界、弹窗按钮、图片 400 手动引导、事件风控说明。";
            layout.Controls.Add(lblTip, 0, 2);

            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildEventWarningsTab()
        {
            var page = new TabPage("事件警告");
            page.Padding = new Padding(10, 8, 10, 8);
            page.BackColor = Color.White;

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 4;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 132F));

            var filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Fill;
            filters.WrapContents = true;
            filters.AutoScroll = true;
            filters.BackColor = Color.FromArgb(250, 252, 251);
            filters.Padding = new Padding(4, 2, 4, 2);

            Label l1 = new Label(); l1.Text = "选择事件："; l1.AutoSize = true; l1.Margin = new Padding(0, 8, 4, 0); filters.Controls.Add(l1);
            cboEventType = new ComboBox(); cboEventType.DropDownStyle = ComboBoxStyle.DropDownList; cboEventType.Width = 210; cboEventType.Margin = new Padding(0, 5, 14, 0); cboEventType.MaxDropDownItems = 18; filters.Controls.Add(cboEventType);
            Label l2 = new Label(); l2.Text = "AI工具："; l2.AutoSize = true; l2.Margin = new Padding(0, 8, 4, 0); filters.Controls.Add(l2);
            cboEventApp = new ComboBox(); cboEventApp.DropDownStyle = ComboBoxStyle.DropDownList; cboEventApp.Width = 130; cboEventApp.Margin = new Padding(0, 5, 14, 0); cboEventApp.MaxDropDownItems = 15; filters.Controls.Add(cboEventApp);
            Label l3 = new Label(); l3.Text = "会话："; l3.AutoSize = true; l3.Margin = new Padding(0, 8, 4, 0); filters.Controls.Add(l3);
            cboEventSession = new ComboBox(); cboEventSession.DropDownStyle = ComboBoxStyle.DropDownList; cboEventSession.Width = 360; cboEventSession.Margin = new Padding(0, 5, 14, 0); cboEventSession.MaxDropDownItems = 18; filters.Controls.Add(cboEventSession);
            Label l4 = new Label(); l4.Text = "时间："; l4.AutoSize = true; l4.Margin = new Padding(0, 8, 4, 0); filters.Controls.Add(l4);
            cboEventTime = new ComboBox(); cboEventTime.DropDownStyle = ComboBoxStyle.DropDownList; cboEventTime.Width = 130; cboEventTime.Margin = new Padding(0, 5, 4, 0); cboEventTime.MaxDropDownItems = 10; filters.Controls.Add(cboEventTime);
            cboEventType.SelectedIndexChanged += delegate { if (!eventFilterFilling) RenderEventWarningsView(); };
            cboEventApp.SelectedIndexChanged += delegate { if (!eventFilterFilling) RenderEventWarningsView(); };
            cboEventSession.SelectedIndexChanged += delegate { if (!eventFilterFilling) RenderEventWarningsView(); };
            cboEventTime.SelectedIndexChanged += delegate { if (!eventFilterFilling) RenderEventWarningsView(); };
            layout.Controls.Add(filters, 0, 0);

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = true;
            bar.AutoScroll = true;
            btnEventView = new Button(); btnEventView.Text = "查看完整事件（确认知悉）"; btnEventView.AutoSize = true; btnEventView.Margin = new Padding(0, 5, 8, 0); btnEventView.Click += delegate { OpenSelectedEventDetail(); }; bar.Controls.Add(btnEventView);
            btnEventDelete = new Button(); btnEventDelete.Text = "手动删除选中"; btnEventDelete.AutoSize = true; btnEventDelete.Margin = new Padding(0, 5, 8, 0); btnEventDelete.Click += delegate { DeleteSelectedEvent(); }; bar.Controls.Add(btnEventDelete);
            btnEventRefresh = new Button(); btnEventRefresh.Text = "刷新事件"; btnEventRefresh.AutoSize = true; btnEventRefresh.Margin = new Padding(0, 5, 8, 0); btnEventRefresh.Click += delegate { RefreshEventWarningsNow(); }; bar.Controls.Add(btnEventRefresh);
            lblEventSummary = new Label(); lblEventSummary.AutoSize = true; lblEventSummary.Margin = new Padding(4, 8, 0, 0); lblEventSummary.Text = "事件警告：等待数据…"; bar.Controls.Add(lblEventSummary);
            layout.Controls.Add(bar, 0, 1);

            gridEventWarnings = new DataGridView();
            gridEventWarnings.Dock = DockStyle.Fill;
            StyleGrid(gridEventWarnings);
            gridEventWarnings.MultiSelect = false;
            gridEventWarnings.ReadOnly = true;
            gridEventWarnings.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            AddColumnTo(gridEventWarnings, "time", "时间（本机）", 150);
            AddColumnTo(gridEventWarnings, "status", "状态", 70);
            AddColumnTo(gridEventWarnings, "event", "事件类型", 190);
            AddColumnTo(gridEventWarnings, "app", "AI工具", 125);
            AddColumnTo(gridEventWarnings, "session", "会话名称", 250);
            AddColumnTo(gridEventWarnings, "sid", "会话 ID", 185);
            AddColumnTo(gridEventWarnings, "model", "模型", 155);
            AddColumnTo(gridEventWarnings, "code", "HTTP", 62);
            AddColumnTo(gridEventWarnings, "summary", "摘要 / 原因", 430);
            gridEventWarnings.SelectionChanged += delegate
            {
                if (eventGridUpdating) { return; }
                try
                {
                    if (gridEventWarnings.CurrentRow != null && gridEventWarnings.CurrentRow.Index >= 0 && gridEventWarnings.CurrentRow.Index < eventViewItems.Count)
                    {
                        eventSelectedId = eventViewItems[gridEventWarnings.CurrentRow.Index].Id;
                    }
                }
                catch { }
            };
            gridEventWarnings.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0) { OpenSelectedEventDetail(); }
            };
            gridEventWarnings.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { OpenSelectedEventDetail(); e.Handled = true; }
            };
            layout.Controls.Add(gridEventWarnings, 0, 2);

            txtEventNote = new TextBox();
            txtEventNote.Dock = DockStyle.Fill;
            txtEventNote.Multiline = true;
            txtEventNote.ReadOnly = true;
            txtEventNote.ScrollBars = ScrollBars.Both;
            txtEventNote.WordWrap = false;
            txtEventNote.BackColor = Color.FromArgb(250, 250, 250);
            txtEventNote.ForeColor = Color.FromArgb(17, 17, 17);
            txtEventNote.BorderStyle = BorderStyle.FixedSingle;
            txtEventNote.Font = new Font("Microsoft YaHei UI", 9F);
            txtEventNote.Text = "事件警告页说明：\r\n" +
                "· 本页记录/显示上游失败事件（例如图片校验失败 HTTP 400 / 400101），并明确显示是哪一个 AI 工具、哪一个会话（名称 + 会话 ID）、模型与时间。\r\n" +
                "· 每条记录初始状态为「待确认」。点击事件选中后点「查看完整事件（确认知悉）」（或双击行），阅读完整内容并退出时会弹出确认框；必须选择「已清楚知悉」后，状态才改为「已确认」，并把该会话从事件风控状态移出。\r\n" +
                "· 待确认事件不会被后续同类事件自动覆写；已确认事件可以被程序自动覆写（覆写后重新显示待确认并重新进入事件风控）。事件也可以手动删除；删除未确认事件只移除记录，不解除事件风控。\r\n" +
                "· 事件风控与掉缓存风控不是同一类：掉缓存风控可能自动中断/新会话测试/恢复继续；事件风控（图片校验失败等）程序绝不自动继续、不自动测试、不自动换会话，只能由使用者本人手动操作或由使用者明确授权 AI 工具操作。\r\n" +
                "· 可用上方「选择事件 / AI工具 / 会话 / 时间」四个下拉框筛选查看。";
            layout.Controls.Add(txtEventNote, 0, 3);

            page.Controls.Add(layout);
            RefreshEventFilterOptions();
            return page;
        }

        private EventFilterOption FilterOption(string key, string text)
        {
            return new EventFilterOption(key ?? "", text ?? "");
        }

        private string SelectedFilterKey(ComboBox cbo)
        {
            if (cbo == null) { return ""; }
            EventFilterOption opt = cbo.SelectedItem as EventFilterOption;
            return opt == null ? "" : (opt.Key ?? "");
        }

        private void FillEventFilterCombo(ComboBox cbo, List<EventFilterOption> opts, string selectedKey)
        {
            if (cbo == null) { return; }
            cbo.BeginUpdate();
            try
            {
                cbo.Items.Clear();
                int sel = 0;
                for (int i = 0; i < opts.Count; i++)
                {
                    cbo.Items.Add(opts[i]);
                    if (string.Equals(opts[i].Key, selectedKey, StringComparison.OrdinalIgnoreCase)) { sel = i; }
                }
                if (cbo.Items.Count > 0) { cbo.SelectedIndex = sel; }
            }
            finally { cbo.EndUpdate(); }
        }

        private void RefreshEventFilterOptions()
        {
            if (cboEventType == null || gridEventWarnings == null) { return; }
            string selType = SelectedFilterKey(cboEventType);
            string selApp = SelectedFilterKey(cboEventApp);
            string selSession = SelectedFilterKey(cboEventSession);
            string selTime = SelectedFilterKey(cboEventTime);
            eventFilterFilling = true;
            try
            {
                List<EventWarningItem> all = EventWarningStore.GetAll();
                Dictionary<string, string> typeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> appMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> sessMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (EventWarningItem x in all)
                {
                    if (!typeMap.ContainsKey(x.EventType)) { typeMap[x.EventType] = x.EventLabel; }
                    if (!appMap.ContainsKey(x.AppType)) { appMap[x.AppType] = x.AppLabel; }
                    string sk = x.AppType + "|" + x.SessionId;
                    if (!sessMap.ContainsKey(sk))
                    {
                        string st = x.AppLabel + " / " + x.SessionLabel;
                        if (x.SessionId.Length > 0 && !string.Equals(x.SessionId, x.SessionLabel, StringComparison.OrdinalIgnoreCase)) { st += "（" + x.SessionId + "）"; }
                        sessMap[sk] = st;
                    }
                }
                List<EventFilterOption> opts = new List<EventFilterOption>();
                opts.Add(FilterOption("", "全部事件"));
                List<string> keys = new List<string>(typeMap.Keys);
                keys.Sort(delegate(string a, string b) { return string.CompareOrdinal(typeMap[a], typeMap[b]); });
                foreach (string k in keys) { opts.Add(FilterOption(k, typeMap[k])); }
                FillEventFilterCombo(cboEventType, opts, selType);

                opts = new List<EventFilterOption>();
                opts.Add(FilterOption("", "全部AI工具"));
                keys = new List<string>(appMap.Keys);
                keys.Sort(delegate(string a, string b) { return string.CompareOrdinal(appMap[a], appMap[b]); });
                foreach (string k in keys) { opts.Add(FilterOption(k, appMap[k])); }
                FillEventFilterCombo(cboEventApp, opts, selApp);

                opts = new List<EventFilterOption>();
                opts.Add(FilterOption("", "全部会话"));
                keys = new List<string>(sessMap.Keys);
                keys.Sort(delegate(string a, string b) { return string.CompareOrdinal(sessMap[a], sessMap[b]); });
                foreach (string k in keys) { opts.Add(FilterOption(k, sessMap[k])); }
                FillEventFilterCombo(cboEventSession, opts, selSession);

                opts = new List<EventFilterOption>();
                opts.Add(FilterOption("", "全部时间"));
                opts.Add(FilterOption("1h", "最近 1 小时"));
                opts.Add(FilterOption("24h", "最近 24 小时"));
                opts.Add(FilterOption("7d", "最近 7 天"));
                opts.Add(FilterOption("30d", "最近 30 天"));
                FillEventFilterCombo(cboEventTime, opts, selTime);
            }
            finally { eventFilterFilling = false; }
            RenderEventWarningsView();
        }

        private void RenderEventWarningsView()
        {
            if (gridEventWarnings == null) { return; }
            List<EventWarningItem> all = EventWarningStore.GetAll();
            string fType = SelectedFilterKey(cboEventType);
            string fApp = SelectedFilterKey(cboEventApp);
            string fSession = SelectedFilterKey(cboEventSession);
            string fTime = SelectedFilterKey(cboEventTime);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long minEpoch = 0;
            if (fTime == "1h") { minEpoch = now - 3600; }
            else if (fTime == "24h") { minEpoch = now - 86400; }
            else if (fTime == "7d") { minEpoch = now - 7 * 86400; }
            else if (fTime == "30d") { minEpoch = now - 30 * 86400; }

            int pending = 0, confirmed = 0, shown = 0;
            string keepId = eventSelectedId;
            bool selectedKept = false;
            eventGridUpdating = true;
            try
            {
                gridEventWarnings.Rows.Clear();
                eventViewItems.Clear();
                foreach (EventWarningItem item in all)
                {
                    if (item.Status == "已确认") { confirmed++; } else { pending++; }
                    if (fType.Length > 0 && !string.Equals(item.EventType, fType, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (fApp.Length > 0 && !string.Equals(item.AppType, fApp, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (fSession.Length > 0 && !string.Equals(item.AppType + "|" + item.SessionId, fSession, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (minEpoch > 0 && item.Epoch < minEpoch) { continue; }
                    eventViewItems.Add(item);
                    shown++;
                    int idx = gridEventWarnings.Rows.Add(item.TimeLocal, item.Status, item.EventLabel, item.AppLabel,
                        item.SessionLabel, item.SessionId, item.Model, item.StatusCode, item.Summary);
                    if (item.Status == "已确认")
                    {
                        gridEventWarnings.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(235, 248, 240);
                        gridEventWarnings.Rows[idx].Cells[1].Style.ForeColor = DeepGreen;
                    }
                    else
                    {
                        gridEventWarnings.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 225);
                        gridEventWarnings.Rows[idx].Cells[1].Style.ForeColor = Color.Firebrick;
                    }
                    gridEventWarnings.Rows[idx].Cells[1].Style.Font = new Font(gridEventWarnings.Font, FontStyle.Bold);
                    if (item.Id == keepId)
                    {
                        try { gridEventWarnings.CurrentCell = gridEventWarnings.Rows[idx].Cells[0]; selectedKept = true; } catch { }
                    }
                }
            }
            finally { eventGridUpdating = false; }

            if (!selectedKept)
            {
                if (eventViewItems.Count > 0) { eventSelectedId = eventViewItems[0].Id; }
                else { eventSelectedId = ""; }
            }
            if (lblEventSummary != null)
            {
                lblEventSummary.Text = string.Format("事件警告：共 {0} 条（待确认 {1} / 已确认 {2}）；当前筛选显示 {3} 条　｜　待确认记录不可被自动覆写，也不解除事件风控；需双击/查看完整事件并确认知悉", all.Count, pending, confirmed, shown);
                lblEventSummary.ForeColor = pending > 0 ? Color.Firebrick : DeepGreen;
            }
        }

        private void NotifyEventWarnings(List<string> notices)
        {
            if (notices == null || notices.Count == 0) { return; }
            try
            {
                EnsureTrayIcon();
                trayIcon.BalloonTipTitle = "事件警告（待确认）";
                trayIcon.BalloonTipText = string.Join("；", notices.ToArray());
                trayIcon.BalloonTipIcon = ToolTipIcon.Warning;
                trayIcon.ShowBalloonTip(10000);
            }
            catch { }
        }

        private void RefreshEventWarningsNow()
        {
            if (lastSnap == null)
            {
                RefreshEventFilterOptions();
                return;
            }
            List<string> notices = new List<string>();
            EventWarningStore.ScanSnapshot(lastSnap, notices);
            SessionRiskGuard.SyncEventHolds();
            RenderRiskView();
            RefreshEventFilterOptions();
            NotifyEventWarnings(notices);
        }

        private void OpenSelectedEventDetail()
        {
            if (string.IsNullOrEmpty(eventSelectedId))
            {
                MessageBox.Show(this, "请先在事件列表里选中一条事件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            EventWarningItem item = EventWarningStore.GetById(eventSelectedId);
            if (item == null)
            {
                MessageBox.Show(this, "该事件记录已不存在，列表已刷新。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                RefreshEventFilterOptions();
                return;
            }
            using (EventDetailForm dlg = new EventDetailForm(item))
            {
                dlg.ShowDialog(this);
                if (dlg.ConfirmedNow) { SessionRiskGuard.SyncEventHolds(); }
            }
            RefreshEventFilterOptions();
            RenderRiskView();
        }

        private void DeleteSelectedEvent()
        {
            if (string.IsNullOrEmpty(eventSelectedId))
            {
                MessageBox.Show(this, "请先在事件列表里选中一条事件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            EventWarningItem item = EventWarningStore.GetById(eventSelectedId);
            if (item == null)
            {
                RefreshEventFilterOptions();
                return;
            }
            bool isPending = item.Status != "已确认";
            string msg = "确定手动删除选中的事件记录吗？\r\n\r\n事件：" + item.EventLabel + "\r\n会话：" + item.AppLabel + " / " + item.SessionLabel + "\r\n会话 ID：" + item.SessionId + "\r\n\r\n";
            if (isPending)
            {
                msg += "注意：该事件尚未确认。删除只会移除这条可见记录，不会解除该会话的事件风控；事件风控仍必须由使用者在事件记录中确认知悉后才能移出。是否继续删除记录？";
            }
            else
            {
                msg += "该事件已确认，可以手动删除记录。是否继续？";
            }
            if (MessageBox.Show(this, msg, "确认删除事件记录", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { return; }
            EventWarningStore.Delete(item.Id);
            eventSelectedId = "";
            SessionRiskGuard.SyncEventHolds();
            RenderRiskView();
            RefreshEventFilterOptions();
        }

        private TabPage BuildRiskTab()
        {
            var page = new TabPage("会话风控");
            page.Padding = new Padding(10, 8, 10, 8);
            page.BackColor = Color.White;

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 5;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150F));

            var checks = new FlowLayoutPanel();
            checks.Dock = DockStyle.Fill;
            checks.WrapContents = false;
            chkRiskMonitor = new CheckBox();
            chkRiskMonitor.Text = "启用会话风控监测（缓存命中率异常 / 连续大额请求体）";
            chkRiskMonitor.AutoSize = true;
            chkRiskMonitor.Checked = Loader.ConfigValue("riskMonitor") != "0";
            chkRiskMonitor.Margin = new Padding(0, 4, 16, 0);
            chkRiskMonitor.CheckedChanged += delegate
            {
                Loader.SaveConfigValue("riskMonitor", chkRiskMonitor.Checked ? "1" : "0");
                SessionRiskGuard.Log("会话风控监测：" + (chkRiskMonitor.Checked ? "已开启" : "已关闭"));
                RenderRiskView();
            };
            checks.Controls.Add(chkRiskMonitor);
            chkRiskAuto = new CheckBox();
            chkRiskAuto.Text = "自动执行掉缓存风控的中断 / 新会话 3 次稳定测试 / 恢复继续（会消耗少量测试 token；事件风控永不自动执行）";
            chkRiskAuto.AutoSize = true;
            chkRiskAuto.Checked = Loader.ConfigValue("riskAutoAction") != "0";
            chkRiskAuto.Margin = new Padding(0, 4, 16, 0);
            chkRiskAuto.CheckedChanged += delegate
            {
                Loader.SaveConfigValue("riskAutoAction", chkRiskAuto.Checked ? "1" : "0");
                SessionRiskGuard.Log("自动风控执行：" + (chkRiskAuto.Checked ? "已开启" : "已关闭（仅监测与提示）"));
                RenderRiskView();
            };
            checks.Controls.Add(chkRiskAuto);
            layout.Controls.Add(checks, 0, 0);

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            btnRiskNow = new Button(); btnRiskNow.Text = "立即分析"; btnRiskNow.AutoSize = true; btnRiskNow.Margin = new Padding(0, 4, 8, 0);
            btnRiskNow.Click += delegate { if (lastSnap != null) { SessionRiskGuard.Observe(lastSnap); RenderRiskView(); DrainRiskNotifications(); } };
            bar.Controls.Add(btnRiskNow);
            btnRiskInterrupt = new Button(); btnRiskInterrupt.Text = "中断选中会话"; btnRiskInterrupt.AutoSize = true; btnRiskInterrupt.Margin = new Padding(0, 4, 8, 0);
            btnRiskInterrupt.Click += delegate
            {
                if (riskSelectedKey.Length == 0) { MessageBox.Show(this, "请先在表格里选中一个会话。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (MessageBox.Show(this, "确定向选中的会话发送「中断/停止」指令吗？", "确认中断", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                SessionRiskGuard.ManualInterrupt(riskSelectedKey, false);
                RenderRiskView();
            };
            bar.Controls.Add(btnRiskInterrupt);
            btnRiskProbe = new Button(); btnRiskProbe.Text = "去新会话做 3 次稳定测试"; btnRiskProbe.AutoSize = true; btnRiskProbe.Margin = new Padding(0, 4, 8, 0);
            btnRiskProbe.Click += delegate
            {
                if (riskSelectedKey.Length == 0) { MessageBox.Show(this, "请先在表格里选中一个会话。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                RiskSessionInfo sel = null;
                foreach (RiskSessionInfo x in SessionRiskGuard.GetRows()) { if (string.Equals(x.Key, riskSelectedKey, StringComparison.OrdinalIgnoreCase)) { sel = x; break; } }
                bool alreadyInterrupted = sel != null && sel.Phase == "interrupted";
                if (alreadyInterrupted) { SessionRiskGuard.ManualProbe(riskSelectedKey); }
                else { SessionRiskGuard.ManualInterrupt(riskSelectedKey, true); }
                RenderRiskView();
            };
            bar.Controls.Add(btnRiskProbe);
            btnRiskResume = new Button(); btnRiskResume.Text = "恢复/继续选中会话"; btnRiskResume.AutoSize = true; btnRiskResume.Margin = new Padding(0, 4, 8, 0);
            btnRiskResume.Click += delegate
            {
                if (riskSelectedKey.Length == 0) { MessageBox.Show(this, "请先在表格里选中一个会话。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                SessionRiskGuard.ManualResume(riskSelectedKey);
                RenderRiskView();
            };
            bar.Controls.Add(btnRiskResume);
            btnRiskClear = new Button(); btnRiskClear.Text = "清除风控状态"; btnRiskClear.AutoSize = true; btnRiskClear.Margin = new Padding(0, 4, 8, 0);
            btnRiskClear.Click += delegate
            {
                if (MessageBox.Show(this, "清除全部【普通掉缓存风控】状态与观察计数？（不会清除日志；事件风控不能清除，只能在事件警告页确认知悉后移出）", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                SessionRiskGuard.ClearStates();
                RenderRiskView();
            };
            bar.Controls.Add(btnRiskClear);
            layout.Controls.Add(bar, 0, 1);

            lblRiskStatus = new Label();
            lblRiskStatus.AutoSize = false;
            lblRiskStatus.Dock = DockStyle.Fill;
            lblRiskStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblRiskStatus.ForeColor = DeepGreen;
            lblRiskStatus.Text = "会话风控：等待数据…";
            layout.Controls.Add(lblRiskStatus, 0, 2);

            gridRisk = new DataGridView();
            gridRisk.Dock = DockStyle.Fill;
            StyleGrid(gridRisk);
            AddColumnTo(gridRisk, "app", "应用", 130);
            AddColumnTo(gridRisk, "session", "会话", 280);
            AddColumnTo(gridRisk, "model", "模型", 150);
            AddColumnTo(gridRisk, "age", "新/老", 68);
            AddColumnTo(gridRisk, "pct", "最近命中率", 90);
            AddColumnTo(gridRisk, "state", "风控状态", 150);
            AddColumnTo(gridRisk, "samples", "大请求", 64);
            AddColumnTo(gridRisk, "reason", "触发原因", 360);
            AddColumnTo(gridRisk, "action", "操作记录", 420);
            gridRisk.SelectionChanged += delegate
            {
                if (riskGridUpdating) return;
                try
                {
                    if (gridRisk.CurrentRow != null && gridRisk.CurrentRow.Index >= 0 && gridRisk.CurrentRow.Index < riskRowKeys.Count)
                    {
                        riskSelectedKey = riskRowKeys[gridRisk.CurrentRow.Index];
                    }
                }
                catch { }
            };
            layout.Controls.Add(gridRisk, 0, 3);

            txtRiskLog = new TextBox();
            txtRiskLog.Dock = DockStyle.Fill;
            txtRiskLog.Multiline = true;
            txtRiskLog.ReadOnly = true;
            txtRiskLog.ScrollBars = ScrollBars.Vertical;
            txtRiskLog.WordWrap = false;
            txtRiskLog.BackColor = Color.FromArgb(250, 250, 250);
            txtRiskLog.ForeColor = Color.FromArgb(17, 17, 17);
            txtRiskLog.BorderStyle = BorderStyle.FixedSingle;
            layout.Controls.Add(txtRiskLog, 0, 4);

            page.Controls.Add(layout);
            return page;
        }

        private static string RiskPhaseText(RiskSessionInfo r)
        {
            string phase = r != null ? r.Phase : "normal";
            bool unverified = r != null && r.InterruptUnverified;
            if (phase == "watch") { return "风控观察"; }
            if (phase == "probing") { return unverified ? "测试中（中断未确认）" : "新会话测试中"; }
            if (phase == "interrupted") { return unverified ? "中断已发送（未确认）" : "已中断/暂停"; }
            if (phase == "resume_pending") { return "待恢复"; }
            if (phase == "event_pending") { return "事件待确认（不自动继续）"; }
            if (phase == "event_confirmed") { return "已确认（事件移出风控）"; }
            return "正常";
        }

        private void RenderRiskView()
        {
            if (gridRisk == null) { return; }
            List<RiskSessionInfo> rows = SessionRiskGuard.GetRows();
            string selected = riskSelectedKey;
            riskGridUpdating = true;
            riskRowKeys.Clear();
            gridRisk.Rows.Clear();
            int watching = 0, probing = 0, interrupted = 0, eventPending = 0, eventConfirmed = 0;
            foreach (RiskSessionInfo r in rows)
            {
                if (r.Phase == "watch") { watching++; }
                else if (r.Phase == "probing") { probing++; }
                else if (r.Phase == "interrupted" || r.Phase == "resume_pending") { interrupted++; }
                else if (r.Phase == "event_pending") { eventPending++; }
                else if (r.Phase == "event_confirmed") { eventConfirmed++; }
                string pct = r.LastPct >= 0 ? r.LastPct.ToString("N1", CultureInfo.InvariantCulture) + "%" : "--";
                int idx = gridRisk.Rows.Add(r.AppLabel, r.Label, r.Model, r.IsOld ? "老会话" : "新会话", pct,
                    RiskPhaseText(r), r.BigSeen.ToString(CultureInfo.InvariantCulture), r.Reason, r.LastActionText);
                riskRowKeys.Add(r.Key);
                if (r.Phase == "watch") { gridRisk.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 225); }
                else if (r.Phase == "event_confirmed") { gridRisk.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(235, 248, 240); }
                else if (r.Phase == "probing" || r.Phase == "interrupted" || r.Phase == "resume_pending" || r.Phase == "event_pending")
                {
                    gridRisk.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(253, 236, 234);
                }
                if (r.Key == selected)
                {
                    try { gridRisk.CurrentCell = gridRisk.Rows[idx].Cells[0]; }
                    catch { }
                }
            }
            riskGridUpdating = false;
            if (txtRiskLog != null)
            {
                txtRiskLog.Text = SessionRiskGuard.TextLog();
                txtRiskLog.SelectionStart = txtRiskLog.Text.Length;
                txtRiskLog.ScrollToCaret();
            }
            if (lblRiskStatus != null)
            {
                lblRiskStatus.Text = string.Format("会话风控：监测{0}｜自动执行{1}｜会话 {2} 个（掉缓存观察 {3} / 测试 {4} / 中断待恢复 {5} / 事件待确认 {6} / 已确认 {7}）　掉缓存规则：新会话5/10次、老会话3/5次；新会话连续3次≥500K请求体直接中断；连续3次≥94%算稳定恢复。事件风控（如图片校验 400）不会自动中断/测试/继续，只能在事件警告页确认知悉后移出。",
                    SessionRiskGuard.MonitorEnabled ? "开启" : "关闭", SessionRiskGuard.AutoActionEnabled ? "开启" : "关闭",
                    rows.Count, watching, probing, interrupted, eventPending, eventConfirmed);
                lblRiskStatus.ForeColor = (watching + probing + interrupted + eventPending) > 0 ? Color.FromArgb(150, 70, 0) : DeepGreen;
            }
        }

        private void DrainRiskNotifications()
        {
            List<string> notes = SessionRiskGuard.DrainNotifications();
            if (notes.Count == 0) { return; }
            try
            {
                EnsureTrayIcon();
                trayIcon.BalloonTipTitle = "会话风控";
                trayIcon.BalloonTipText = string.Join("；", notes.ToArray());
                trayIcon.BalloonTipIcon = ToolTipIcon.Warning;
                trayIcon.ShowBalloonTip(8000);
            }
            catch { }
        }

        private void MaybeShowOnboarding()
        {
            if (onboardingShown) { return; }
            if (Loader.ConfigValue("onboardingDone") == "1") { return; }
            string key = Loader.ConfigValue("apiKey");
            if (key.Length > 0 && File.Exists(Loader.ConfigPath())) { return; }
            onboardingShown = true;
            ShowOnboarding();
        }

        private void ShowOnboarding()
        {
            try
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (tabs.TabPages[i].Text == "新手引导") { tabs.SelectedIndex = i; break; }
                }
            }
            catch { }
        }

        private void SelectDoctorTabAndFocusKey()
        {
            try
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (tabs.TabPages[i].Text == "环境自检") { tabs.SelectedIndex = i; break; }
                }
                if (txtCfgKey != null) { txtCfgKey.Focus(); txtCfgKey.SelectAll(); }
            }
            catch { }
        }

        private TabPage BuildDoctorTab()
        {
            var page = new TabPage("环境自检");
            page.Padding = new Padding(10, 8, 10, 8);
            page.AutoScroll = true;

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.ColumnCount = 1;
            layout.RowCount = 10;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 360F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150F));

            var cfgRow = new FlowLayoutPanel();
            cfgRow.Dock = DockStyle.Fill;
            cfgRow.WrapContents = false;
            cfgRow.Controls.Add(PlainLabel("API 密钥（oc_sk_，推理 / 额度 通用）", 8));
            txtCfgKey = new TextBox();
            txtCfgKey.Width = 300;
            txtCfgKey.Margin = new Padding(0, 5, 14, 0);
            txtCfgKey.UseSystemPasswordChar = true;
            txtCfgKey.Text = Loader.ConfigValue("apiKey");
            cfgRow.Controls.Add(txtCfgKey);
            cfgRow.Controls.Add(PlainLabel("CC Switch 数据库", 8));
            txtCfgDb = new TextBox();
            txtCfgDb.Width = 470;
            txtCfgDb.Margin = new Padding(0, 5, 14, 0);
            txtCfgDb.Text = Loader.ConfigValue("dbPath");
            cfgRow.Controls.Add(txtCfgDb);
            btnCfgSave = new Button();
            btnCfgSave.Text = "保存设置";
            btnCfgSave.Size = new Size(100, 28);
            btnCfgSave.Margin = new Padding(0, 4, 10, 0);
            btnCfgSave.FlatStyle = FlatStyle.Flat;
            btnCfgSave.FlatAppearance.BorderSize = 1;
            btnCfgSave.FlatAppearance.BorderColor = DeepGreen;
            btnCfgSave.BackColor = Color.FromArgb(238, 243, 240);
            btnCfgSave.ForeColor = DeepGreen;
            btnCfgSave.UseVisualStyleBackColor = false;
            btnCfgSave.Click += delegate { SaveProgramSettings(); };
            cfgRow.Controls.Add(btnCfgSave);
            btnCfgReset = new Button();
            btnCfgReset.Text = "清空设置";
            btnCfgReset.Size = new Size(88, 28);
            btnCfgReset.Margin = new Padding(0, 4, 10, 0);
            btnCfgReset.FlatStyle = FlatStyle.Flat;
            btnCfgReset.FlatAppearance.BorderSize = 1;
            btnCfgReset.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
            btnCfgReset.BackColor = Color.White;
            btnCfgReset.ForeColor = Color.FromArgb(17, 17, 17);
            btnCfgReset.UseVisualStyleBackColor = false;
            btnCfgReset.Click += delegate { ResetProgramSettings(); };
            cfgRow.Controls.Add(btnCfgReset);
            lblCfgSaved = PlainLabel("", 8);
            lblCfgSaved.ForeColor = DeepGreen;
            cfgRow.Controls.Add(lblCfgSaved);
            layout.Controls.Add(cfgRow, 0, 0);

            var apiRow = new FlowLayoutPanel();
            apiRow.Dock = DockStyle.Fill;
            apiRow.WrapContents = false;
            apiRow.Controls.Add(PlainLabel("额度接口", 8));
            txtCfgEndpoint = new TextBox();
            txtCfgEndpoint.Width = 520;
            txtCfgEndpoint.Margin = new Padding(0, 5, 14, 0);
            txtCfgEndpoint.Text = Loader.ConfigValue("endpoint");
            apiRow.Controls.Add(txtCfgEndpoint);
            apiRow.Controls.Add(PlainLabel("（留空用默认接口；填好密钥后点右侧「一键监测」）", 8));
            btnOneClick = new Button();
            btnOneClick.Text = "一键监测（保存密钥并开始）";
            btnOneClick.Size = new Size(205, 30);
            btnOneClick.Margin = new Padding(8, 3, 8, 0);
            btnOneClick.BackColor = DeepGreen;
            btnOneClick.ForeColor = Color.White;
            btnOneClick.FlatStyle = FlatStyle.Flat;
            btnOneClick.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            btnOneClick.Click += delegate { StartOneClickMonitoring(); };
            apiRow.Controls.Add(btnOneClick);
            layout.Controls.Add(apiRow, 0, 1);

            var promoRow = new FlowLayoutPanel();
            promoRow.Dock = DockStyle.Fill;
            promoRow.WrapContents = false;
            promoRow.Controls.Add(PlainLabel("促销结束(本机)", 8));
            txtPromoEnd = new TextBox();
            txtPromoEnd.Width = 180;
            txtPromoEnd.Margin = new Padding(0, 5, 14, 0);
            txtPromoEnd.Text = Loader.ConfigValue("promoEnd");
            if (txtPromoEnd.Text.Length == 0) { txtPromoEnd.Text = PromoEndDefault; }
            promoRow.Controls.Add(txtPromoEnd);
            promoRow.Controls.Add(PlainLabel("促销倍数(已停用)", 8));
            txtPromoMult = new TextBox();
            txtPromoMult.Width = 50;
            txtPromoMult.Margin = new Padding(0, 5, 14, 0);
            txtPromoMult.Text = Loader.ConfigValue("promoMultiplier");
            if (txtPromoMult.Text.Length == 0) { txtPromoMult.Text = "1"; }
            promoRow.Controls.Add(txtPromoMult);
            lblBaseUsd = PlainLabel("实际使用模型月额度 $", 8);
            promoRow.Controls.Add(lblBaseUsd);
            txtBaseUsd = new TextBox();
            txtBaseUsd.Width = 70;
            txtBaseUsd.Margin = new Padding(0, 5, 14, 0);
            txtBaseUsd.ReadOnly = true;
            txtBaseUsd.TabStop = false;
            txtBaseUsd.BackColor = Color.FromArgb(245, 249, 247);
            txtBaseUsd.Text = Loader.ConfigValue("baseMonthlyUsd");
            if (txtBaseUsd.Text.Length == 0) { txtBaseUsd.Text = ""; }
            promoRow.Controls.Add(txtBaseUsd);
            promoRow.Controls.Add(PlainLabel("促销模型(已停用)", 8));
            txtPromoModels = new TextBox();
            txtPromoModels.Width = 170;
            txtPromoModels.Margin = new Padding(0, 5, 14, 0);
            txtPromoModels.Text = Loader.ConfigValue("promoModels");
            if (txtPromoModels.Text.Length == 0) { txtPromoModels.Text = ""; }
            promoRow.Controls.Add(txtPromoModels);
            promoRow.Controls.Add(PlainLabel("Claude 档位标注", 8));
            txtClaudeLevel = new TextBox();
            txtClaudeLevel.Width = 90;
            txtClaudeLevel.Margin = new Padding(0, 5, 14, 0);
            txtClaudeLevel.Text = Loader.ConfigValue("claudeThinkingLevel");
            promoRow.Controls.Add(txtClaudeLevel);
            promoRow.Controls.Add(PlainLabel("（如 Max；留空则只显示「未标注」）", 8));


            promoRow.Controls.Add(PlainLabel("同一把密钥（自动同步）", 8));
            txtServiceKey = new TextBox();
            txtServiceKey.Width = 300;
            txtServiceKey.Margin = new Padding(0, 5, 14, 0);
            txtServiceKey.UseSystemPasswordChar = true;
            txtServiceKey.Text = Loader.ConfigValue("serviceKey");
            promoRow.Controls.Add(txtServiceKey);
            layout.Controls.Add(promoRow, 0, 2);

            var runRow = new FlowLayoutPanel();
            runRow.Dock = DockStyle.Fill;
            runRow.WrapContents = false;
            btnDoctorRun = new Button();
            btnDoctorRun.Text = "开始检测";
            btnDoctorRun.Size = new Size(120, 32);
            btnDoctorRun.BackColor = DeepGreen;
            btnDoctorRun.ForeColor = Color.White;
            btnDoctorRun.FlatStyle = FlatStyle.Flat;
            btnDoctorRun.Margin = new Padding(0, 4, 12, 0);
            btnDoctorRun.Click += delegate { RunDoctor(); };
            runRow.Controls.Add(btnDoctorRun);

            btnDoctorFix = new Button();
            btnDoctorFix.Text = "诊断 / 修复（Claude 网关 / 区域）";
            btnDoctorFix.Size = new Size(300, 32);
            btnDoctorFix.BackColor = Amber;
            btnDoctorFix.ForeColor = Color.FromArgb(17, 17, 17);
            btnDoctorFix.FlatStyle = FlatStyle.Flat;
            btnDoctorFix.FlatAppearance.BorderSize = 2;
            btnDoctorFix.FlatAppearance.BorderColor = Color.FromArgb(17, 17, 17);
            btnDoctorFix.Margin = new Padding(0, 4, 12, 0);
            btnDoctorFix.Click += delegate { RunDoctorFix(); };
            runRow.Controls.Add(btnDoctorFix);

            btnWrite870 = new Button();
            btnWrite870.Text = "一键写入 870K（Claude 自动压缩阈值）";
            btnWrite870.Size = new Size(300, 32);
            btnWrite870.BackColor = Color.FromArgb(238, 243, 240);
            btnWrite870.ForeColor = DeepGreen;
            btnWrite870.FlatStyle = FlatStyle.Flat;
            btnWrite870.FlatAppearance.BorderSize = 1;
            btnWrite870.FlatAppearance.BorderColor = DeepGreen;
            btnWrite870.UseVisualStyleBackColor = false;
            btnWrite870.Margin = new Padding(0, 4, 12, 0);
            btnWrite870.Click += delegate { WriteCompact870(); };
            runRow.Controls.Add(btnWrite870);

            btnRotateSession = new Button();
            btnRotateSession.Text = "一键轮换会话值（仅 Claude 桌面版）";
            btnRotateSession.Size = new Size(320, 32);
            btnRotateSession.BackColor = Color.FromArgb(255, 244, 235);
            btnRotateSession.ForeColor = Color.FromArgb(150, 70, 0);
            btnRotateSession.FlatStyle = FlatStyle.Flat;
            btnRotateSession.FlatAppearance.BorderSize = 2;
            btnRotateSession.FlatAppearance.BorderColor = Color.FromArgb(200, 120, 30);
            btnRotateSession.UseVisualStyleBackColor = false;
            btnRotateSession.Margin = new Padding(0, 4, 12, 0);
            btnRotateSession.Click += delegate { RotateSessionIds(); };
            runRow.Controls.Add(btnRotateSession);

            chkAuto = new CheckBox();
            chkAuto.Text = "自动刷新";
            chkAuto.AutoSize = true;
            chkAuto.ForeColor = Color.FromArgb(17, 17, 17);
            chkAuto.Margin = new Padding(28, 9, 4, 0);
            chkAuto.Checked = Loader.ConfigValue("autoRefresh") == "1";
            runRow.Controls.Add(chkAuto);

            numAutoSec = new NumericUpDown();
            numAutoSec.Minimum = 15;
            numAutoSec.Maximum = 3600;
            numAutoSec.Value = ParseAutoSeconds();
            numAutoSec.Width = 70;
            numAutoSec.Margin = new Padding(0, 5, 4, 0);
            runRow.Controls.Add(numAutoSec);
            runRow.Controls.Add(PlainLabel("秒（默认关闭；失败静默重试）", 8));

            chkCachePopup = new CheckBox();
            chkCachePopup.Text = "命中率异常弹窗";
            chkCachePopup.AutoSize = true;
            chkCachePopup.ForeColor = Color.FromArgb(17, 17, 17);
            chkCachePopup.Margin = new Padding(24, 9, 4, 0);
            chkCachePopup.Checked = Loader.ConfigValue("cacheAlertPopup") != "0";
            chkCachePopup.CheckedChanged += delegate
            {
                Loader.SaveConfigValue("cacheAlertPopup", chkCachePopup.Checked ? "1" : "0");
            };
            runRow.Controls.Add(chkCachePopup);
            runRow.Controls.Add(PlainLabel("（关掉则仅界面显示）", 8));

            var acctRow = new FlowLayoutPanel();
            acctRow.Dock = DockStyle.Fill;
            acctRow.WrapContents = false;
            acctRow.Controls.Add(PlainLabel("账号档案", 8));
            cboAccount = new ComboBox();
            cboAccount.DropDownStyle = ComboBoxStyle.DropDownList;
            cboAccount.Width = 320;
            cboAccount.Margin = new Padding(0, 5, 10, 0);
            cboAccount.SelectedIndexChanged += delegate { UpdateAccountInfo(); };
            acctRow.Controls.Add(cboAccount);
            btnAccountApply = new Button();
            btnAccountApply.Text = "切换到此账号";
            btnAccountApply.AutoSize = true;
            btnAccountApply.Margin = new Padding(0, 3, 8, 0);
            btnAccountApply.Click += delegate { ApplySelectedAccount(); };
            acctRow.Controls.Add(btnAccountApply);
            btnAccountSave = new Button();
            btnAccountSave.Text = "保存当前为新账号";
            btnAccountSave.AutoSize = true;
            btnAccountSave.Margin = new Padding(0, 3, 8, 0);
            btnAccountSave.Click += delegate { SaveCurrentAsAccount(); };
            acctRow.Controls.Add(btnAccountSave);
            btnAccountDelete = new Button();
            btnAccountDelete.Text = "删除该账号";
            btnAccountDelete.AutoSize = true;
            btnAccountDelete.Margin = new Padding(0, 3, 10, 0);
            btnAccountDelete.Click += delegate { DeleteSelectedAccount(); };
            acctRow.Controls.Add(btnAccountDelete);
            lblAccountInfo = PlainLabel("", 8);
            lblAccountInfo.ForeColor = DeepGreen;
            acctRow.Controls.Add(lblAccountInfo);
            layout.Controls.Add(acctRow, 0, 3);
            LoadAccounts();
            FillAccountCombo();

            layout.Controls.Add(runRow, 0, 4);

            var codexRow = new FlowLayoutPanel();
            codexRow.Dock = DockStyle.Fill;
            codexRow.WrapContents = false;
            btnWrite870Codex = new Button();
            btnWrite870Codex.Text = "一键写入 870K（Codex 自动压缩阈值）";
            btnWrite870Codex.Size = new Size(320, 32);
            btnWrite870Codex.BackColor = Color.FromArgb(238, 243, 240);
            btnWrite870Codex.ForeColor = DeepGreen;
            btnWrite870Codex.FlatStyle = FlatStyle.Flat;
            btnWrite870Codex.FlatAppearance.BorderSize = 1;
            btnWrite870Codex.FlatAppearance.BorderColor = DeepGreen;
            btnWrite870Codex.UseVisualStyleBackColor = false;
            btnWrite870Codex.Margin = new Padding(0, 4, 12, 0);
            btnWrite870Codex.Click += delegate { WriteCompact870Codex(); };
            codexRow.Controls.Add(btnWrite870Codex);
            var lblCodexHint = PlainLabel("识别 Codex 实际调用的模型：仅当该模型支持 1M 上下文时，才向 config.toml 写入 870K 自动压缩阈值；非 1M 或上下文未知时不写入", 8);
            lblCodexHint.ForeColor = Color.DimGray;
            lblCodexHint.Margin = new Padding(0, 9, 0, 0);
            codexRow.Controls.Add(lblCodexHint);
            layout.Controls.Add(codexRow, 0, 5);

            Label lblRotateStatus = new Label();
            lblRotateStatus.Dock = DockStyle.Fill;
            lblRotateStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblRotateStatus.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            lblRotateStatus.ForeColor = Color.FromArgb(150, 70, 0);
            lblRotateStatus.Text = "立即轮换支持状态：Claude 支持轮换｜Codex 暂未设置｜OpenCode 不支持轮换（本程序只对 Claude 桌面版执行轮换）";
            layout.Controls.Add(lblRotateStatus, 0, 6);

            lblDoctorSummary = new Label();
            lblDoctorSummary.Text = "点「开始检测」查看本机环境状态。";
            lblDoctorSummary.AutoSize = false;
            lblDoctorSummary.Dock = DockStyle.Fill;
            lblDoctorSummary.TextAlign = ContentAlignment.MiddleLeft;
            lblDoctorSummary.ForeColor = Color.DimGray;
            layout.Controls.Add(lblDoctorSummary, 0, 7);

            gridDoctor = new DataGridView();
            gridDoctor.Dock = DockStyle.Fill;
            StyleGrid(gridDoctor);
            AddColumnTo(gridDoctor, "item", "检查项", 250);
            AddColumnTo(gridDoctor, "state", "状态", 80);
            AddColumnTo(gridDoctor, "detail", "详情", 640);
            AddColumnTo(gridDoctor, "fix", "解决方法", 600);
            layout.Controls.Add(gridDoctor, 0, 8);

            txtDoctorAdvice = new TextBox();
            txtDoctorAdvice.Dock = DockStyle.Fill;
            txtDoctorAdvice.Multiline = true;
            txtDoctorAdvice.ReadOnly = true;
            txtDoctorAdvice.ScrollBars = ScrollBars.Vertical;
            txtDoctorAdvice.WordWrap = false;
            txtDoctorAdvice.BackColor = Color.White;
            txtDoctorAdvice.ForeColor = Color.FromArgb(17, 17, 17);
            txtDoctorAdvice.BorderStyle = BorderStyle.FixedSingle;
            layout.Controls.Add(txtDoctorAdvice, 0, 9);

            page.Controls.Add(layout);
            return page;
        }

        // ================= 账号档案（多账号切换）=================
        private static string AccountsPath()
        {
            return Path.Combine(Loader.ToolsDir(), "accounts.txt");
        }

        private static string MaskKey(string key)
        {
            if (string.IsNullOrEmpty(key)) { return "(未填)"; }
            if (key.Length <= 10) { return key; }
            return key.Substring(0, 6) + "…" + key.Substring(key.Length - 4);
        }

        private void LoadAccounts()
        {
            accountList.Clear();
            accountCurrentId = "";
            try
            {
                string path = AccountsPath();
                if (!File.Exists(path)) { return; }
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) { continue; }
                    if (line.StartsWith("current=")) { accountCurrentId = line.Substring(8).Trim(); continue; }
                    string[] f = line.Split('|');
                    if (f.Length < 5) { continue; }
                    accountList.Add(new string[] { f[0], f[1], f[2], f[3], f[4] });
                }
            }
            catch { }
        }

        private void SaveAccounts()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# OpenCode Go 账号档案（管道分隔：id|标签|额度/推理密钥 sk-或oc_sk_|用量密钥oc_sk_|额度接口）");
                sb.AppendLine("current=" + accountCurrentId);
                foreach (string[] a in accountList)
                {
                    sb.AppendLine(string.Join("|", a));
                }
                File.WriteAllText(AccountsPath(), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static string AccountDisplay(string[] a)
        {
            return a[1] + "　[" + MaskKey(a[2]) + " / " + MaskKey(a[3]) + "]";
        }

        private void FillAccountCombo()
        {
            if (cboAccount == null) { return; }
            cboAccount.Items.Clear();
            int select = -1;
            for (int i = 0; i < accountList.Count; i++)
            {
                cboAccount.Items.Add(AccountDisplay(accountList[i]));
                if (accountList[i][0] == accountCurrentId) { select = i; }
            }
            if (cboAccount.Items.Count == 0)
            {
                cboAccount.Items.Add("(尚未保存账号，点「保存当前为新账号」)");
                cboAccount.SelectedIndex = 0;
                return;
            }
            cboAccount.SelectedIndex = select >= 0 ? select : 0;
            UpdateAccountInfo();
        }

        // 给账号档案补上“开卡时间”（第 6 列 epoch 秒）：切换/保存账号时自动记录，用于按账号拆分配额
        private static void EnsureAccountSince(List<string[]> list, string id)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i][0] != id) { continue; }
                string[] a = list[i];
                if (a.Length >= 6 && a[5].Length > 0) { return; }
                var b = new string[6];
                for (int k = 0; k < 5; k++) { b[k] = a[k]; }
                b[5] = now.ToString(CultureInfo.InvariantCulture);
                list[i] = b;
                return;
            }
        }

        private string CurrentLabel()
        {
            string known = Loader.ConfigValue("accountLabel");
            if (known.Length > 0) { return known; }
            return "账号 " + DateTime.Now.ToString("MMdd-HHmm");
        }

        private void UpdateAccountInfo()
        {
            if (lblAccountInfo == null) { return; }
            string cur = "当前：" + (Loader.ConfigValue("accountLabel").Length > 0 ? Loader.ConfigValue("accountLabel") : "(尚未识别)");
            string keys = "｜API " + MaskKey(Loader.ConfigValue("apiKey")) + "｜服务 " + MaskKey(Loader.ConfigValue("serviceKey"));
            string tail = "｜本机会话数据日志共用（不随账号隔离）";
            if (accountPendingLabel.Length > 0)
            {
                lblAccountInfo.ForeColor = Color.FromArgb(180, 95, 6);
                lblAccountInfo.Text = "检测到新账号：" + accountPendingLabel + "。点「保存当前为新账号」后可切换" + tail;
                return;
            }
            lblAccountInfo.ForeColor = DeepGreen;
            lblAccountInfo.Text = cur + keys + "｜已保存 " + accountList.Count + " 个账号" + tail;
        }

        // 把账号档案里「当前账号」记录的密钥改成刚保存的值（没有当前记录就跳过）
        private void UpdateCurrentAccountKeys(string apiKey, string serviceKey, string endpoint)
        {
            if (accountList == null || accountList.Count == 0 || accountCurrentId.Length == 0) { return; }
            for (int i = 0; i < accountList.Count; i++)
            {
                string[] a = accountList[i];
                if (a[0] != accountCurrentId) { continue; }
                if (a[2] == apiKey && a[3] == serviceKey && a[4] == endpoint) { return; }
                a[2] = apiKey;
                a[3] = serviceKey;
                a[4] = endpoint;
                SaveAccounts();
                return;
            }
        }

        private void ApplySelectedAccount()
        {
            int i = cboAccount == null ? -1 : cboAccount.SelectedIndex;
            if (i < 0 || i >= accountList.Count)
            {
                if (lblAccountInfo != null) { lblAccountInfo.ForeColor = Color.Firebrick; lblAccountInfo.Text = "没有可切换的账号，先点「保存当前为新账号」。"; }
                return;
            }
            string[] a = accountList[i];
            Loader.SaveConfigValue("apiKey", a[2]);
            Loader.SaveConfigValue("serviceKey", a[3]);
            Loader.SaveConfigValue("endpoint", a[4]);
            Loader.SaveConfigValue("accountLabel", a[1]);
            if (txtCfgKey != null) { txtCfgKey.Text = a[2]; }
            if (txtServiceKey != null) { txtServiceKey.Text = a[3]; }
            if (txtOfficialKey != null) { txtOfficialKey.Text = a[3]; }
            if (txtCfgEndpoint != null) { txtCfgEndpoint.Text = a[4]; }
            accountCurrentId = a[0];
            accountPendingLabel = "";
            EnsureAccountSince(accountList, accountCurrentId);
            SaveAccounts();
            if (lblAccountInfo != null)
            {
                lblAccountInfo.ForeColor = Color.FromArgb(14, 116, 144);
                lblAccountInfo.Text = "已切换到：" + a[1] + "。即刷新；5 小时 / 本周 / 本月 的已用%与重置时间均以新工作区返回为准｜本机会话数据日志共用";
            }
            RefreshData();
        }

        private void SaveCurrentAsAccount()
        {
            string apiKey = txtCfgKey != null ? txtCfgKey.Text.Trim() : Loader.ConfigValue("apiKey");
            if (apiKey.Length == 0)
            {
                var keyWarn = new List<string>();
                string resolved = Loader.FindKey(keyWarn);
                if (!string.IsNullOrEmpty(resolved)) { apiKey = resolved.Trim(); }
            }
            string serviceKey = txtServiceKey != null ? txtServiceKey.Text.Trim() : Loader.ConfigValue("serviceKey");
            if (serviceKey.Length == 0 && txtOfficialKey != null) { serviceKey = txtOfficialKey.Text.Trim(); }
            if (serviceKey.Length == 0 && apiKey.StartsWith("oc_sk_", StringComparison.OrdinalIgnoreCase)) { serviceKey = apiKey; }
            string endpoint = txtCfgEndpoint != null ? txtCfgEndpoint.Text.Trim() : Loader.ConfigValue("endpoint");
            if (apiKey.Length == 0 && serviceKey.Length == 0)
            {
                if (lblAccountInfo != null) { lblAccountInfo.ForeColor = Color.Firebrick; lblAccountInfo.Text = "保存失败：当前没有 API 密钥 / 服务密钥。"; }
                return;
            }
            string label = accountPendingLabel.Length > 0 ? accountPendingLabel : CurrentLabel();
            string id = "";
            for (int i = 0; i < accountList.Count; i++)
            {
                if (accountList[i][2] == apiKey && accountList[i][3] == serviceKey) { id = accountList[i][0]; accountList[i][1] = label; break; }
            }
            if (id.Length == 0)
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 8);
                accountList.Add(new string[] { id, label, apiKey, serviceKey, endpoint });
            }
            accountCurrentId = id;
            accountPendingLabel = "";
            EnsureAccountSince(accountList, accountCurrentId);
            SaveAccounts();
            FillAccountCombo();
            if (lblAccountInfo != null)
            {
                lblAccountInfo.ForeColor = DeepGreen;
                lblAccountInfo.Text = "已保存为账号档案：" + label + "（日后可在上方下拉框一键切换）";
            }
        }

        private void DeleteSelectedAccount()
        {
            int i = cboAccount == null ? -1 : cboAccount.SelectedIndex;
            if (i < 0 || i >= accountList.Count) { return; }
            string id = accountList[i][0];
            accountList.RemoveAt(i);
            if (accountCurrentId == id) { accountCurrentId = ""; }
            SaveAccounts();
            FillAccountCombo();
            if (lblAccountInfo != null) { lblAccountInfo.ForeColor = Color.DimGray; lblAccountInfo.Text = "已删除该账号档案（不影响当前密钥）"; }
        }

        // 限制 AutoSize 标签的最大宽度：避免超长文案把整个页面撑宽（否则整页出现横向滚动条、上方区域跟着移动）
        private static void BoundAutoSizeLabels(Control root, int maxWidth)
        {
            foreach (Control c in root.Controls)
            {
                Label lb = c as Label;
                if (lb != null && lb.AutoSize) { lb.MaximumSize = new Size(maxWidth, 0); }
                if (c.Controls.Count > 0) { BoundAutoSizeLabels(c, maxWidth); }
            }
        }

        private static Label PlainLabel(string text, int top)
        {
            var label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.ForeColor = Color.FromArgb(17, 17, 17);
            label.Margin = new Padding(0, top, 6, 0);
            return label;
        }

        private void OnDaysChanged()
        {
            if (daysFilling || numDays == null) { return; }
            int wanted = (int)numDays.Value;
            if (subscriptionDays > 0 && wanted == subscriptionDays)
            {
                manualDays = false;
                UpdateDaysHint();
                return;
            }
            DateTime start = DateTime.Today.AddDays(-1 * (wanted - 1));
            string question = string.Format(
                "把统计区间改成 {0} 天？\r\n\r\n区间：{1:yyyy.MM.dd} ~ {2:yyyy.MM.dd}（本机时间）\r\n\r\n这会改变额度页、实际调用、按小时分布、缓存命中、Token 曲线等所有「按统计天数」的口径；官方用量页与窗口余量不受影响。\r\n\r\n确认后请点「刷新查询」重新取数。",
                wanted, start, DateTime.Today);
            DialogResult answer = MessageBox.Show(this, question, "确认统计天数",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (answer != DialogResult.OK)
            {
                daysFilling = true;
                try
                {
                    numDays.Value = manualDays ? numDays.Value : Math.Max(1, Math.Min(90, subscriptionDays > 0 ? subscriptionDays : 1));
                    if (!manualDays && subscriptionDays > 0) { numDays.Value = Math.Min(90, subscriptionDays); }
                }
                finally
                {
                    daysFilling = false;
                }
                UpdateDaysHint();
                return;
            }
            manualDays = true;
            SyncDaysCombos(wanted);
            UpdateDaysHint();
            RenderChart();
            RefreshData(false);
        }

        private ComboBox CreateDaysCombo()
        {
            ComboBox cbo = new ComboBox();
            cbo.DropDownStyle = ComboBoxStyle.DropDownList;
            cbo.Width = 96;
            foreach (int d in new int[] { 1, 3, 7, 14, 30, 90 })
            {
                cbo.Items.Add(d.ToString(CultureInfo.InvariantCulture) + " 天");
            }
            cbo.SelectedIndex = 0;
            return cbo;
        }

        private static void SyncOneDaysCombo(ComboBox cbo, int days)
        {
            if (cbo == null) { return; }
            string label = days.ToString(CultureInfo.InvariantCulture) + " 天";
            int idx = cbo.Items.IndexOf(label);
            if (idx < 0) { idx = cbo.Items.Add(label); }
            cbo.SelectedIndex = idx;
        }

        private void SyncDaysCombos(int days)
        {
            daysComboSync = true;
            try
            {
                SyncOneDaysCombo(cboChartDays, days);
                SyncOneDaysCombo(cboHourlyDays, days);
            }
            finally { daysComboSync = false; }
        }

        private void OnPageDaysSelected(ComboBox cbo)
        {
            if (daysComboSync || numDays == null) { return; }
            if (cbo == null || cbo.SelectedItem == null) { return; }
            string text = Convert.ToString(cbo.SelectedItem) ?? "";
            int sp = text.IndexOf(' ');
            if (sp > 0) { text = text.Substring(0, sp); }
            int days;
            if (!int.TryParse(text, out days) || days <= 0) { return; }
            days = Math.Max((int)numDays.Minimum, Math.Min((int)numDays.Maximum, days));
            manualDays = true;
            daysFilling = true;
            try
            {
                if ((int)numDays.Value != days) { numDays.Value = days; }
            }
            finally { daysFilling = false; }
            UpdateDaysHint();
            SyncDaysCombos(days);
            RenderChart();
            RefreshData(false);
        }

        private void ResetDaysToSubscription()
        {
            manualDays = false;
            ApplySubscriptionDays();
            SyncDaysCombos((int)numDays.Value);
            UpdateDaysHint();
            RenderChart();
            RefreshData(false);
        }

        private void ApplySubscriptionDays()
        {
            if (numDays == null || subscriptionDays <= 0 || manualDays) { return; }
            daysFilling = true;
            try
            {
                int value = Math.Max(1, Math.Min(90, subscriptionDays));
                if ((int)numDays.Value != value) { numDays.Value = value; }
            }
            finally
            {
                daysFilling = false;
            }
        }

        private void UpdateDaysHint()
        {
            if (lblDaysHint == null) { return; }
            DateTime start = DateTime.Today.AddDays(-1 * ((int)(numDays == null ? 1 : numDays.Value) - 1));
            if (manualDays)
            {
                lblDaysHint.Text = string.Format("统计区间：{0:yyyy.MM.dd} ~ {1:yyyy.MM.dd}（手动指定）", start, DateTime.Today);
                lblDaysHint.ForeColor = Color.DarkGoldenrod;
            }
            else if (subscriptionDays > 0)
            {
                lblDaysHint.Text = string.Format("统计区间：{0:yyyy.MM.dd} ~ {1:yyyy.MM.dd}（套餐订阅初始日起 {2} 天）", start, DateTime.Today, subscriptionDays);
                lblDaysHint.ForeColor = DeepGreen;
            }
            else
            {
                lblDaysHint.Text = "统计区间：等待额度接口返回订阅周期（先点刷新查询）";
                lblDaysHint.ForeColor = Color.DimGray;
            }
        }

        private static void SaveAccountLabel(string label)
        {
            try
            {
                string path = Loader.ConfigPath();
                string text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "{}";
                string quoted = Loader.Quote(label);
                if (text.IndexOf("\"accountLabel\"", StringComparison.Ordinal) >= 0)
                {
                    text = System.Text.RegularExpressions.Regex.Replace(text,
                        "\"accountLabel\"\\s*:\\s*\"[^\"]*\"", "\"accountLabel\": " + quoted);
                }
                else
                {
                    int brace = text.LastIndexOf('}');
                    if (brace < 0) { return; }
                    string head = text.Substring(0, brace).TrimEnd();
                    string tail = text.Substring(brace);
                    bool needComma = head.Length > 1 && !head.EndsWith(",");
                    text = head + (needComma ? "," : "") + Environment.NewLine + "  \"accountLabel\": " + quoted + Environment.NewLine + tail;
                }
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static string ProbeOfficialUsage(string key, out string accountLabel)
        {
            accountLabel = "";
            try
            {
                try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072; } catch { }
                string url = "https://opencode.ai/console/api/v2/usage/export?range=7d";
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "opencode-go-usage/2.4";
                request.Accept = "text/csv";
                request.Headers["Authorization"] = "Bearer " + key;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    string body = reader.ReadToEnd();
                    string[] lines = body.Split(new char[] { '\n' });
                    if (lines.Length == 0 || lines[0].Trim().Length == 0) { return "接口返回空内容（该工作区近 7 天没有任何用量记录）"; }
                    string[] head = lines[0].TrimEnd('\r').Split(',');
                    int nameCol = -1, mailCol = -1, idCol = -1;
                    for (int i = 0; i < head.Length; i++)
                    {
                        string cell = head[i].Trim().Trim('"');
                        if (cell == "user_name" || cell == "service_account_name") { nameCol = i; }
                        if (cell == "user_email") { mailCol = i; }
                        if (cell == "user_id") { idCol = i; }
                    }
                    for (int r = 1; r < lines.Length; r++)
                    {
                        string row = lines[r].TrimEnd('\r');
                        if (row.Trim().Length == 0) { continue; }
                        string[] cells = row.Split(',');
                        if (nameCol >= 0 && nameCol < cells.Length) { accountLabel = cells[nameCol].Trim().Trim('"'); }
                        if (accountLabel.Length == 0 && mailCol >= 0 && mailCol < cells.Length) { accountLabel = cells[mailCol].Trim().Trim('"'); }
                        if (accountLabel.Length == 0 && idCol >= 0 && idCol < cells.Length) { accountLabel = cells[idCol].Trim().Trim('"'); }
                        if (accountLabel.Length > 0) { break; }
                    }
                    return "";
                }
            }
            catch (WebException ex)
            {
                var http = ex.Response as HttpWebResponse;
                int code = http == null ? 0 : (int)http.StatusCode;
                if (code == 401) { return "HTTP 401：密钥缺失 / 无效 / 过期 / 已撤销"; }
                if (code == 403) { return "HTTP 403：v2 用量接口拒绝——通常表示这把密钥没有「读用量」权限（Keys 页把权限设为 All）；旧密钥建议重建一把再试"; }
                if (code == 400) { return "HTTP 400：请求参数不被接受"; }
                return "请求失败：" + ex.Message;
            }
            catch (Exception ex)
            {
                return "请求失败：" + ex.Message;
            }
        }

        private static bool IsPeakUtc(DateTime utc)
        {
            if (utc.DayOfWeek == DayOfWeek.Saturday || utc.DayOfWeek == DayOfWeek.Sunday) { return false; }
            int hour = utc.Hour;
            return (hour >= 1 && hour < 4) || (hour >= 6 && hour < 10);
        }

        private static string PeakLiveText()
        {
            DateTime utc = DateTime.UtcNow;
            bool peak = IsPeakUtc(utc);
            DateTime cursor = new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, DateTimeKind.Utc);
            DateTime edge = cursor;
            for (int i = 0; i < 8 * 24 * 60; i++)
            {
                edge = cursor.AddMinutes(i);
                if (IsPeakUtc(edge) != peak) { break; }
            }
            DateTime edgeLocal = edge.ToLocalTime();
            if (peak)
            {
                return string.Format("当前：Peak 中（单价 ×2），本段 {0:MM-dd HH:mm} 结束（北京）", edgeLocal);
            }
            return string.Format("当前：Off-Peak（单价 ×1），下一个 Peak 段 {0:MM-dd HH:mm} 开始（北京）", edgeLocal);
        }

        private void UpdatePeakState()
        {
            if (lblPeak == null) { return; }
            string text = PeakStaticText + "　" + PeakLiveText();
            if (lblPeak.Text != text)
            {
                lblPeak.Text = text;
                lblPeak.ForeColor = IsPeakUtc(DateTime.UtcNow) ? Color.FromArgb(180, 95, 0) : DeepGreen;
            }
        }

        private void UpdateAutoState(string lastResult)
        {
            if (lblAutoState == null) { return; }
            bool on = chkAuto != null && chkAuto.Checked;
            int seconds = numAutoSec == null ? 60 : (int)numAutoSec.Value;
            if (on)
            {
                lblAutoState.Text = string.Format("自动刷新：开启中（每 {0} 秒）{1}",
                    seconds, string.IsNullOrEmpty(lastResult) ? "" : "，最近 " + lastResult);
                lblAutoState.ForeColor = DeepGreen;
            }
            else
            {
                lblAutoState.Text = "自动刷新：未开启（在「环境自检」页勾选「自动刷新」并保存设置即可开启）";
                lblAutoState.ForeColor = Color.FromArgb(150, 120, 40);
            }
        }

        private static int ParseAutoSeconds()
        {
            int value;
            if (int.TryParse(Loader.ConfigValue("autoRefreshSeconds"), out value) && value >= 15 && value <= 3600)
            {
                return value;
            }
            return 60;
        }

        private void AutoRefreshTick()
        {
            // 刚修过 Claude 侧配置：等 Claude 重启后自动复查一次
            if (pendingRestartCheck != DateTime.MinValue && Loader.ClaudeRestartedAfter(pendingRestartCheck))
            {
                pendingRestartCheck = DateTime.MinValue;
                if (lblStatus != null)
                {
                    lblStatus.ForeColor = Color.DarkGoldenrod;
                    lblStatus.Text = "Claude 已重启 → 后台复核中（联网探测最多 20 秒，界面可继续用）…";
                }
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string note = "";
                    string label = "";
                    probeTimeoutMs = 20000;   // 自动复核：最多等 20 秒
                    try { note = ProbeOfficialUsage(Loader.ConfigValue("serviceKey"), out label); }
                    catch (Exception ex) { note = "探测异常：" + ex.Message; }
                    probeTimeoutMs = 60000;
                    doctorProbeNote = note;
                    doctorProbeLabel = label;
                    doctorProbeValid = true;
                    try { BeginInvoke((MethodInvoker)delegate { RunDoctor(); }); }
                    catch { }
                });
            }
            AutoRefreshTickCore();
        }

        private void AutoRefreshTickCore()
        {
            if (chkAuto == null || !chkAuto.Checked) { return; }
            if (btnRefresh != null && !btnRefresh.Enabled) { return; }
            autoSuppressErrors = true;
            try
            {
                RefreshData(true);
            }
            finally
            {
                autoSuppressErrors = false;
            }
        }

        private void SelectMainTab(string title)
        {
            try
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (tabs.TabPages[i].Text == title) { tabs.SelectedIndex = i; break; }
                }
            }
            catch { }
        }

        // 新用户主入口：验证密钥/网络 → 保存设置 → 开启自动刷新与风控 → 切到额度页显示结果。
        private void StartOneClickMonitoring()
        {
            if (oneClickRunning) { return; }
            if (txtCfgKey == null) { return; }
            string key = (txtCfgKey.Text ?? "").Trim();
            if (key.Length == 0 && txtOfficialKey != null) { key = (txtOfficialKey.Text ?? "").Trim(); }
            if (key.Length == 0)
            {
                MessageBox.Show(this, "请先在第一行填写 OpenCode API 密钥（oc_sk_ 开头），再点「一键监测（保存密钥并开始）」。", "还缺 API 密钥", MessageBoxButtons.OK, MessageBoxIcon.Information);
                try { txtCfgKey.Focus(); } catch { }
                return;
            }
            if (!key.StartsWith("oc_sk_", StringComparison.OrdinalIgnoreCase))
            {
                DialogResult dr = MessageBox.Show(this, "当前密钥不是 oc_sk_ 开头。OpenCode Go 新账号通常使用 oc_sk_ 统一密钥。\r\n\r\n仍要用这个密钥尝试一键监测吗？", "密钥格式提醒", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) { return; }
            }
            txtCfgKey.Text = key;
            if (txtServiceKey != null) { txtServiceKey.Text = key; }
            if (txtOfficialKey != null) { txtOfficialKey.Text = key; }
            if (chkAuto != null) { chkAuto.Checked = true; }
            if (numAutoSec != null) { numAutoSec.Value = 60; }
            if (chkCachePopup != null) { chkCachePopup.Checked = true; }
            if (chkRiskMonitor != null) { chkRiskMonitor.Checked = true; }
            SaveProgramSettings(true);
            if (lblCfgSaved != null && (lblCfgSaved.Text ?? "").StartsWith("保存失败", StringComparison.Ordinal))
            {
                return;
            }
            oneClickRunning = true;
            if (btnOneClick != null) { btnOneClick.Enabled = false; }
            SetStatus("一键监测：正在验证 API 密钥与网络…", Color.DarkGoldenrod);
            Cursor = Cursors.WaitCursor;
            string profileText = RuntimeProfile.Summary();
            string keyForTest = key;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    string body = Loader.FetchQuota(keyForTest);
                    if (string.IsNullOrEmpty(body) || body.IndexOf("percent", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        error = "接口返回里没有额度字段，请确认密钥权限与接口地址。";
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                watch.Stop();
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        oneClickRunning = false;
                        if (btnOneClick != null) { btnOneClick.Enabled = true; }
                        Cursor = Cursors.Default;
                        if (error != null)
                        {
                            if (chkAuto != null) { chkAuto.Checked = false; }
                            autoTimer.Stop();
                            Loader.SaveConfigValue("autoRefresh", "0");
                            if (lblCfgSaved != null)
                            {
                                lblCfgSaved.ForeColor = Color.Firebrick;
                                lblCfgSaved.Text = "一键监测未启动：" + error;
                            }
                            SetStatus("一键监测未通过：" + error, Color.Firebrick);
                            MessageBox.Show(this,
                                "密钥/网络验证没有通过，自动监测未启动。\r\n\r\n" + error
                                + "\r\n\r\n请检查：\r\n· 密钥是否为 oc_sk_ 开头且完整（没有多余空格）；\r\n· 当前网络/代理能否访问 OpenCode 官方接口；\r\n· 密钥是否在官网被删除或停用。\r\n\r\n处理后回到本页，再点一次「一键监测」。",
                                "一键监测未通过", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        string now = DateTime.Now.ToString("HH:mm:ss");
                        if (lblCfgSaved != null)
                        {
                            lblCfgSaved.ForeColor = DeepGreen;
                            lblCfgSaved.Text = "一键监测已启动（" + now + "）：密钥验证通过（" + watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " 秒）；自动刷新 60 秒；命中率异常弹窗与会话风控监测已开启。";
                        }
                        SetStatus("一键监测已启动（" + now + "），正在拉取最新额度与用量…", DeepGreen);
                        SelectMainTab("额度");
                        RefreshData(false);
                        Loader.AppendAutoRefreshLog("一键监测", "已启动：密钥验证通过；60 秒自动刷新；风控监测启用；" + profileText);
                        try
                        {
                            MessageBox.Show(this,
                                "一键监测已启动！\r\n\r\n· API 密钥与额度接口验证通过（" + watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " 秒）；\r\n· 自动刷新：已开启，每 60 秒一次；\r\n· 缓存命中率异常弹窗：已开启；\r\n· 会话风控监测：已开启（自动执行按「会话风控」页当前开关为准）；\r\n\r\n本机运行环境与脚本识别：\r\n" + profileText + "\r\n\r\n已切到「额度」页并开始拉取最新数据。详细说明随时看「新手引导」页签。",
                                "一键监测已启动", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch { }
                    });
                }
                catch { }
            });
        }

        private void SaveProgramSettings(bool quiet = false)
        {
            try
            {
                // OpenCode Go 现在只有一把 oc_sk_ 密钥：推理 / 额度 / 官方用量 通用，不再区分“API 密钥 / 服务密钥”。
                // 三处输入框任一填写都视为同一把：优先取 oc_sk_ 的那个，其次取第一个非空值，然后三处一起同步。
                string prevKeyValue = Loader.ConfigValue("apiKey");
                string apiKeyValue = txtCfgKey == null ? "" : txtCfgKey.Text.Trim();
                string serviceKeyValue = txtServiceKey == null ? "" : txtServiceKey.Text.Trim();
                string officialKeyValue = txtOfficialKey == null ? "" : txtOfficialKey.Text.Trim();
                string unified = "";
                foreach (string cand in new string[] { apiKeyValue, serviceKeyValue, officialKeyValue })
                {
                    if (cand.StartsWith("oc_sk_", StringComparison.OrdinalIgnoreCase)) { unified = cand; break; }
                }
                if (unified.Length == 0)
                {
                    foreach (string cand in new string[] { apiKeyValue, serviceKeyValue, officialKeyValue })
                    {
                        if (cand.Length > 0) { unified = cand; break; }
                    }
                }
                string keyNote = "";
                if (unified.Length > 0)
                {
                    apiKeyValue = unified;
                    serviceKeyValue = unified;
                    if (txtCfgKey != null && txtCfgKey.Text.Trim() != unified) { txtCfgKey.Text = unified; }
                    if (txtServiceKey != null && txtServiceKey.Text.Trim() != unified) { txtServiceKey.Text = unified; }
                    if (txtOfficialKey != null && txtOfficialKey.Text.Trim() != unified) { txtOfficialKey.Text = unified; }
                    if (unified.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
                    {
                        keyNote = "；提示：OpenCode Go 已不再支持 sk- 开头密钥，请改用 oc_sk_ 统一密钥（推理 / 额度 / 官方用量 同一把）";
                    }
                }
                Loader.SaveConfig(
                    apiKeyValue,
                    txtCfgDb.Text.Trim(),
                    txtCfgEndpoint.Text.Trim(),
                    serviceKeyValue,
                    txtPromoEnd == null ? "" : txtPromoEnd.Text.Trim(),
                    txtPromoMult == null ? "" : txtPromoMult.Text.Trim(),
                    txtBaseUsd == null ? "" : txtBaseUsd.Text.Trim(),
                    txtPromoModels == null ? "" : txtPromoModels.Text.Trim(),
                    "",
                    txtOfficialAccount == null ? "" : txtOfficialAccount.Text.Trim(),
                    chkAuto != null && chkAuto.Checked,
                    numAutoSec == null ? "60" : ((int)numAutoSec.Value).ToString(CultureInfo.InvariantCulture));
                Loader.SaveConfigValue("claudeThinkingLevel", txtClaudeLevel == null ? "" : txtClaudeLevel.Text.Trim());
                // 同步账号档案里「当前账号」的密钥：否则账号档案「当前：… API oc_sk_…」和下拉框仍是旧钥匙，
                // 再点「切换到此账号」还会把旧密钥写回来（表现就是“保存了之前已有的密钥”）。
                UpdateCurrentAccountKeys(apiKeyValue, serviceKeyValue, txtCfgEndpoint == null ? "" : txtCfgEndpoint.Text.Trim());
                FillAccountCombo();
                UpdateAccountInfo();
                string limitNote = WriteLimitConfig();
                if (autoTimer != null)
                {
                    autoTimer.Interval = Math.Max(15, (int)numAutoSec.Value) * 1000;
                    if (chkAuto.Checked) { autoTimer.Start(); } else { autoTimer.Stop(); }
                }
                UpdateAutoState("");
                Loader.AppendAutoRefreshLog(chkAuto != null && chkAuto.Checked ? "已开启" : "已关闭",
                    "间隔 " + (numAutoSec == null ? 60 : (int)numAutoSec.Value) + " 秒；保存设置");
                if (lblCfgSaved != null)
                {
                    lblCfgSaved.Text = "已保存（" + DateTime.Now.ToString("HH:mm:ss") + "）；自动刷新：" +
                        (chkAuto != null && chkAuto.Checked ? ("已开启（" + (int)numAutoSec.Value + " 秒）") : "未开启") +
                        "；密钥：oc_sk_ 统一密钥（推理 / 额度 / 官方用量），三处输入框已自动同步；" + limitNote + keyNote;
                    lblCfgSaved.ForeColor = DeepGreen;
                }
                if (unified.Length > 0)
                {
                    bool firstKeySave = Loader.ConfigValue("onboardingKeySaved") != "1";
                    bool keyChanged = !string.Equals(prevKeyValue, unified, StringComparison.Ordinal);
                    Loader.SaveConfigValue("onboardingKeySaved", "1");
                    if (Loader.ConfigValue("onboardingDone") != "1") { Loader.SaveConfigValue("onboardingDone", "1"); }
                    if (!quiet && (firstKeySave || keyChanged))
                    {
                        string masked = unified.Length > 10 ? (unified.Substring(0, 6) + "…" + unified.Substring(unified.Length - 4)) : "已填写";
                        try
                        {
                            MessageBox.Show(this,
                                "API 密钥保存成功！\r\n\r\n密钥：" + masked
                                + "\r\n已同步到：环境自检（额度 / 推理）、官方用量、当前账号档案。\r\n\r\n下一步：点主界面顶部「刷新查询」即可拉取最新额度与官方用量；如果要看逐条请求，请到「控制台日志」页导入网页导出的 JSON/CSV。",
                                "保存成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch { }
                    }
                }
                if (!quiet) { RefreshData(); }
            }
            catch (Exception ex)
            {
                if (lblCfgSaved != null)
                {
                    lblCfgSaved.Text = "保存失败：" + ex.Message;
                    lblCfgSaved.ForeColor = Color.Firebrick;
                }
            }
        }

        private void UpdateActualMonthlyQuotaDisplay(Snapshot snap)
        {
            if (snap == null || txtBaseUsd == null) { return; }
            try
            {
                string latestModel = "";
                string model = "";
                LimitRow found = null;
                if (snap.Conn != null)
                {
                    foreach (ConnRow r in snap.Conn)
                    {
                        string m = (r.ActualModel ?? "").Trim();
                        if (m.Length == 0 || m == "--") { continue; }
                        if (latestModel.Length == 0) { latestModel = m; }
                        foreach (LimitRow row in snap.Limits)
                        {
                            if (string.Equals(row.Model, m, StringComparison.OrdinalIgnoreCase))
                            {
                                model = m;
                                found = row;
                                break;
                            }
                        }
                        if (found != null) { break; }
                    }
                }
                if (found == null && latestModel.Length == 0)
                {
                    string expected = txtExpected == null ? "" : txtExpected.Text.Trim();
                    if (expected.Length == 0) { expected = (snap.ExpectedModel ?? "").Trim(); }
                    foreach (LimitRow row in snap.Limits)
                    {
                        if (string.Equals(row.Model, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            model = expected;
                            found = row;
                            break;
                        }
                    }
                }
                if (found == null && latestModel.Length == 0 && snap.Limits.Count == 1)
                {
                    found = snap.Limits[0];
                    model = found.Model;
                }
                if (found == null)
                {
                    if (latestModel.Length == 0) { latestModel = (snap.ExpectedModel ?? "").Trim(); }
                    if (lblBaseUsd != null)
                    {
                        lblBaseUsd.Text = "实际使用模型月额度 $（" + (latestModel.Length > 0 ? latestModel : "未识别") + "，未匹配）";
                    }
                    txtBaseUsd.Text = "未匹配";
                    return;
                }
                double usd = found.EffectiveUsd > 0 ? found.EffectiveUsd : found.BaseUsd;
                string txt = usd > 0 ? usd.ToString("0.##", CultureInfo.InvariantCulture) : "";
                if (lblBaseUsd != null) { lblBaseUsd.Text = "实际使用模型月额度 $（" + model + "）"; }
                bool changed = txtBaseUsd.Text.Trim() != txt;
                if (changed)
                {
                    txtBaseUsd.Text = txt;
                    if (txt.Length > 0)
                    {
                        Loader.SaveConfigValue("baseMonthlyUsd", txt);
                        WriteLimitConfig();
                    }
                }
            }
            catch { }
        }

        private string WriteLimitConfig()
        {
            try
            {
                double baseUsd = 15.0, multiplier = 4.0;
                if (txtBaseUsd != null)
                {
                    if (!double.TryParse(txtBaseUsd.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out baseUsd) || baseUsd <= 0)
                    {
                        if (!double.TryParse(Loader.ConfigValue("baseMonthlyUsd"), NumberStyles.Float, CultureInfo.InvariantCulture, out baseUsd) || baseUsd <= 0)
                        {
                            baseUsd = 15.0;
                        }
                    }
                }
                if (txtPromoMult != null) { double.TryParse(txtPromoMult.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out multiplier); }
                var models = new List<string>();
                if (txtPromoModels != null)
                {
                    foreach (string part in txtPromoModels.Text.Split(new char[] { ',', ';', ' ' }))
                    {
                        string item = part.Trim();
                        if (item.Length > 0) { models.Add(item); }
                    }
                }
                var list = new StringBuilder();
                for (int i = 0; i < models.Count; i++)
                {
                    if (i > 0) { list.Append(", "); }
                    list.Append(Loader.Quote(models[i]));
                }
                var text = new StringBuilder();
                text.AppendLine("{");
                text.AppendLine("  \"baseMonthlyUsd\": " + baseUsd.ToString("0.####", CultureInfo.InvariantCulture) + ",");
                text.AppendLine("  \"promoMultiplier\": " + multiplier.ToString("0.####", CultureInfo.InvariantCulture) + ",");
                text.AppendLine("  \"promoEndLocal\": " + Loader.Quote(txtPromoEnd == null ? "" : txtPromoEnd.Text.Trim()) + ",");
                text.AppendLine("  \"promoModels\": [" + list.ToString() + "]");
                text.AppendLine("}");
                string path = Path.Combine(Loader.ToolsDir(), "limit-config.json");
                File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
                return "额度表配置已写入 " + path;
            }
            catch (Exception ex)
            {
                return "额度表配置写入失败：" + ex.Message;
            }
        }

        private void ResetProgramSettings()
        {
            string path = Loader.ConfigPath();
            try
            {
                if (File.Exists(path)) { File.Delete(path); }
                string limitPath = Path.Combine(Loader.ToolsDir(), "limit-config.json");
                if (File.Exists(limitPath)) { File.Delete(limitPath); }
                if (txtCfgKey != null) { txtCfgKey.Text = ""; }
                if (txtCfgDb != null) { txtCfgDb.Text = ""; }
                if (txtCfgEndpoint != null) { txtCfgEndpoint.Text = ""; }
                if (txtServiceKey != null) { txtServiceKey.Text = ""; }
                if (txtPromoEnd != null) { txtPromoEnd.Text = PromoEndDefault; }
                if (txtPromoMult != null) { txtPromoMult.Text = "1"; }
                if (txtBaseUsd != null) { txtBaseUsd.Text = "15"; }
                if (txtPromoModels != null) { txtPromoModels.Text = ""; }
                if (txtOfficialAccount != null) { txtOfficialAccount.Text = ""; }
                if (txtClaudeLevel != null) { txtClaudeLevel.Text = ""; }
                if (lblCfgSaved != null)
                {
                    lblCfgSaved.Text = "已恢复初始状态（本机配置已清空，密钥改从环境变量或 CC Switch 数据库读）";
                    lblCfgSaved.ForeColor = DeepGreen;
                }
            }
            catch (Exception ex)
            {
                if (lblCfgSaved != null)
                {
                    lblCfgSaved.Text = "清空失败：" + ex.Message;
                    lblCfgSaved.ForeColor = Color.Firebrick;
                }
            }
        }

        internal sealed class CacheStat
        {
            public string Label = "";
            public string TopModel = "";   // 该组最新一条大请求的模型（告警文案用）
            public int Big;
            public int Zero;
            public long Total;
            public long Hit;
            public double Pct;
            public double Baseline = -1;
            public int ColdSkipped;   // 被排除的“冷启动第一条”数量
            public double Recent5Pct = -1;    // 最近 5 条大请求命中率（-1 = 样本不足）
            public double Recent10Pct = -1;   // 最近 10 条大请求命中率（-1 = 样本不足）
            public double Recent15Pct = -1;   // 最近 15 条（-1 = 样本不足）
            public double Recent20Pct = -1;   // 最近 20 条（-1 = 样本不足）
            public int ZeroBig;               // 整段未命中的条数（cache_read=0 且 请求体 ≥ ZeroBigMin）
            public long ZeroBigTokens;        // 这些条的请求体合计
            public DateTime LastSeen = DateTime.MinValue;   // 最近一条大请求的时间
            public string JudgeTag = "";      // 本次判定实际采用的窗口
            public double JudgePct = -1;      // 本次判定实际采用的命中率
        }

        // 严格判定窗口（样本充足、严格执行 94%）：最近20条 → 最近15条 → 最近10条 → 最近5条
        private static void JudgeOf(CacheStat stat, out double value, out string tag)
        {
            if (stat.Recent20Pct >= 0) { value = stat.Recent20Pct; tag = "最近20条"; return; }
            if (stat.Recent15Pct >= 0) { value = stat.Recent15Pct; tag = "最近15条"; return; }
            if (stat.Recent10Pct >= 0) { value = stat.Recent10Pct; tag = "最近10条"; return; }
            if (stat.Recent5Pct >= 0) { value = stat.Recent5Pct; tag = "最近5条"; return; }
            value = -1; tag = "样本不足";
        }

        // 短窗口（5/10 条）容忍工具调用的正常波动：只有明显崩（低于 80%）才算异常
        private const double LooseLimit = 80.0;
        private const long ZeroBigMin = 20000;   // “整段未命中”的请求体阈值（token）
        private const double StrictLimit = 94.0;

        private static double LooseOf(CacheStat stat)
        {
            if (stat.Recent5Pct >= 0) { return stat.Recent5Pct; }
            if (stat.Recent10Pct >= 0) { return stat.Recent10Pct; }
            return -1;
        }

        private static string RecentTextShort(double pct)
        {
            return pct >= 0 ? pct.ToString("N1", CultureInfo.InvariantCulture) : "—";
        }

        private static string RecentText(double pct)
        {
            return pct >= 0 ? pct.ToString("N1", CultureInfo.InvariantCulture) + "%" : "样本不足";
        }

        // 缓存命中统计：Claude 行 input_tokens 是非缓存输入，总数 = input + cache_read；Codex 行 input_tokens 已含缓存，总数 = input
        private static List<CacheStat> ComputeCacheStats(List<ConnRow> rows)
        {
            var list = new List<CacheStat>();
            if (rows == null) { return list; }
            DateTime freshAfter = DateTime.Now.AddMinutes(-60);   // 只看最近 60 分钟（120 分钟太长、30 分钟易被干扰）
            string[][] groups = new string[][] {
                new string[] { "Claude", "claude" },
                new string[] { "Codex", "codex" },
                new string[] { "OpenCode 桌面版", "opencode-desktop" },
                new string[] { "OpenCode 控制台（上游）", "opencode-console" }
            };
            foreach (string[] grp in groups)
            {
                bool isCodex = grp[1] == "codex";
                var stat = new CacheStat();
                stat.Label = grp[0];

                var picked = new List<ConnRow>();
                var times = new List<DateTime>();
                foreach (ConnRow row in rows)
                {
                    if (row.AppType == null || row.AppType.Length == 0) { continue; }
                    bool match;
                    if (grp[1] == "claude") { match = row.AppType.StartsWith("claude", StringComparison.OrdinalIgnoreCase); }
                    else { match = string.Equals(row.AppType, grp[1], StringComparison.OrdinalIgnoreCase); }
                    if (!match) { continue; }
                    DateTime stamp;
                    if (!DateTime.TryParse(row.Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp)) { continue; }
                    if (stamp < freshAfter) { continue; }
                    if (row.CacheRead < 0) { continue; }   // 缓存读未知（客户端日志来源）不参与缓存命中率统计
                    long totalTokens = isCodex ? row.InTokens : (row.InTokens + row.CacheRead);
                    if (totalTokens < 5000) { continue; }
                    picked.Add(row);
                    times.Add(stamp);
                }

                // 按时间从旧到新处理（连通性表是新→旧），并排除“冷启动的第一条”：
                // 距上一条大请求超过 10 分钟且完全未命中的那条，属于缓存自然过期（新会话/隔久了），不计入命中率
                var order = new List<int>();
                for (int i = 0; i < picked.Count; i++) { order.Add(i); }
                order.Sort(delegate (int a, int b) { return times[a].CompareTo(times[b]); });

                DateTime prevTime = DateTime.MinValue;
                var accepted = new List<long[]>();   // 按时间从旧到新：{总 token, 缓存读}
                foreach (int idx in order)
                {
                    ConnRow row = picked[idx];
                    DateTime stamp = times[idx];
                    bool coldStart = prevTime == DateTime.MinValue || (stamp - prevTime).TotalMinutes > 10;
                    prevTime = stamp;
                    long totalTokens = isCodex ? row.InTokens : (row.InTokens + row.CacheRead);
                    if (row.CacheRead <= 0 && coldStart)
                    {
                        stat.ColdSkipped++;
                        continue;
                    }
                    stat.Big++;
                    stat.Total += totalTokens;
                    stat.Hit += row.CacheRead;
                    if (row.CacheRead <= 0)
                    {
                        stat.Zero++;
                        if (totalTokens >= ZeroBigMin) { stat.ZeroBig++; stat.ZeroBigTokens += totalTokens; }
                    }
                    if (stamp > stat.LastSeen) { stat.LastSeen = stamp; }
                    if (!string.IsNullOrEmpty(row.ActualModel) && row.ActualModel != "--") { stat.TopModel = row.ActualModel; }
                    accepted.Add(new long[] { totalTokens, row.CacheRead });
                }
                if (accepted.Count >= 5)
                {
                    long t5 = 0, h5 = 0;
                    for (int i = accepted.Count - 5; i < accepted.Count; i++) { t5 += accepted[i][0]; h5 += accepted[i][1]; }
                    stat.Recent5Pct = t5 > 0 ? h5 * 100.0 / t5 : 0;
                }
                if (accepted.Count >= 10)
                {
                    long t10 = 0, h10 = 0;
                    for (int i = accepted.Count - 10; i < accepted.Count; i++) { t10 += accepted[i][0]; h10 += accepted[i][1]; }
                    stat.Recent10Pct = t10 > 0 ? h10 * 100.0 / t10 : 0;
                }
                if (accepted.Count >= 15)
                {
                    long t15 = 0, h15 = 0;
                    for (int i = accepted.Count - 15; i < accepted.Count; i++) { t15 += accepted[i][0]; h15 += accepted[i][1]; }
                    stat.Recent15Pct = t15 > 0 ? h15 * 100.0 / t15 : 0;
                }
                if (accepted.Count >= 20)
                {
                    long t20 = 0, h20 = 0;
                    for (int i = accepted.Count - 20; i < accepted.Count; i++) { t20 += accepted[i][0]; h20 += accepted[i][1]; }
                    stat.Recent20Pct = t20 > 0 ? h20 * 100.0 / t20 : 0;
                }
                if (stat.Big > 0) { stat.Pct = stat.Total > 0 ? stat.Hit * 100.0 / stat.Total : 0; }
                list.Add(stat);
            }
            return list;
        }

        private void EnsureTrayIcon()
        {
            if (trayIcon != null) { return; }
            trayIcon = new NotifyIcon();
            trayIcon.Icon = SystemIcons.Warning;
            trayIcon.Text = "OpenCode Go 额度查询（双击打开 / 右键退出）";
            trayIcon.Visible = true;
            var menu = new ContextMenuStrip();
            var miShow = new ToolStripMenuItem("显示主窗口");
            miShow.Click += delegate { RestoreFromTray(); };
            menu.Items.Add(miShow);
            menu.Items.Add(new ToolStripSeparator());
            var miExit = new ToolStripMenuItem("退出程序（停止监测）");
            miExit.Click += delegate
            {
                reallyExit = true;
                try { trayIcon.Visible = false; } catch { }
                Close();
            };
            menu.Items.Add(miExit);
            trayIcon.ContextMenuStrip = menu;
            trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private sealed class ModelCtxInfo
        {
            public string Key = "";
            public string Label = "";
            public long Ctx;
            public bool Is1M;
        }

        // 解析一行请求的模型与上下文窗口。
        // Claude 行：CC S 会把 claude-* 映射成实际模型（如 deepseek-v4.1-flash），
        // 因此优先用实际上游模型的上下文；未收录时再回退到客户端请求模型（Claude 目录）。
        // OpenCode 桌面版 / Codex 行：模型 id 直接查统一目录（Go /v1/models、opencode 内嵌目录、Codex 目录）。
        private static ModelCtxInfo ResolveModelCtx(string reqModel, string actModel, bool claudeRow)
        {
            string req = (reqModel ?? "").Trim();
            string act = (actModel ?? "").Trim();
            if (req == "--") { req = ""; }
            if (act == "--") { act = ""; }
            long knownAct = ModelCaps.KnownContext(act);
            long knownReq = claudeRow ? ModelCaps.ClaudeContext(req) : ModelCaps.KnownContext(req);
            long ctx = 0;
            if (claudeRow)
            {
                if (knownAct > 0) { ctx = knownAct; }
                else if (knownReq > 0) { ctx = knownReq; }
            }
            else
            {
                if (knownAct > 0) { ctx = knownAct; }
                else if (knownReq > 0) { ctx = knownReq; }
            }
            if (ctx <= 0) { return null; }
            string key = claudeRow ? (req + "|" + act) : ((req.Length > 0 && act.Length > 0 && !string.Equals(req, act, StringComparison.OrdinalIgnoreCase)) ? (req + "|" + act) : (req.Length > 0 ? req : act));
            string label;
            if (req.Length > 0 && act.Length > 0 && !string.Equals(req, act, StringComparison.OrdinalIgnoreCase))
            {
                label = req + " → " + act;
            }
            else
            {
                label = req.Length > 0 ? req : act;
            }
            ModelCtxInfo info = new ModelCtxInfo();
            info.Key = key;
            info.Label = label;
            info.Ctx = ctx;
            info.Is1M = ctx >= 1000000;
            return info;
        }

        // 模型上下文监测：从 1M 上下文模型切到不支持 1M 的模型时，立即弹窗警告
        // （Claude 桌面版含 CC S 映射 / OpenCode 桌面版含网页账号与 API 登录 / Codex）
        private void CheckModelContextWarnings(Snapshot snap)
        {
            if (snap == null || snap.Conn == null) { return; }

            // ---- Claude 桌面版（含 CC S 映射：Claude 名称 → deepseek-v4.1-flash 等实际模型）----
            string cLatestKey = "";
            ModelCtxInfo cCur = null;
            ModelCtxInfo cOlder1M = null;
            foreach (ConnRow row in snap.Conn)
            {
                if (row.AppType == null || !row.AppType.StartsWith("claude", StringComparison.OrdinalIgnoreCase)) { continue; }
                string req = (row.RequestModel ?? "").Trim();
                string act = (row.ActualModel ?? "").Trim();
                if (req == "--") { req = ""; }
                if (act == "--") { act = ""; }
                if (req.Length == 0 && act.Length == 0) { continue; }
                string rowKey = req + "|" + act;
                ModelCtxInfo info = ResolveModelCtx(req, act, true);
                if (cLatestKey.Length == 0)
                {
                    cLatestKey = rowKey;
                    cCur = info;
                    continue;
                }
                if (!string.Equals(rowKey, cLatestKey, StringComparison.OrdinalIgnoreCase))
                {
                    if (info != null && info.Is1M) { cOlder1M = info; }
                    break;
                }
            }
            if (cLatestKey.Length > 0)
            {
                if (cCur == null)
                {
                    // 最新模型不在已知目录中：清除上一状态，避免拿旧模型误报
                    modelWarnLastClaude = cLatestKey;
                    modelWarnLastClaude1M = false;
                    modelWarnLastClaudeLabel = "";
                    modelWarnLastClaudeCtx = 0;
                }
                else
                {
                    bool switched = false;
                    ModelCtxInfo fromInfo = null;
                    if (modelWarnLastClaude.Length > 0)
                    {
                        if (!string.Equals(modelWarnLastClaude, cCur.Key, StringComparison.OrdinalIgnoreCase) && modelWarnLastClaude1M && !cCur.Is1M)
                        {
                            switched = true;
                            fromInfo = new ModelCtxInfo();
                            fromInfo.Key = modelWarnLastClaude;
                            fromInfo.Label = (modelWarnLastClaudeLabel.Length > 0 ? modelWarnLastClaudeLabel : modelWarnLastClaude);
                            fromInfo.Ctx = modelWarnLastClaudeCtx;
                            fromInfo.Is1M = modelWarnLastClaude1M;
                        }
                    }
                    else if (cOlder1M != null && !cCur.Is1M)
                    {
                        switched = true;
                        fromInfo = cOlder1M;
                    }
                    if (switched && fromInfo != null)
                    {
                        ShowModelSwitchWarning("Claude 桌面版", fromInfo.Label, fromInfo.Ctx, cCur.Label, cCur.Ctx);
                    }
                    modelWarnLastClaude = cCur.Key;
                    modelWarnLastClaude1M = cCur.Is1M;
                    modelWarnLastClaudeLabel = cCur.Label;
                    modelWarnLastClaudeCtx = cCur.Ctx;
                }
            }

            // ---- OpenCode 桌面版：按会话跟踪最新模型（opencode-desktop 行：RequestModel=model id, SessionId=会话）----
            var ocLatest = new Dictionary<string, string>();
            var ocOlder = new Dictionary<string, string>();
            foreach (ConnRow row in snap.Conn)
            {
                if (!string.Equals(row.AppType, "opencode-desktop", StringComparison.OrdinalIgnoreCase)) { continue; }
                string sid = (row.SessionId ?? "").Trim();
                string m = (row.RequestModel ?? "").Trim();
                if (m == "--") { m = ""; }
                if (sid.Length == 0 || m.Length == 0) { continue; }
                if (!ocLatest.ContainsKey(sid)) { ocLatest[sid] = m; }
                else if (!ocOlder.ContainsKey(sid) && !string.Equals(ocLatest[sid], m, StringComparison.OrdinalIgnoreCase)) { ocOlder[sid] = m; }
            }
            foreach (var kv in ocLatest)
            {
                string sid = kv.Key;
                string m = kv.Value;
                string prevM = "";
                bool hadPrev = false;
                if (modelWarnLastOc.TryGetValue(sid, out prevM)) { hadPrev = true; }
                if (!hadPrev && ocOlder.TryGetValue(sid, out prevM)) { hadPrev = true; }
                if (hadPrev && !string.Equals(prevM, m, StringComparison.OrdinalIgnoreCase)
                    && ModelCaps.HasKnownContext(prevM) && ModelCaps.HasKnownContext(m))
                {
                    long prevCtx = ModelCaps.KnownContext(prevM);
                    long nowCtx = ModelCaps.KnownContext(m);
                    if (prevCtx >= 1000000 && nowCtx < 1000000)
                    {
                        ShowModelSwitchWarning("OpenCode 桌面版", prevM, prevCtx, m, nowCtx);
                    }
                }
                modelWarnLastOc[sid] = m;
            }

            // ---- Codex：按会话跟踪最新模型（CC S 日志 / Codex 本机会话日志）----
            var cxLatest = new Dictionary<string, string>();
            var cxOlder = new Dictionary<string, string>();
            foreach (ConnRow row in snap.Conn)
            {
                if (!string.Equals(row.AppType, "codex", StringComparison.OrdinalIgnoreCase)) { continue; }
                string sid = (row.SessionId ?? "").Trim();
                string m = (row.ActualModel ?? "").Trim();
                if (m.Length == 0 || m == "--") { m = (row.RequestModel ?? "").Trim(); }
                if (sid.Length == 0 || m.Length == 0 || m == "--") { continue; }
                if (!cxLatest.ContainsKey(sid)) { cxLatest[sid] = m; }
                else if (!cxOlder.ContainsKey(sid) && !string.Equals(cxLatest[sid], m, StringComparison.OrdinalIgnoreCase)) { cxOlder[sid] = m; }
            }
            foreach (var kv in cxLatest)
            {
                string sid = kv.Key;
                string m = kv.Value;
                string prevM = "";
                bool hadPrev = false;
                if (modelWarnLastCodex.TryGetValue(sid, out prevM)) { hadPrev = true; }
                if (!hadPrev && cxOlder.TryGetValue(sid, out prevM)) { hadPrev = true; }
                if (hadPrev && !string.Equals(prevM, m, StringComparison.OrdinalIgnoreCase)
                    && ModelCaps.HasKnownContext(prevM) && ModelCaps.HasKnownContext(m))
                {
                    long prevCtx = ModelCaps.KnownContext(prevM);
                    long nowCtx = ModelCaps.KnownContext(m);
                    if (prevCtx >= 1000000 && nowCtx < 1000000)
                    {
                        ShowModelSwitchWarning("Codex", prevM, prevCtx, m, nowCtx);
                    }
                }
                modelWarnLastCodex[sid] = m;
            }
        }

        private static string FmtCtx(long ctx)
        {
            if (ctx <= 0) { return "上下文未知"; }
            if (ctx >= 1000000) { return "上下文 " + (ctx / 1000000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M"; }
            return "上下文 " + (ctx / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K";
        }

        private void ShowModelSwitchWarning(string app, string fromModel, long fromCtx, string toModel, long toCtx)
        {
            string note = string.Equals(app, "Codex", StringComparison.OrdinalIgnoreCase)
                ? ("说明：Codex 的 870K 自动压缩阈值写在 config.toml（model_auto_compact_token_limit = 870000），是全局值；"
                    + "切到非 1M 模型后，该阈值大于当前模型窗口，自动压缩可能无法按预期触发。")
                : ("说明：870K 自动压缩阈值只对 1M 上下文模型生效；当前模型不会按 870K 压缩（按它自己的窗口处理）。");
            string msg = "⚠ 模型切换警告：" + app + " 从 1M 上下文模型切换到了不支持 1M 的模型！" + Environment.NewLine + Environment.NewLine
                + "之前：" + fromModel + "（" + FmtCtx(fromCtx) + "，支持 1M，自动压缩阈值 870K）" + Environment.NewLine
                + "现在：" + toModel + "（" + FmtCtx(toCtx) + "，不支持 1M）" + Environment.NewLine + Environment.NewLine
                + note
                + Environment.NewLine + "请切回 1M 模型，或留意当前模型的上下文上限，避免超出窗口被截断/报错。";
            try
            {
                if (modelWarnForm != null && !modelWarnForm.IsDisposed)
                {
                    Control[] found = modelWarnForm.Controls.Find("warnText", true);
                    if (found.Length > 0 && found[0] is TextBox) { ((TextBox)found[0]).Text = msg; }
                    modelWarnForm.TopMost = true;
                    modelWarnForm.Activate();
                    return;
                }
                var form = new Form();
                form.Text = "警告：模型切换到不支持 1M 上下文的模型";
                form.Size = new Size(600, 300);
                form.StartPosition = FormStartPosition.CenterScreen;
                form.TopMost = true;
                form.BackColor = Color.White;
                form.MinimizeBox = false;
                var box = new TextBox();
                box.Name = "warnText";
                box.Multiline = true;
                box.ReadOnly = true;
                box.ScrollBars = ScrollBars.Vertical;
                box.Dock = DockStyle.Fill;
                box.BackColor = Color.White;
                box.ForeColor = Color.FromArgb(17, 17, 17);
                box.Font = new Font("Microsoft YaHei UI", 10F);
                box.Text = msg;
                var bar = new FlowLayoutPanel();
                bar.Dock = DockStyle.Bottom;
                bar.Height = 46;
                bar.FlowDirection = FlowDirection.RightToLeft;
                bar.BackColor = Color.FromArgb(250, 250, 250);
                bar.Padding = new Padding(8);
                var ok = new Button();
                ok.Text = "我知道了";
                ok.Size = new Size(120, 30);
                ok.Click += delegate { form.Close(); };
                bar.Controls.Add(ok);
                form.Controls.Add(box);
                form.Controls.Add(bar);
                modelWarnForm = form;
                form.Show(this);
            }
            catch { }
        }

        // 每次刷新后检查缓存命中：异常就弹系统通知 + 程序内常驻弹窗（必须手动确认）
        private void CheckCacheAnomaly(Snapshot snap)
        {
            if (snap == null || snap.Conn == null) { return; }
            var bad = new List<CacheStat>();
            foreach (CacheStat stat in ComputeCacheStats(snap.Conn))
            {
                if (stat.Big < 5) { continue; }   // 最少 5 条样本才判定，避免个别冷请求误报
                // 客户端已经停止请求（最近一条大请求超过 10 分钟）：样本已过期，不再弹窗告警（仅保留界面显示）
                if (stat.LastSeen != DateTime.MinValue && (DateTime.Now - stat.LastSeen).TotalMinutes > 10) { continue; }
                double judge; string judgeTag;
                JudgeOf(stat, out judge, out judgeTag);
                if (judge < 0) { continue; }       // 样本不足：不判定、不告警
                stat.JudgePct = judge;
                stat.JudgeTag = judgeTag;
                double loose = LooseOf(stat);
                bool strictWindow = judgeTag == "最近15条" || judgeTag == "最近20条";
                // 严格窗口（15/20 条）严格执行 94%；短窗口（5/10 条）容忍工具调用波动，只有 <80% 才算崩
                bool belowAbsolute = strictWindow ? (judge < StrictLimit) : (loose >= 0 && loose < LooseLimit);
                double baseline;
                bool hasBase = cacheBaseline.TryGetValue(stat.Label, out baseline);
                bool bigDrop = strictWindow && hasBase && baseline >= 94 && (baseline - judge) >= 5;   // 规则二（猛降）：比基线掉 5 个点（含）即告警
                if (belowAbsolute || bigDrop)
                {
                    stat.Baseline = hasBase ? baseline : -1;
                    bad.Add(stat);
                }
                else if (judge >= 94)
                {
                    cacheBaseline[stat.Label] = hasBase && baseline > judge ? baseline : judge;   // 健康时抬高基线
                }
            }
            if (bad.Count == 0)
            {
                cacheAnomalyNotified = false;   // 恢复后重新武装，下次异常还会提醒
                return;
            }
            if (Loader.ConfigValue("cacheAlertPopup") == "0")
            {
                cacheAnomalyNotified = false;   // 用户关掉了弹窗：只在界面显示命中率预警
                return;
            }
            if (cacheAnomalyNotified)
            {
                if (cacheAlertForm != null && !cacheAlertForm.IsDisposed)
                {
                    cacheAlertForm.TopMost = true;
                    cacheAlertForm.Activate();
                }
                return;
            }
            cacheAnomalyNotified = true;
            ShowCacheAlert(bad);
        }

        private static string RotationSupportText(string label)
        {
            if (string.Equals(label, "Claude", StringComparison.OrdinalIgnoreCase)) { return "支持轮换"; }
            if (string.Equals(label, "Codex", StringComparison.OrdinalIgnoreCase)) { return "暂未设置"; }
            if (!string.IsNullOrEmpty(label) && label.StartsWith("OpenCode", StringComparison.OrdinalIgnoreCase)) { return "不支持轮换"; }
            return "暂未设置";
        }

        private static string RotationAdviceText(string label)
        {
            if (string.Equals(label, "Claude", StringComparison.OrdinalIgnoreCase))
            {
                return "Claude：支持轮换。点「立即轮换会话值」，完全退出并重启 Claude 桌面版后回来点「开始检测」确认命中率是否恢复。";
            }
            if (string.Equals(label, "Codex", StringComparison.OrdinalIgnoreCase))
            {
                return "Codex：暂未设置（本程序不执行 Codex 轮换，不修改 Codex 配置）。";
            }
            if (!string.IsNullOrEmpty(label) && label.StartsWith("OpenCode", StringComparison.OrdinalIgnoreCase))
            {
                return "OpenCode：不支持轮换（本程序不提供 OpenCode 轮换；请新建会话或重启 OpenCode 后观察）。";
            }
            return (label ?? "未知应用") + "：暂未设置。";
        }

        private void ShowCacheAlert(List<CacheStat> bad)
        {
            var sb = new StringBuilder();
            sb.AppendLine("检测到【缓存命中异常】：（1）持续下降——判定窗口命中率低于 94%；或（2）猛降——比基线（近期最好水平）掉 5 个点（含）以上（如 99.9% → 94.9%）。");
            sb.AppendLine("判定口径：严格窗口 最近20条 → 15条 → 10条 → 5条（取样本足够的最长窗口，15/20 条严格执行 94%）；5/10 条容忍新会话工具调用的正常波动（只有 <80% 才算崩）；60 分钟累计仅作参考。");
            sb.AppendLine("后果：未命中的输入按 $0.15/M 计费，而缓存读只要 $0.003/M（差 50 倍），套餐额度会飞快消耗。");
            sb.AppendLine();
            foreach (CacheStat stat in bad)
            {
                string modelTag = string.IsNullOrEmpty(stat.TopModel) ? "" : "（模型 " + stat.TopModel + "）";
                sb.AppendLine(string.Format("· {0}{1}：严格判定 {2} = {3:N1}%（15/20 条严格执行 94%）　【轮换状态：{4}】",
                    stat.Label, modelTag, stat.JudgeTag, stat.JudgePct, RotationSupportText(stat.Label)));
                sb.AppendLine(string.Format("    最近5/10/15/20条 = {0}/{1}/{2}/{3}（5/10 条容忍工具调用波动，只有 <80% 才算崩）",
                    RecentText(stat.Recent5Pct), RecentText(stat.Recent10Pct), RecentText(stat.Recent15Pct), RecentText(stat.Recent20Pct)));
                sb.AppendLine(string.Format("    近60分钟 {0:N1}% 仅作参考（{1} 条大请求 ≥5k token）", stat.Pct, stat.Big));
                if (stat.ZeroBig > 0)
                {
                    sb.AppendLine(string.Format("    ⚠ 整段未命中（缓存读=0 且请求体 ≥{0}K）：{1} 条，共 {2} token —— 多半是带着新前缀的独立请求（子任务/新上下文），首轮必然不命中",
                        ZeroBigMin / 1000, stat.ZeroBig, Loader.TokenText(stat.ZeroBigTokens)));
                }
            }
            bool hasClaude = false, hasCodex = false, hasOpenCode = false;
            foreach (CacheStat stat in bad)
            {
                if (string.Equals(stat.Label, "Claude", StringComparison.OrdinalIgnoreCase)) { hasClaude = true; }
                else if (string.Equals(stat.Label, "Codex", StringComparison.OrdinalIgnoreCase)) { hasCodex = true; }
                else if (!string.IsNullOrEmpty(stat.Label) && stat.Label.StartsWith("OpenCode", StringComparison.OrdinalIgnoreCase)) { hasOpenCode = true; }
            }
            sb.AppendLine("· 说明：上面只点名命中率异常的应用/模型；列表里没有点名的应用当前命中率正常，不受影响。");
            sb.AppendLine("· 轮换支持状态：Claude 支持轮换｜Codex 暂未设置｜OpenCode 不支持轮换。");
            if (hasClaude)
            {
                string sess = ClaudeSessionIdFromConfig();
                sb.AppendLine("· 当前 Claude 会话值 x-opencode-session：" + (sess.Length > 0 ? sess : "(未读到)"));
            }
            sb.AppendLine();
            sb.AppendLine("处理建议：");
            if (hasClaude)
            {
                sb.AppendLine("  1) Claude：支持轮换。点「立即轮换会话值」换新会话值（会自动备份），然后完全退出并重启 Claude 桌面版；");
            }
            else
            {
                sb.AppendLine("  1) 本次异常未包含 Claude，不显示可点击的轮换按钮；");
            }
            if (hasCodex) { sb.AppendLine("  · Codex：暂未设置（本程序不执行 Codex 轮换，不修改 Codex 配置）；"); }
            if (hasOpenCode) { sb.AppendLine("  · OpenCode：不支持轮换（本程序不提供 OpenCode 轮换；可新建会话或重启 OpenCode 后观察）；"); }
            sb.AppendLine("  2) 完全退出并重启对应客户端后，回来点「开始检测」确认缓存命中率回到 50% 以上（正常 95%+）。");
            sb.AppendLine();
            sb.AppendLine("若暂时不处理，可以点「确认」先把窗口收起来——本页检测行会继续标红；恢复正常前不会重复弹窗。");
            string text = sb.ToString();

            try
            {
                EnsureTrayIcon();
                trayIcon.BalloonTipTitle = "OpenCode Go：缓存命中异常";
                double shownPct = bad[0].JudgePct >= 0 ? bad[0].JudgePct : bad[0].Pct;
                trayIcon.BalloonTipText = bad[0].Label
                    + (bad[0].TopModel.Length > 0 ? "（" + bad[0].TopModel + "）" : "")
                    + " " + (bad[0].JudgeTag.Length > 0 ? bad[0].JudgeTag : "近60分钟") + " 命中 "
                    + shownPct.ToString("N1", CultureInfo.InvariantCulture) + "%（轮换：" + RotationSupportText(bad[0].Label) + "）—— 额度正在加速消耗，点开程序处理";
                trayIcon.BalloonTipIcon = ToolTipIcon.Warning;
                trayIcon.ShowBalloonTip(20000);
            }
            catch
            {
            }
            ShowCacheAlertWindow(text, bad);
        }

        // 常驻置顶弹窗：不会自动关闭，必须手动点「确认」或「立即轮换会话值」
        private void ShowCacheAlertWindow(string text, List<CacheStat> bad)
        {
            if (cacheAlertForm != null && !cacheAlertForm.IsDisposed)
            {
                cacheAlertForm.Activate();
                return;
            }
            var form = new Form();
            form.Text = "警告：缓存命中异常（额度正在加速消耗）";
            form.Size = new Size(560, 380);
            form.StartPosition = FormStartPosition.Manual;   // 右下角小窗，不挡主界面按钮
            form.TopMost = true;
            form.MinimizeBox = true;
            form.MaximizeBox = false;
            form.BackColor = Color.White;
            Rectangle workArea = Screen.FromControl(this).WorkingArea;
            form.Location = new Point(Math.Max(workArea.Left, workArea.Right - form.Width - 24),
                                      Math.Max(workArea.Top, workArea.Bottom - form.Height - 24));

            var head = new Label();
            head.Dock = DockStyle.Top;
            head.Height = 46;
            head.BackColor = Color.Firebrick;
            head.ForeColor = Color.White;
            head.Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold);
            head.TextAlign = ContentAlignment.MiddleLeft;
            head.Padding = new Padding(12, 0, 12, 0);
            head.Text = "缓存命中异常：额度正在加速消耗（需确认）";

            var box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Vertical;
            box.Dock = DockStyle.Fill;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(17, 17, 17);
            box.Font = new Font("Microsoft YaHei UI", 9F);
            box.Text = text;

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 48;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.BackColor = Color.FromArgb(250, 250, 250);
            bar.Padding = new Padding(10, 8, 10, 8);

            var btnOk = new Button();
            btnOk.Text = "确认（我知道了）";
            btnOk.Size = new Size(140, 30);
            btnOk.FlatStyle = FlatStyle.Flat;
            btnOk.FlatAppearance.BorderColor = Color.DimGray;
            btnOk.BackColor = Color.White;
            btnOk.ForeColor = Color.FromArgb(17, 17, 17);
            btnOk.Click += delegate { form.Close(); };

            bool hasClaude = false, hasCodex = false, hasOpenCode = false;
            if (bad != null)
            {
                foreach (CacheStat stat in bad)
                {
                    if (string.Equals(stat.Label, "Claude", StringComparison.OrdinalIgnoreCase)) { hasClaude = true; }
                    else if (string.Equals(stat.Label, "Codex", StringComparison.OrdinalIgnoreCase)) { hasCodex = true; }
                    else if (!string.IsNullOrEmpty(stat.Label) && stat.Label.StartsWith("OpenCode", StringComparison.OrdinalIgnoreCase)) { hasOpenCode = true; }
                }
            }
            var btnFix = new Button();
            btnFix.Text = "立即轮换会话值（仅 Claude 支持）";
            btnFix.Size = new Size(210, 30);
            btnFix.FlatStyle = FlatStyle.Flat;
            btnFix.FlatAppearance.BorderColor = Color.FromArgb(200, 120, 30);
            btnFix.BackColor = Amber;
            btnFix.ForeColor = Color.FromArgb(17, 17, 17);
            if (hasClaude)
            {
                btnFix.Text = "立即轮换会话值（Claude 支持）";
                btnFix.Click += delegate
                {
                    form.Close();
                    RotateSessionIds();
                };
            }
            else
            {
                btnFix.Enabled = false;
                btnFix.BackColor = Color.FromArgb(235, 235, 235);
                btnFix.ForeColor = Color.DimGray;
                btnFix.FlatAppearance.BorderColor = Color.Silver;
                if (hasCodex && hasOpenCode) { btnFix.Text = "Codex 暂未设置 / OpenCode 不支持轮换"; btnFix.Size = new Size(300, 30); }
                else if (hasCodex) { btnFix.Text = "Codex：暂未设置"; }
                else if (hasOpenCode) { btnFix.Text = "OpenCode：不支持轮换"; }
                else { btnFix.Text = "轮换暂未设置"; }
            }

            bar.Controls.Add(btnOk);
            bar.Controls.Add(btnFix);

            form.Controls.Add(box);
            form.Controls.Add(head);
            form.Controls.Add(bar);
            form.FormClosed += delegate { cacheAlertForm = null; };
            cacheAlertForm = form;
            form.Show(this);
            form.Activate();
        }

        // 读 Claude 桌面版第三方推理配置里的 x-opencode-session（会话值）
        private static string ClaudeSessionIdFromConfig()
        {
            try
            {
                string dir = Path.Combine(ClientPaths.Claude3pDir(), "configLibrary");
                if (!Directory.Exists(dir)) { return ""; }
                foreach (string file in Directory.GetFiles(dir, "*.json"))
                {
                    string raw = File.ReadAllText(file, Encoding.UTF8);
                    if (raw.IndexOf("inferenceGatewayBaseUrl", StringComparison.Ordinal) < 0) { continue; }
                    Match m = Regex.Match(raw, "\"x-opencode-session\"\\s*:\\s*\"([^\"]*)\"");
                    if (m.Success) { return m.Groups[1].Value; }
                }
            }
            catch
            {
            }
            return "";
        }

        // 一键轮换会话值：上游按 x-opencode-session 做会话路由，被固定到不共享缓存的后端时缓存会归零，换新值即可恢复
        private void RotateSessionIds()
        {
            var log = new StringBuilder();
            string newId = Guid.NewGuid().ToString();
            log.AppendLine("目标：换一个新的 x-opencode-session（会话值），让上游重新做会话路由。");
            log.AppendLine("背景：2026-10-06 实测——同一请求体只换这个值，缓存命中率从 0% 变 99%；原因是旧会话被路由到不共享前缀缓存的后端（未命中输入 $0.15/M vs 缓存读 $0.003/M，差 50 倍）。");
            log.AppendLine("");

            int changed = 0;
            try
            {
                string dir = Path.Combine(ClientPaths.Claude3pDir(), "configLibrary");
                if (Directory.Exists(dir))
                {
                    foreach (string file in Directory.GetFiles(dir, "*.json"))
                    {
                        string raw = File.ReadAllText(file, Encoding.UTF8);
                        if (raw.IndexOf("inferenceGatewayBaseUrl", StringComparison.Ordinal) < 0) { continue; }
                        string updated;
                        Match m = Regex.Match(raw, "\"x-opencode-session\"\\s*:\\s*\"[^\"]*\"");
                        if (m.Success)
                        {
                            updated = raw.Substring(0, m.Index) + "\"x-opencode-session\": " + Loader.Quote(newId) + raw.Substring(m.Index + m.Length);
                        }
                        else
                        {
                            Match hdr = Regex.Match(raw, "\"inferenceCustomHeaders\"\\s*:\\s*\\{");
                            if (!hdr.Success) { continue; }
                            updated = raw.Insert(hdr.Index + hdr.Length, Environment.NewLine + "    \"x-opencode-session\": " + Loader.Quote(newId) + ",");
                        }
                        string backup = file + ".bak-sessfix-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                        File.Copy(file, backup, true);
                        File.WriteAllText(file, updated, new UTF8Encoding(false));
                        log.AppendLine("已改 " + Path.GetFileName(file) + "（备份 " + Path.GetFileName(backup) + "）");
                        changed++;
                    }
                }
            }
            catch (Exception ex)
            {
                log.AppendLine("改 Claude 第三方配置失败：" + ex.Message);
            }

            try
            {
                string f = Path.Combine(Loader.ToolsDir(), ".opencode-session-id");
                if (File.Exists(f))
                {
                    File.Copy(f, f + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
                    File.WriteAllText(f, newId, new UTF8Encoding(false));
                    log.AppendLine("已同步 tools\\.opencode-session-id（「一键修复」以后不会再写回旧值）");
                }
            }
            catch (Exception ex)
            {
                log.AppendLine("更新 .opencode-session-id 失败：" + ex.Message);
            }

            log.AppendLine("");
            log.AppendLine("新会话值：" + newId);
            if (changed == 0) { log.AppendLine("没有找到 Claude 桌面版第三方配置（configLibrary）——请确认 Claude 桌面版已安装并至少启动过一次。"); }
            log.AppendLine("生效方式：完全退出并重启 Claude 桌面版，然后回本页点「开始检测」，看缓存命中率是否回到 50% 以上（正常 95%+）。");
            log.AppendLine("轮换支持状态：Claude 支持轮换；Codex 暂未设置（本程序不执行 Codex 轮换、不修改 Codex 配置）；OpenCode 不支持轮换。");

            if (txtDoctorAdvice != null) { txtDoctorAdvice.Text = log.ToString(); }
            RunDoctor();
        }

        // 一键把 Claude 侧的自动压缩阈值写成 870000：settings.json + 用户级环境变量
        private void WriteCompact870()
        {
            string wlog = DoWriteCompact870();
            if (txtDoctorAdvice != null) { txtDoctorAdvice.Text = wlog; }
            // 不用模态弹窗：结果已经写在下方结论区，弹窗会挡住后续操作
            RunDoctor();
        }

        private static int FindMatchingBrace(string text, int openIdx)
        {
            int depth = 0; bool inStr = false;
            for (int i = openIdx; i < text.Length; i++)
            {
                char ch = text[i];
                if (inStr)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') { inStr = false; }
                    continue;
                }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') { depth++; }
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0) { return i; }
                }
            }
            return -1;
        }

        // 实际写入 870K（Claude settings.json + 用户级环境变量），返回日志文本
        // 按模型写 870K：只给「支持 1M 上下文」的 Claude 模型写 modelSettings.<model>.autoCompactWindow=870000；
        // 顶层 autoCompactWindow / CLAUDE_CODE_AUTO_COMPACT_WINDOW 是全局的，一律清掉（避免套到 200K 等非 1M 模型）。
        private static string ReadCodexRootValue(string key)
        {
            try
            {
                string file = Path.Combine(ClientPaths.CodexHome(), "config.toml");
                if (!File.Exists(file)) { return ""; }
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.StartsWith("[")) { break; }
                    Match m = Regex.Match(t, "^" + Regex.Escape(key) + "\\s*=\\s*\"([^\"]*)\"");
                    if (m.Success) { return m.Groups[1].Value.Trim(); }
                }
            }
            catch { }
            return "";
        }

        private static string CodexCatalogPath()
        {
            string cfg = ReadCodexRootValue("model_catalog_json");
            if (cfg.Length > 0)
            {
                try { return cfg.Replace("\\\\", "\\"); }
                catch { }
            }
            return Path.Combine(ClientPaths.CodexHome(), "codex-model-catalog.json");
        }

        private static string CodexFirstCatalogModel()
        {
            try
            {
                string path = CodexCatalogPath();
                if (!File.Exists(path)) { return ""; }
                string raw = File.ReadAllText(path, Encoding.UTF8);
                Match m = Regex.Match(raw, "\"slug\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) { return m.Groups[1].Value.Trim(); }
            }
            catch { }
            return "";
        }

        private static long CodexCatalogContext(string model, out string usedPath)
        {
            usedPath = "";
            if (string.IsNullOrEmpty(model)) { return 0; }
            try
            {
                string path = CodexCatalogPath();
                if (!File.Exists(path)) { return 0; }
                usedPath = path;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                int pos = 0;
                while (pos < raw.Length)
                {
                    Match m = Regex.Match(raw.Substring(pos), "\"slug\"\\s*:\\s*\"([^\"]+)\"");
                    if (!m.Success) { break; }
                    int abs = pos + m.Index;
                    string slug = m.Groups[1].Value;
                    int next = raw.IndexOf("\"slug\"", abs + m.Length, StringComparison.Ordinal);
                    int end = next > 0 ? next : raw.Length;
                    if (string.Equals(slug, model, StringComparison.OrdinalIgnoreCase))
                    {
                        string slice = raw.Substring(abs, end - abs);
                        Match c = Regex.Match(slice, "\"context_window\"\\s*:\\s*(\\d+)");
                        long v;
                        if (c.Success && long.TryParse(c.Groups[1].Value, out v)) { return v; }
                        return 0;
                    }
                    pos = abs + m.Length;
                }
            }
            catch { }
            return 0;
        }

        private static long ResolveCodexModelContext(string model, out string source)
        {
            source = "";
            if (string.IsNullOrEmpty(model)) { return 0; }
            long ctx = ModelCaps.KnownContext(model);
            if (ctx > 0) { source = "模型上下文目录（Go /v1/models / opencode / Codex 目录）"; return ctx; }
            string used;
            ctx = CodexCatalogContext(model, out used);
            if (ctx > 0) { source = "Codex 模型目录 " + Path.GetFileName(used); return ctx; }
            return 0;
        }

        private string GetCodexActualModelName()
        {
            try
            {
                if (lastSnap != null && lastSnap.Conn != null)
                {
                    foreach (ConnRow row in lastSnap.Conn)
                    {
                        if (!string.Equals(row.AppType, "codex", StringComparison.OrdinalIgnoreCase)) { continue; }
                        string m = (row.ActualModel ?? "").Trim();
                        if (m.Length > 0 && m != "--") { return m; }
                    }
                }
            }
            catch { }
            string cfgModel = ReadCodexRootValue("model");
            if (cfgModel.Length > 0) { return cfgModel; }
            return CodexFirstCatalogModel();
        }

        private static string SetCodexRootKey(string text, string key, string valueLiteral)
        {
            int firstSection = text.IndexOf("\n[", StringComparison.Ordinal);
            if (text.StartsWith("[", StringComparison.Ordinal)) { firstSection = 0; }
            string root = firstSection >= 0 ? text.Substring(0, firstSection) : text;
            string tail = firstSection >= 0 ? text.Substring(firstSection) : "";
            Match m = Regex.Match(root, "(?m)^\\s*" + Regex.Escape(key) + "\\s*=.*$");
            if (m.Success)
            {
                root = root.Remove(m.Index, m.Length).Insert(m.Index, key + " = " + valueLiteral);
            }
            else
            {
                if (root.Length > 0 && !root.EndsWith("\n")) { root += "\n"; }
                root += key + " = " + valueLiteral + "\n";
            }
            return root + tail;
        }

        private void WriteCompact870Codex()
        {
            string wlog = DoWriteCompact870Codex();
            if (txtDoctorAdvice != null) { txtDoctorAdvice.Text = wlog; }
            RunDoctor();
        }

        private string DoWriteCompact870Codex()
        {
            var log = new StringBuilder();
            try
            {
                string model = GetCodexActualModelName();
                log.AppendLine("目标：识别 Codex 实际调用的模型；仅当该模型支持 1M 上下文时，向 config.toml 写入 870K 自动压缩阈值。");
                if (model.Length == 0)
                {
                    log.AppendLine("未能识别 Codex 实际调用的模型（最近请求无 Codex 记录，config.toml 也无 model）；未写入。");
                    return log.ToString();
                }
                string source;
                long ctx = ResolveCodexModelContext(model, out source);
                log.AppendLine("Codex 实际调用模型：" + model + (ctx > 0 ? ("（" + FmtCtx(ctx) + "，来源：" + source + "）") : "（上下文未知）"));
                if (ctx <= 0)
                {
                    log.AppendLine("无法确认该模型支持 1M 上下文 → 未写入；请确认模型名正确，或在 codex-model-catalog.json 中补充 context_window 后再试。");
                    return log.ToString();
                }
                if (ctx < 1000000)
                {
                    log.AppendLine("该模型上下文不足 1M → 不写入 870K（避免阈值超过模型窗口）。请切换到支持 1M 的模型后再点。");
                    return log.ToString();
                }
                string file = Path.Combine(ClientPaths.CodexHome(), "config.toml");
                if (!File.Exists(file))
                {
                    log.AppendLine("找不到 " + file + "（先启动一次 Codex 生成配置）");
                    return log.ToString();
                }
                string raw = File.ReadAllText(file, Encoding.UTF8);
                string backup = file + ".bak-before-codex870-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(file, backup, true);
                string edited = raw.Replace("\r\n", "\n");
                edited = SetCodexRootKey(edited, "model_context_window", "1048576");
                edited = SetCodexRootKey(edited, "model_auto_compact_token_limit", "870000");
                edited = SetCodexRootKey(edited, "model_auto_compact_token_limit_scope", "\"total\"");
                File.WriteAllText(file, edited.Replace("\n", "\r\n"), new UTF8Encoding(false));
                log.AppendLine("已写入 config.toml 根级：model_context_window=1048576、model_auto_compact_token_limit=870000、model_auto_compact_token_limit_scope=\"total\"");
                log.AppendLine("改前备份：" + Path.GetFileName(backup));
                log.AppendLine("生效方式：重启 Codex 会话/客户端后生效（若其它管理程序会覆盖 config.toml，请在其配置中同步这三项）。");
                log.AppendLine("监测：若 Codex 从 1M 模型切到非 1M 模型，程序会弹窗提醒。");
            }
            catch (Exception ex)
            {
                log.AppendLine("写入失败：" + ex.Message);
            }
            return log.ToString();
        }

        private string DoWriteCompact870()
        {
            const int WantWindow = 870000;
            string wantText = WantWindow.ToString(CultureInfo.InvariantCulture);
            string file = Path.Combine(ClientPaths.ClaudeConfigDir(), "settings.json");

            var log = new StringBuilder();
            log.AppendLine("目标：只给【支持 1M 上下文的 Claude 模型】写自动压缩阈值 = " + wantText + "（按模型：modelSettings.<model>.autoCompactWindow）");
            log.AppendLine("范围：Claude settings.json。不再写顶层 autoCompactWindow / 用户级环境变量 CLAUDE_CODE_AUTO_COMPACT_WINDOW（那样会让所有模型都用 870K）。Codex / opencode 不改。");
            try
            {
                bool claudeRunning = false;
                foreach (Process cp in Process.GetProcessesByName("Claude"))
                {
                    try { if (cp.MainWindowHandle != IntPtr.Zero) { claudeRunning = true; } }
                    catch { }
                    finally { cp.Dispose(); }
                }
                if (claudeRunning) { log.AppendLine("⚠ 检测到 Claude 桌面版正在运行：它可能在几秒内把 settings.json 写回旧内容。若写入后未生效，请先完全退出 Claude 再点一次本按钮。"); }
            }
            catch { }
            log.AppendLine("");

            List<string> models1M = ModelCaps.Claude1MModels();
            List<string> modelsNon = ModelCaps.ClaudeNon1MModels();
            if (models1M.Count == 0)
            {
                log.AppendLine("没有从 Claude 模型目录（model-catalog/catalog.json）读到支持 1M 的模型；未写入。");
                return log.ToString();
            }
            log.AppendLine("已识别支持 1M 的模型（" + models1M.Count.ToString(CultureInfo.InvariantCulture) + " 个）：" + string.Join("、", models1M.ToArray()));
            if (modelsNon.Count > 0)
            {
                log.AppendLine("非 1M 模型（不写 870K，保持各自默认阈值）：" + string.Join("、", modelsNon.ToArray()));
            }
            log.AppendLine("");

            try
            {
                Environment.SetEnvironmentVariable("CLAUDE_CODE_AUTO_COMPACT_WINDOW", null, EnvironmentVariableTarget.User);
                log.AppendLine("已删除用户级环境变量 CLAUDE_CODE_AUTO_COMPACT_WINDOW（全局变量会覆盖所有模型）");
            }
            catch (Exception ex)
            {
                log.AppendLine("删除用户级环境变量失败：" + ex.Message);
            }

            if (!File.Exists(file))
            {
                log.AppendLine("settings.json：没有找到 " + file + "（先启动一次 Claude 桌面版生成它，再点这个按钮）");
            }
            else
            {
                try
                {
                    string raw = File.ReadAllText(file, Encoding.UTF8);
                    string backup = file + ".bak-before-870write-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(file, backup, true);
                    string edited = raw;
                    edited = RemoveJsonKey(edited, "autoCompactWindow");
                    edited = RemoveJsonKey(edited, "CLAUDE_CODE_AUTO_COMPACT_WINDOW");
                    edited = SetJsonKey(edited, "autoCompactEnabled", "true", false);
                    edited = SetClaudeModelSettings(edited, models1M, WantWindow);
                    File.WriteAllText(file, edited, new UTF8Encoding(false));
                    log.AppendLine("settings.json：已写 modelSettings（" + models1M.Count.ToString(CultureInfo.InvariantCulture) + " 个 1M 模型 → autoCompactWindow=" + wantText + "）；已移除顶层 autoCompactWindow 与 env.CLAUDE_CODE_AUTO_COMPACT_WINDOW");
                    log.AppendLine("改前备份：" + Path.GetFileName(backup));
                }
                catch (Exception ex)
                {
                    log.AppendLine("settings.json 写入失败：" + ex.Message);
                }
            }

            log.AppendLine("");
            log.AppendLine("生效方式：完全退出并重启 Claude 桌面版（建议写入前也先退出 Claude，避免它把 settings.json 写回）。870K 只对上面列出的 1M 模型生效；其它模型按各自默认窗口。");
            log.AppendLine("监测：若 Claude 会话从 1M 模型切到不支持 1M 的模型，程序会即时弹窗警告。");
            return log.ToString();
        }

        private static string RemoveJsonKey(string json, string key)
        {
            string k = "\"" + Regex.Escape(key) + "\"";
            string valPat = "(?:\"(?:[^\"\\\\]|\\\\.)*\"|true|false|null|-?[0-9.]+)";
            Match m = Regex.Match(json, k + "\\s*:\\s*" + valPat + "\\s*,\\s*");
            if (m.Success) { return json.Remove(m.Index, m.Length); }
            m = Regex.Match(json, ",\\s*" + k + "\\s*:\\s*" + valPat);
            if (m.Success) { return json.Remove(m.Index, m.Length); }
            return json;
        }

        private static string SetClaudeModelSettings(string json, List<string> models, int window)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < models.Count; i++)
            {
                sb.Append("    \"").Append(models[i]).Append("\": { \"autoCompactWindow\": ")
                  .Append(window.ToString(CultureInfo.InvariantCulture)).Append(" }");
                if (i < models.Count - 1) { sb.Append(","); }
                sb.Append("\n");
            }
            string inner = "\n" + sb.ToString() + "  ";
            Match m = Regex.Match(json, "\"modelSettings\"\\s*:\\s*\\{");
            if (m.Success)
            {
                int oi = json.IndexOf('{', m.Index + m.Length - 1);
                int ci = FindMatchingBrace(json, oi);
                if (ci > oi)
                {
                    return json.Substring(0, oi + 1) + inner + json.Substring(ci);
                }
            }
            int brace = json.IndexOf('{');
            if (brace < 0) { return json; }
            int probe = brace + 1;
            while (probe < json.Length && char.IsWhiteSpace(json[probe])) { probe++; }
            bool needComma = !(probe < json.Length && json[probe] == '}');
            return json.Insert(brace + 1, "\n  \"modelSettings\": {" + inner + "}" + (needComma ? "," : ""));
        }

        // 在 JSON 文本里改一个键：已存在就换值，不存在就插到最外层对象或 env 对象里（本机配置文件，够用即可，不引 JSON 库）
        private static string SetJsonKey(string json, string key, string valueLiteral, bool insideEnv)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*([^,}\\r\\n]+)");
            if (m.Success)
            {
                return json.Substring(0, m.Index) + "\"" + key + "\": " + valueLiteral + json.Substring(m.Index + m.Length);
            }

            int insertAt = -1;
            if (insideEnv)
            {
                Match env = Regex.Match(json, "\"env\"\\s*:\\s*\\{");
                if (env.Success) { insertAt = env.Index + env.Length; }
            }
            if (insertAt < 0)
            {
                int brace = json.IndexOf('{');
                if (brace < 0) { return json; }
                insertAt = brace + 1;
            }
            int probe = insertAt;
            while (probe < json.Length && char.IsWhiteSpace(json[probe])) { probe++; }
            bool needComma = !(probe < json.Length && json[probe] == '}');
            return json.Insert(insertAt, Environment.NewLine + "  \"" + key + "\": " + valueLiteral + (needComma ? "," : ""));
        }

        private void RunDoctorFix()
        {
            string fixLog = DoFixClaudeGateway();
            string message = "修复记录（" + DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss") + "）：" + Environment.NewLine + fixLog
                + Environment.NewLine + "修复完成后请重启 Claude 桌面版使新配置生效，然后回到本页再点「开始检测」。";
            if (txtDoctorAdvice != null) { txtDoctorAdvice.Text = message; }
            MessageBox.Show(this, message, "一键修复（Claude 桌面版）", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RunDoctor();
        }

        // 实际做修复动作（不弹窗、不重复自检），返回日志文本
        private string DoFixClaudeGateway()
        {
            var log = new StringBuilder();
            string python = Proc.FindPython();
            if (python == null)
            {
                log.AppendLine("Claude 网关修复：没有找到 python.exe，跳过（请先安装 Python 并加入 PATH）。");
                return log.ToString();
            }
            log.AppendLine("修复范围：Claude 桌面版第三方配置的本地网关令牌与 x-opencode-session 请求头。");
            log.AppendLine("Codex 侧不改动：本程序不会写入 ~/.codex/config.toml（如需修补 Codex，请手动运行 tools\\fix-codex-session.py）。");
            string helper = Path.Combine(Loader.ToolsDir(), "fix-opencode-session.py");
            if (!File.Exists(helper))
            {
                log.AppendLine("fix-opencode-session.py：缺少脚本，跳过");
            }
            else
            {
                string stdout, stderr;
                try
                {
                    int code = Proc.Run(python, Proc.Quote(helper), out stdout, out stderr);
                    string text = (stdout + " " + stderr).Replace("\r", " ").Replace("\n", " ").Trim();
                    log.AppendLine("fix-opencode-session.py：返回码 " + code.ToString(CultureInfo.InvariantCulture) + "；" + text);
                }
                catch (Exception ex)
                {
                    log.AppendLine("fix-opencode-session.py：执行失败 " + ex.Message);
                }
            }
            return log.ToString();
        }

        // 一键检测：检测 → 能自动修的自动修 → 再检测，最多 3 轮，直到没有可自动修复的问题（手动按钮仍保留）
        private void SetStatus(string text, Color color)
        {
            if (lblStatus == null) { return; }
            lblStatus.ForeColor = color;
            lblStatus.Text = text;
        }

        private void RunDoctor()
        {
            // 采集与修复全部放到后台线程：界面（含窗口“无响应”判定）始终保持可交互
            if (doctorRunning) { return; }
            doctorRunning = true;
            if (btnDoctorRun != null) { btnDoctorRun.Enabled = false; }
            SetStatus("检测中…正在采集本机环境（界面可继续用）", Color.DarkGoldenrod);

            ThreadPool.QueueUserWorkItem(delegate
            {
                var autoLog = new StringBuilder();
                DoctorResult result = null;
                string error = null;
                try
                {
                    for (int pass = 0; pass < 3; pass++)
                    {
                        result = RunDoctorCoreCollect();
                        string plan = DoctorAutoFixPlan(result.Rows);
                        if (plan.Length == 0) { break; }
                        string log = DoctorAutoFix(plan);
                        if (log.Length == 0) { break; }
                        autoLog.AppendLine("【自动修复 第 " + (pass + 1).ToString(CultureInfo.InvariantCulture) + " 轮（检测到可修项自动执行）】");
                        autoLog.AppendLine(log.TrimEnd());
                        autoLog.AppendLine("");
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        doctorRunning = false;
                        if (btnDoctorRun != null) { btnDoctorRun.Enabled = true; }
                        if (error != null)
                        {
                            SetStatus("自检失败：" + error, Color.Firebrick);
                            return;
                        }
                        RunDoctorApply(result, autoLog);
                        string cur = lblStatus == null ? "" : (lblStatus.Text ?? "");
                        if (cur.StartsWith("检测中"))
                        {
                            SetStatus("自检完成（" + DateTime.Now.ToString("HH:mm:ss") + "），界面可继续使用。", DeepGreen);
                        }
                    });
                }
                catch { doctorRunning = false; }
            });
        }

        // 看上一次自检结果，列出能自动修的项（只有本地可修的；云端区域等不在此列）
        private string DoctorAutoFixPlan()
        {
            return DoctorAutoFixPlan(doctorLastRows);
        }

        private string DoctorAutoFixPlan(List<string[]> rows)
        {
            if (rows == null) { return ""; }
            var need = new List<string>();
            foreach (string[] row in rows)
            {
                if (row == null || row.Length < 2) { continue; }
                string name = row[0] == null ? "" : row[0];
                string state = row[1] == null ? "" : row[1];
                if (state == "OK") { continue; }
                if (name.Contains("Claude 第三方配置") || name.Contains("Claude 网关地址"))
                {
                    if (!need.Contains("claude-gateway")) { need.Add("claude-gateway"); }
                }
                else if (name.Contains("Claude 自动压缩阈值"))
                {
                    if (!need.Contains("claude-870")) { need.Add("claude-870"); }
                }
            }
            return string.Join(",", need.ToArray());
        }

        private string DoctorAutoFix(string plan)
        {
            var log = new StringBuilder();
            if (plan.Contains("claude-gateway")) { log.Append(DoFixClaudeGateway()); }
            if (plan.Contains("claude-870")) { log.Append(DoWriteCompact870()); }
            pendingRestartCheck = DateTime.Now;
            log.AppendLine("· 已自动修复。需要重启 Claude 桌面版才生效；重启后程序会自动再检测一次（无需手动点）。");
            return log.ToString();
        }

        // 自检结果（纯数据，不含任何界面控件），便于整段放到后台线程采集
        private sealed class DoctorResult
        {
            public List<string[]> Rows = new List<string[]>();
            public int Ok;
            public int Warn;
            public int Fail;
            public int Skip;
            public bool ClaudeProblem;
            public bool CodexProblem;
            public string Advice = "";
        }

        private DoctorResult RunDoctorCoreCollect()
        {
            var rows = new List<string[]>();
            var warnings = new List<string>();
            var result = new DoctorResult();

            foreach (string[] pathRow in ClientPaths.DoctorRows()) { rows.Add(pathRow); }

            string python = Proc.FindPython();
            if (python == null)
            {
                rows.Add(new string[] { "Python 运行环境", "FAIL", "未找到可用 Python 3（已查安装包内置 runtime、PATH、py 启动器与常见安装位置）；助手脚本暂不可用", "运行 OpenCodeGoUsage-Setup.exe 覆盖安装以释放内置运行环境，或安装 Python 3.8+ 并勾选 Add to PATH" });
            }
            else
            {
                rows.Add(new string[] { "Python 运行环境", "OK", RuntimeProfile.PythonState(), "" });
                string helper = Path.Combine(Loader.ToolsDir(), "ccswitch-doctor.py");
                if (!File.Exists(helper))
                {
                    rows.Add(new string[] { "自检脚本", "FAIL", "缺少 ccswitch-doctor.py", "把 tools 目录整体复制过来（exe 与脚本必须在一起）" });
                }
                else
                {
                    string stdout, stderr;
                    try
                    {
                        Proc.Run(python, Proc.Quote(helper) + " " + Proc.Quote(Loader.DbPath()), out stdout, out stderr);
                        foreach (string line in stdout.Split(new char[] { (char)10, (char)13 }))
                        {
                            if (!line.StartsWith("CHECK" + (char)9)) { continue; }
                            string[] f = line.Split((char)9);
                            if (f.Length >= 4)
                            {
                                rows.Add(new string[] { f[1], f[2], f[3], f.Length > 4 ? f[4] : "" });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        rows.Add(new string[] { "自检脚本", "FAIL", "执行失败：" + ex.Message, "把 tools 目录整体复制过来" });
                    }
                }
            }

            rows.Add(new string[] { "系统架构识别", "OK", RuntimeProfile.OsLabel() + "；单文件安装包按系统架构只释放匹配的 x64 / x86 运行环境", "" });
            List<string> missingScripts = RuntimeProfile.MissingScripts();
            if (missingScripts.Count > 0)
            {
                rows.Add(new string[] { "助手脚本自动适配", "FAIL", "安装目录缺少助手脚本：" + string.Join("、", missingScripts.ToArray()), "重新运行 OpenCodeGoUsage-Setup.exe 覆盖安装，不要只复制 exe" });
            }
            else
            {
                rows.Add(new string[] { "助手脚本自动适配", "OK", RuntimeProfile.Summary(), "5 个助手脚本均为 Python 3.8+ 通用的 Windows 脚本，随单文件安装包释放；程序按本机客户端自动启用需要的脚本" });
            }

            string key = Loader.FindKey(warnings);
            if (string.IsNullOrEmpty(key))
            {
                rows.Add(new string[] { "OpenCode API 密钥", "FAIL", "没找到密钥" + (warnings.Count > 0 ? "（" + warnings[0] + "）" : ""), "在本页「程序设置」里填入 API 密钥并保存，然后重新检测" });
                rows.Add(new string[] { "OpenCode 额度接口", "SKIP", "没有密钥，跳过", "" });
            }
            else
            {
                rows.Add(new string[] { "OpenCode API 密钥", "OK", Loader.MaskKey(key) + "（来源：" + Loader.KeySource + "）", "" });
                string body = null;
                string fail = null;
                try
                {
                    body = Loader.FetchQuota(key);
                }
                catch (Exception ex)
                {
                    fail = ex.Message;
                }
                if (!string.IsNullOrEmpty(body) && body.IndexOf("percent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    rows.Add(new string[] { "OpenCode 额度接口", "OK", Loader.UsageEndpoint + "：返回正常，已读到额度百分比", "" });
                }
                else if (fail != null)
                {
                    rows.Add(new string[] { "OpenCode 额度接口", "FAIL", "请求失败：" + fail, "检查网络（代理/梯子）与密钥是否有效" });
                }
                else
                {
                    rows.Add(new string[] { "OpenCode 额度接口", "FAIL", "返回内容里没有额度字段", "确认接口地址正确：" + Loader.UsageEndpoint });
                }
            }

            // 服务密钥（oc_sk_）与工作区 / 账号识别
            string serviceKey = txtServiceKey == null ? "" : txtServiceKey.Text.Trim();
            if (serviceKey.Length == 0 && txtOfficialKey != null) { serviceKey = txtOfficialKey.Text.Trim(); }
            if (serviceKey.Length == 0) { serviceKey = Loader.ConfigValue("serviceKey"); }
            if (serviceKey.Length == 0 && !string.IsNullOrEmpty(key) && key.StartsWith("oc_sk_", StringComparison.OrdinalIgnoreCase))
            {
                serviceKey = key; // 新账号的 oc_sk_ 是统一密钥，无需再创建第二把“服务密钥”
            }

            if (serviceKey.Length == 0)
            {
                rows.Add(new string[] { "统一密钥（oc_sk_…）", "WARN",
                    "未配置：只能读本机请求记录，读不到官方真实 token、请求数、金额",
                    "新账号把同一把 oc_sk_ 填到「额度 / 推理密钥」后保存即可；程序会自动同步到官方用量字段" });
                rows.Add(new string[] { "工作区 / 账号识别", "WARN",
                    "没有服务密钥就无法识别当前密钥属于哪个工作区 / 服务账号",
                    "按上一行的提示创建 oc_sk_… 后再检测，程序会显示识别到的工作区 / 服务账号名" });
            }
            else if (!serviceKey.StartsWith("oc_sk_"))
            {
                rows.Add(new string[] { "统一密钥（oc_sk_…）", "WARN",
                    "当前是旧版 sk- 推理密钥；它可以读旧额度，但通常不能读取 v2 官方用量",
                    "新账号请直接使用 Keys 页创建的 oc_sk_ 统一密钥（创建后通常只显示一次）" });
            }
            else
            {
                string accountLabel = "";
                string probeNote;
                if (doctorProbeValid)
                {
                    probeNote = doctorProbeNote;
                    accountLabel = doctorProbeLabel;
                    doctorProbeValid = false;      // 用掉即失效，手动检测仍会现场联网
                }
                else
                {
                    probeNote = ProbeOfficialUsage(serviceKey, out accountLabel);
                }
                if (probeNote.Length == 0)
                {
                    string known = Loader.ConfigValue("accountLabel");
                    if (accountLabel.Length == 0) { accountLabel = "(官方未返回账号名)"; }
                    rows.Add(new string[] { "统一密钥（oc_sk_…）", "OK",
                        "HTTP 200，可读取官方用量；识别到工作区 / 服务账号：" + accountLabel,
                        "" });
                    bool inArchive = false;
                    if (accountLabel != "(官方未返回账号名)")
                    {
                        for (int ai = 0; ai < accountList.Count; ai++)
                        {
                            if (accountList[ai][1] == accountLabel)
                            {
                                inArchive = true;
                                if (cboAccount != null && ai < cboAccount.Items.Count) { cboAccount.SelectedIndex = ai; }
                                break;
                            }
                        }
                    }
                    accountPendingLabel = (!inArchive && accountLabel != "(官方未返回账号名)"
                        && known.Length > 0 && known != accountLabel) ? accountLabel : "";
                    UpdateAccountInfo();
                    if (inArchive)
                    {
                        rows.Add(new string[] { "工作区 / 账号识别", "OK",
                            "当前账号：" + accountLabel + "（已在账号档案里，可在「账号档案」下拉框一键切换）",
                            "" });
                    }
                    else if (accountPendingLabel.Length > 0)
                    {
                        rows.Add(new string[] { "工作区 / 账号识别", "WARN",
                            "检测到新账号：" + accountLabel + "（上次：" + known + "）",
                            "点本页「账号档案」里的「保存当前为新账号」把它记下来；以后在下拉框选它点「切换到此账号」，5 小时 / 本周 / 本月 会按新工作区返回重算，本机会话数据日志继续共用" });
                    }
                    else
                    {
                        rows.Add(new string[] { "工作区 / 账号识别", "OK",
                            "当前账号：" + accountLabel + "（已记录，换机 / 换账号时会提示）",
                            "" });
                    }
                    if (accountLabel != "(官方未返回账号名)") { SaveAccountLabel(accountLabel); }
                    // 档案标签用“识别到的账号名”，不留占位标签（如 New Go account (oc_sk_, 2026-10-08)）
                    if (accountLabel != "(官方未返回账号名)" && accountCurrentId.Length > 0)
                    {
                        for (int ai = 0; ai < accountList.Count; ai++)
                        {
                            if (accountList[ai][0] == accountCurrentId && accountList[ai][1] != accountLabel)
                            {
                                accountList[ai][1] = accountLabel;
                                SaveAccounts();
                                FillAccountCombo();
                                break;
                            }
                        }
                    }
                }
                else
                {
                    rows.Add(new string[] { "统一密钥（oc_sk_…）", "FAIL",
                        probeNote,
                        "401=密钥无效 / 已撤销；403=密钥没有读用量权限（Keys 页权限要选 All，旧密钥建议重建）；400=参数问题。注意：v1 用量接口已被官方废弃，程序已改用 v2：/console/api/v2/usage/export?range=7d|30d|90d" });
                }
            }
            // Claude 重启后的缓存预热：重启后先发 2~3 条把前缀写进缓存，之后应回到 99%
            {
                DateTime claudeStart = Loader.ClaudeNewestStart();
                if (claudeStart != DateTime.MinValue && lastSnap != null && lastSnap.Conn != null)
                {
                    int warm = 0, warmZero = 0;
                    long warmTotal = 0, warmHit = 0;
                    // 判定口径与缓存命中率一致：用“重启后最近 5 条”算命中率，避免预热早期的写入把平均一直拖低
                    int warmRecent = 0;
                    long warmRecentTotal = 0, warmRecentHit = 0;
                    foreach (ConnRow row in lastSnap.Conn)   // Conn 是“新→旧”
                    {
                        if (row.AppType == null || !row.AppType.StartsWith("claude", StringComparison.OrdinalIgnoreCase)) { continue; }
                        DateTime stamp;
                        if (!DateTime.TryParse(row.Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp)) { continue; }
                        if (stamp < claudeStart) { continue; }
                        long tot = row.InTokens + row.CacheRead;
                        if (tot < 5000) { continue; }
                        warm++;
                        if (row.CacheRead <= 0) { warmZero++; }
                        if (warmRecent < 5)
                        {
                            warmRecent++;
                            warmRecentTotal += tot;
                            warmRecentHit += row.CacheRead;
                        }
                    }
                    warmTotal = warmRecentTotal;
                    warmHit = warmRecentHit;
                    double warmPct = warmTotal > 0 ? warmHit * 100.0 / warmTotal : 0;
                    string how = "重启时间(本机) " + claudeStart.ToString("MM-dd HH:mm:ss") + "；重启后大请求 " + warm.ToString(CultureInfo.InvariantCulture)
                        + " 条（按最近 " + Math.Min(5, warm).ToString(CultureInfo.InvariantCulture) + " 条判定）";
                    string pctText = warmPct.ToString("N1", CultureInfo.InvariantCulture) + "%";
                    if (warm == 0)
                    {
                        rows.Add(new string[] { "Claude 缓存预热", "WARN", how + "：还没有请求",
                            "重启 Claude 后先发 2~3 条短消息把前缀写进缓存，再开始正式工作；本行会自动转绿" });
                    }
                    else if (warm < 3)
                    {
                        rows.Add(new string[] { "Claude 缓存预热", "WARN", how + "：预热中（命中 " + pctText + "）",
                            "再发 1~2 条（累计 2~3 条）后应回到 99%；本行会自动转绿" });
                    }
                    else if (warmPct >= 99)
                    {
                        rows.Add(new string[] { "Claude 缓存预热", "OK", how + "：已预热，命中 " + pctText + "（" + warmZero.ToString(CultureInfo.InvariantCulture) + " 条完全未命中）", "" });
                    }
                    else if (warmPct >= 94)
                    {
                        rows.Add(new string[] { "Claude 缓存预热", "OK", how + "：命中 " + pctText + "（正常区间）", "" });
                    }
                    else
                    {
                        rows.Add(new string[] { "Claude 缓存预热", "FAIL", how + "：重启并预热后仍只有 " + pctText,
                            "已过 3 条仍偏低：点本页「诊断 / 修复（Claude 网关 / 区域）」；若是换号后首次，可再点「一键轮换会话值」并重启 Claude" });
                    }
                }
            }

            // 缓存命中率 / 会话路由检测：最近几条「大请求」如果完全不吃缓存，说明该会话被上游路由到不共享缓存的后端
            {
                var cacheLines = new List<string>();
                if (lastSnap != null && lastSnap.Conn != null && lastSnap.Conn.Count > 0)
                {
                    foreach (CacheStat stat in ComputeCacheStats(lastSnap.Conn))
                    {
                        if (stat.Big < 5) { continue; }
                        string label = stat.Label + " 缓存命中率";
                        string sess = ClaudeSessionIdFromConfig();
                        string sessNote = (stat.Label != "Codex" && stat.Label != "OpenCode 桌面版" && sess.Length > 0) ? "；当前 x-opencode-session=" + sess.Substring(0, Math.Min(8, sess.Length)) + "…" : "";
                        string baseNote = stat.Baseline >= 0 ? string.Format("，基线 {0:N1}%", stat.Baseline) : "";
                        string coldNote = stat.ColdSkipped > 0 ? string.Format("，已排除 {0} 条冷启动", stat.ColdSkipped) : "";
                        double jv; string jt;
                        JudgeOf(stat, out jv, out jt);
                        string staleNote = stat.LastSeen == DateTime.MinValue ? ""
                            : string.Format("；最近一条大请求 {0} 分钟前{1}",
                                (int)Math.Max(0, (DateTime.Now - stat.LastSeen).TotalMinutes),
                                (DateTime.Now - stat.LastSeen).TotalMinutes > 10 ? "（已停止请求，不弹窗告警）" : "");
                        string detail = string.Format("最近5/10/15/20条 = {0}/{1}/{2}/{3}｜严格判定窗口 {4} = {5:N1}%（低于 94% 触发告警；{6} 条完全未命中{7}）| 近60分钟 {8:N1}% 仅参考（{9} 条大请求 ≥5k token{10}）| 合计 {11} token，其中缓存读 {12}{13}",
                            RecentText(stat.Recent5Pct), RecentText(stat.Recent10Pct), RecentText(stat.Recent15Pct), RecentText(stat.Recent20Pct),
                            jt, jv, stat.Zero, baseNote, stat.Pct, stat.Big, coldNote,
                            Loader.TokenText(stat.Total), Loader.TokenText(stat.Hit), sessNote) + staleNote
                            + (stat.ZeroBig > 0 ? string.Format("；整段未命中 {0} 条（请求体 ≥{1}K，共 {2} token）",
                                stat.ZeroBig, ZeroBigMin / 1000, Loader.TokenText(stat.ZeroBigTokens)) : "");
                        if (jv < 0)
                        {
                            rows.Add(new string[] { label, "OK", detail + "（样本不足，未判定）", "" });
                            cacheLines.Add(label + "：" + StateText("OK") + "　" + detail);
                            continue;
                        }
                        if (jv >= 94)
                        {
                            rows.Add(new string[] { label, "OK", detail + "（正常）", "" });
                        }
                        else if (jv >= 50)
                        {
                            rows.Add(new string[] { label, "WARN", detail,
                                "低于 94%（持续下降）或比基线猛降 ≥5 个点（如 99.9% → 94.9%）都会弹窗告警。未命中输入 $0.15/M vs 缓存读 $0.003/M（差 50 倍）；" + RotationAdviceText(label) });
                        }
                        else
                        {
                            rows.Add(new string[] { label, "FAIL", detail,
                                "该会话很可能被上游路由到不共享前缀缓存的后端（2026-10-06 实测：换会话值后 0% → 99%）。" + RotationAdviceText(label) });
                        }
                        cacheLines.Add(label + "：" + StateText(jv >= 94 ? "OK" : (jv >= 50 ? "WARN" : "FAIL")) + "　" + detail);
                    }
                }
                CacheRowsEcho = cacheLines;
            }
            // 1M 上下文 95% 规则：Claude / Codex 两侧的自动压缩窗口都必须是 87 万
            const int WantCompact = 870000;
            string homeDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string wantText = WantCompact.ToString(CultureInfo.InvariantCulture);
            {
                string claudeFile = Path.Combine(ClientPaths.ClaudeConfigDir(), "settings.json");
                string raw = "";
                bool fileExists = File.Exists(claudeFile);
                if (fileExists) { try { raw = File.ReadAllText(claudeFile, Encoding.UTF8); } catch { } }
                List<string> models1M = ModelCaps.Claude1MModels();
                List<string> modelsNon = ModelCaps.ClaudeNon1MModels();
                int hit = 0;
                foreach (string mm in models1M)
                {
                    Match mt = Regex.Match(raw, "\"" + Regex.Escape(mm) + "\"\\s*:\\s*\\{[^{}]*\"autoCompactWindow\"\\s*:\\s*" + wantText);
                    if (mt.Success) { hit++; }
                }
                int totalAutoCompact = Regex.Matches(raw, "\"autoCompactWindow\"\\s*:\\s*\"?[0-9]").Count;
                bool globalTop = totalAutoCompact > hit;   // 多于按模型命中的数量，说明还有顶层/全局的 autoCompactWindow
                bool globalEnv = Regex.IsMatch(raw, "\"CLAUDE_CODE_AUTO_COMPACT_WINDOW\"\\s*:");
                string userEnv = Environment.GetEnvironmentVariable("CLAUDE_CODE_AUTO_COMPACT_WINDOW", EnvironmentVariableTarget.User) ?? "";
                bool userEnvSet = userEnv.Trim().Length > 0;

                if (!fileExists)
                {
                    rows.Add(new string[] { "Claude 自动压缩阈值", "FAIL",
                        "找不到 " + claudeFile,
                        "先启动一次 Claude 桌面版生成该文件，再点「开始检测」" });
                }
                else if (models1M.Count == 0)
                {
                    rows.Add(new string[] { "Claude 自动压缩阈值", "WARN",
                        "读不到 Claude 模型目录（Claude-3p\\model-catalog\\catalog.json），无法按模型识别 1M 上下文",
                        "启动一次 Claude 桌面版让模型目录更新后再检测" });
                }
                else if (hit == models1M.Count && !globalTop && !globalEnv && !userEnvSet)
                {
                    rows.Add(new string[] { "Claude 自动压缩阈值", "OK",
                        "按模型：modelSettings 已为 " + hit.ToString(CultureInfo.InvariantCulture) + "/" + models1M.Count.ToString(CultureInfo.InvariantCulture) + " 个 1M 模型写 autoCompactWindow=" + wantText + "；全局 autoCompactWindow / env / 用户级环境变量已清除（非 1M 模型：" + (modelsNon.Count > 0 ? string.Join("、", modelsNon.ToArray()) : "无") + " 不受影响）", "" });
                }
                else
                {
                    rows.Add(new string[] { "Claude 自动压缩阈值", "WARN",
                        "按模型命中 " + hit.ToString(CultureInfo.InvariantCulture) + "/" + models1M.Count.ToString(CultureInfo.InvariantCulture) + " 个 1M 模型（目标 autoCompactWindow=" + wantText + "）；全局顶层 autoCompactWindow=" + (globalTop ? "仍在" : "无") + "、settings env=" + (globalEnv ? "仍在" : "无") + "、用户级环境变量=" + (userEnvSet ? userEnv.Trim() : "无"),
                        "点本页「一键写入 870K（Claude 自动压缩阈值）」：只给 1M 模型写 modelSettings，并清掉全局项（避免影响非 1M 模型）" });
                }
            }

            {
                string codexFile = Path.Combine(ClientPaths.CodexHome(), "config.toml");
                string limit = "", window = "", scope = "";
                if (!File.Exists(codexFile))
                {
                    rows.Add(new string[] { "Codex 自动压缩阈值", "SKIP",
                        "没找到 " + codexFile + "（未安装 Codex 或还没跑过）", "" });
                }
                else
                {
                    try
                    {
                        foreach (string line in File.ReadAllLines(codexFile, Encoding.UTF8))
                        {
                            Match m = Regex.Match(line, "^\\s*model_auto_compact_token_limit\\s*=\\s*([0-9]+)");
                            if (m.Success) { limit = m.Groups[1].Value; continue; }
                            m = Regex.Match(line, "^\\s*model_context_window\\s*=\\s*([0-9]+)");
                            if (m.Success) { window = m.Groups[1].Value; continue; }
                            m = Regex.Match(line, "^\\s*model_auto_compact_token_limit_scope\\s*=\\s*\"?([A-Za-z_]+)\"?");
                            if (m.Success) { scope = m.Groups[1].Value; }
                        }
                    }
                    catch { }
                    string cxModel = "";
                    try { cxModel = GetCodexActualModelName(); } catch { }
                    string cxSource = "";
                    long cxCtx = cxModel.Length > 0 ? ResolveCodexModelContext(cxModel, out cxSource) : 0;
                    string cxNote = cxModel.Length > 0
                        ? ("；实际模型=" + cxModel + (cxCtx > 0 ? ("（" + FmtCtx(cxCtx) + "，" + (cxCtx >= 1000000 ? "支持 1M" : "非 1M，不适用 870K") + "）") : "（上下文未知）"))
                        : "；未能识别实际模型";
                    if (limit == wantText && window == "1048576" && cxCtx > 0 && cxCtx < 1000000)
                    {
                        rows.Add(new string[] { "Codex 自动压缩阈值", "WARN",
                            "config.toml：model_context_window=1048576、model_auto_compact_token_limit=870000" + cxNote + "（当前实际模型不支持 1M，870K 不适用）",
                            "切回支持 1M 的模型；或按当前模型窗口调整 config.toml 阈值" });
                    }
                    else if (limit == wantText && window == "1048576")
                    {
                        rows.Add(new string[] { "Codex 自动压缩阈值", "OK",
                            "config.toml：model_context_window=1048576、model_auto_compact_token_limit=870000、scope=" + (scope.Length > 0 ? scope : "未设置") + cxNote, "" });
                    }
                    else
                    {
                        string cxFix = (cxCtx >= 1000000)
                            ? "点本页「一键写入 870K（Codex 自动压缩阈值）」：按实际模型识别为 1M 后写入 1048576 / 870000 / total"
                            : ((cxCtx > 0 && cxCtx < 1000000) ? "当前实际模型不支持 1M，不写入 870K；切到 1M 模型后再点一键写入" : "在 config.toml 写 model_context_window = 1048576、model_auto_compact_token_limit = 870000、model_auto_compact_token_limit_scope = \"total\"");
                        rows.Add(new string[] { "Codex 自动压缩阈值", "WARN",
                            "config.toml 当前：context_window=" + (window.Length > 0 ? window : "未设置") + "、自动压缩阈值=" + (limit.Length > 0 ? limit : "未设置") + "、scope=" + (scope.Length > 0 ? scope : "未设置") + cxNote,
                            cxFix });
                    }
                }
            }
            rows.Add(new string[] { "Claude 桌面版手动压缩指令", "OK", "在 Claude 会话输入框发送：/compact", "" });
            rows.Add(new string[] { "Codex 桌面版手动压缩指令", "OK", "在 Codex 会话输入框发送：/compact", "" });
            rows.Add(new string[] { "OpenCode 桌面版手动压缩指令", "OK", "在 opencode 会话输入框发送：/compact（快捷键 <leader>c）；或终端执行：opencode api post /api/session/<会话ID>/compact --data \"{}\"", "" });
            {
                string memDetail;
                string memState = MemoryGate.DoctorState(out memDetail);
                rows.Add(new string[] { "内存泄漏门禁", memState, memDetail,
                    "每 30 秒采样内存；超过软阈值自动 GC + 收缩工作集并裁剪风控缓存；超过硬阈值提醒" });
            }
            rows.Add(new string[] { "账号密码", "OK",
                "不需要填写账号密码：新账号一把 oc_sk_ 统一密钥即可用于推理、额度与官方用量；旧账号仍兼容 sk-",
                "" });

            int ok = 0, warn = 0, failCount = 0, skip = 0;
            bool claudeProblem = false;
            bool codexProblem = false;
            foreach (string[] row in rows)
            {
                if (row[1] == "OK") { ok++; }
                else if (row[1] == "WARN") { warn++; }
                else if (row[1] == "FAIL")
                {
                    failCount++;
                    if (row[0].StartsWith("Claude")) { claudeProblem = true; }
                    if (row[0].StartsWith("Codex")) { codexProblem = true; }
                }
                else { skip++; }
            }

            // 自检结果落档，便于事后核对（尤其是 Claude settings.json 有没有被第三方重写抹掉）
            try
            {
                string doctorDir = Path.Combine(Loader.ToolsDir(), "history");
                if (!Directory.Exists(doctorDir)) { Directory.CreateDirectory(doctorDir); }
                var doctorText = new StringBuilder();
                doctorText.AppendLine("自检时间(本机)\t" + DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss"));
                doctorText.AppendLine("检查项\t状态\t详情\t解决方法");
                foreach (string[] row in rows)
                {
                    doctorText.AppendLine(row[0] + "\t" + StateText(row[1]) + "\t" + row[2] + "\t" + row[3]);
                }
                doctorText.AppendLine("汇总\t通过 " + ok.ToString(CultureInfo.InvariantCulture) + " / 提醒 " + warn.ToString(CultureInfo.InvariantCulture)
                    + " / 失败 " + failCount.ToString(CultureInfo.InvariantCulture) + " / 跳过 " + skip.ToString(CultureInfo.InvariantCulture));
                File.WriteAllText(Path.Combine(doctorDir, "doctor-last.tsv"), doctorText.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }

            var advice = new StringBuilder();
            advice.AppendLine("判定口径：只对本机已安装的 AI 程序做检测；未安装的项目显示 SKIP。");
            if (CacheRowsEcho != null)
            {
                foreach (string line in CacheRowsEcho) { advice.AppendLine(line); }
            }
            // 这两项在表格底部容易被窗口截断，所以同步显示在结论区，做到一眼可见
            foreach (string[] compactRow in rows)
            {
                if (compactRow[0] == "Claude 自动压缩阈值" || compactRow[0] == "Codex 自动压缩阈值")
                {
                    advice.AppendLine(compactRow[0] + "：" + StateText(compactRow[1]) + "　" + compactRow[2]);
                }
            }
            advice.AppendLine("通过 " + ok.ToString(CultureInfo.InvariantCulture) + " 项；提醒 " + warn.ToString(CultureInfo.InvariantCulture)
                + " 项；失败 " + failCount.ToString(CultureInfo.InvariantCulture) + " 项；跳过 " + skip.ToString(CultureInfo.InvariantCulture) + " 项。");
            if (failCount == 0 && warn == 0)
            {
                advice.AppendLine("结论：环境检测通过，程序可正常运行，无错误。");
            }
            else if (failCount == 0)
            {
                advice.AppendLine("结论：没有阻断性错误，但有提醒项。按上表「解决方法」处理后再检测一次。");
            }
            else
            {
                advice.AppendLine("结论：检测到 " + failCount.ToString(CultureInfo.InvariantCulture) + " 项必须先处理。");
                if (claudeProblem)
                {
                    advice.AppendLine("· Claude 侧：点本页「诊断 / 修复（Claude 网关 / 区域）」（与主界面顶部的一键修复同一套脚本），"
                        + "然后重启 Claude 桌面版，回到本页再点「开始检测」。");
                }
                if (codexProblem)
                {
                    advice.AppendLine("· Codex 侧：本程序不写 Codex 配置（避免与其它工具抢写）。如确有需要，手动运行 tools\\fix-codex-session.py，然后重启 Codex 桌面版。");
                }
                advice.AppendLine("· 修复完成并重启后再检测；全部改绿就表示可正常运行。");
            }
            result.Rows = rows;
            result.Ok = ok;
            result.Warn = warn;
            result.Fail = failCount;
            result.Skip = skip;
            result.ClaudeProblem = claudeProblem;
            result.CodexProblem = codexProblem;
            result.Advice = advice.ToString();
            return result;
        }

        // 把采集结果写进界面（必须在 UI 线程执行）
        private void RunDoctorApply(DoctorResult result, StringBuilder autoLog)
        {
            if (gridDoctor == null || result == null) { return; }
            gridDoctor.Rows.Clear();
            foreach (string[] row in result.Rows)
            {
                int index = gridDoctor.Rows.Add(row[0], StateText(row[1]), row[2], row[3]);
                Color tone;
                if (row[1] == "OK") { tone = DeepGreen; }
                else if (row[1] == "WARN") { tone = Color.DarkGoldenrod; }
                else if (row[1] == "FAIL") { tone = Color.Firebrick; }
                else { tone = Color.DimGray; }
                gridDoctor.Rows[index].Cells[1].Style.ForeColor = tone;
                gridDoctor.Rows[index].Cells[1].Style.Font = new Font(gridDoctor.Font, FontStyle.Bold);
                if (row[1] == "FAIL")
                {
                    gridDoctor.Rows[index].DefaultCellStyle.BackColor = Color.FromArgb(255, 240, 240);
                }
            }

            doctorLastRows = result.Rows;
            string advice = result.Advice;
            if (autoLog != null && autoLog.Length > 0) { advice = autoLog.ToString() + advice; }
            if (txtDoctorAdvice != null) { txtDoctorAdvice.Text = advice; }

            if (lblDoctorSummary != null)
            {
                if (result.Fail == 0 && result.Warn == 0)
                {
                    lblDoctorSummary.Text = "✔ 环境检测通过：程序可正常运行，无错误。（" + DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss") + "）";
                    lblDoctorSummary.ForeColor = DeepGreen;
                }
                else if (result.Fail == 0)
                {
                    lblDoctorSummary.Text = "⚠ 没有阻断性错误，但有 " + result.Warn.ToString(CultureInfo.InvariantCulture) + " 项提醒。";
                    lblDoctorSummary.ForeColor = Color.DarkGoldenrod;
                }
                else
                {
                    lblDoctorSummary.Text = "✖ 检测到 " + result.Fail.ToString(CultureInfo.InvariantCulture) + " 项异常"
                        + (result.ClaudeProblem ? "（包含 Claude 侧，可直接点本页一键修复）" : "") + "。";
                    lblDoctorSummary.ForeColor = Color.Firebrick;
                }
            }
        }

        private static string StateText(string state)
        {
            if (state == "OK") { return "通过"; }
            if (state == "WARN") { return "提醒"; }
            if (state == "FAIL") { return "失败"; }
            if (state == "SKIP") { return "跳过"; }
            return state;
        }

        private TabPage BuildSourceTab()
        {
            var page = new TabPage("来源与留档");
            page.Padding = new Padding(10, 8, 10, 8);

            var scroll = new Panel();
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;

            var grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Top;
            grid.AutoSize = true;
            grid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            grid.ColumnCount = 1;
            grid.RowCount = 1;

            lblSrcApp = AddSourceRow(grid, "应用名称：OpenCode Go 额度查询", true);
            lblSrcFolder = AddSourceRow(grid, "来源文件夹：" + Loader.ToolsDir(), false);
            lblSrcTag = AddSourceRow(grid, "开发来源标签：Codex开发", false);
            lblSrcHistory = AddSourceRow(grid, "二创三创记录：脱敏复刻版（2026.12.27 首版；2026.12.29 更新）", false);
            AddSourceRow(grid, "所属应用程序：opencode-go-usage", false);
            AddSourceRow(grid, " ", false);

            string exePath = Application.ExecutablePath;
            lblSrcExe = AddSourceRow(grid, "程序来源（当前运行的 exe）：" + exePath, false);
            lblSrcExeTime = AddSourceRow(grid, string.Format("最近更新（exe 最后写入时间，本机）：{0:yyyy.MM.dd HH:mm:ss}", File.GetLastWriteTime(exePath)), false);
            lblSrcVersion = AddSourceRow(grid, "程序版本：" + Application.ProductVersion, false);
            AddSourceRow(grid, " ", false);

            lblSrcApi = AddSourceRow(grid, "额度接口：https://opencode.ai/zen/go/v1/usage", false);
        AddSourceRow(grid, "接口口径：该接口只返回 5 小时 / 每周 / 每月的百分比与重置时间，不返回 token 数，也不返回金额。", false);
        AddSourceRow(grid, "token 口径（2026.09.20 修正）：claude / claude-desktop 的 input_tokens 只算未命中缓存的部分，真实请求体 = 非缓存输入 + 缓存读取；Codex 的 input_tokens 是总输入，缓存读取是它的子集，相加会把缓存算两遍。", false);
        AddSourceRow(grid, "→ 现已按上述口径归一：额度页的已消耗 token / 前三模型 / 估算金额，窗口余量的窗口占用、占用率、越线预警，以及缓存命中率，都不再对 Codex 行重复计入缓存。", false);
        AddSourceRow(grid, "真实用量接口：GET /console/api/v2/usage/export?range=7d|30d|90d（返回 CSV：day / model / requests / input_tokens / output_tokens / cache_read_tokens / cost_micro_cents），必须用 oc_sk_ 开头的服务 API 密钥；本机 CC Switch 里的 sk- 推理密钥调用会返回 403。旧的 /api/v1/usage/export 已被官方废弃——已迁移 v2 的组织调用 v1 一律 403（2026-09-27 实测）。", false);
        AddSourceRow(grid, "「官方用量」页：按 7d / 30d / 90d 拉官方 CSV（v2，按 UTC 零点对齐、按「日 × 模型」聚合），显示官方按模型 / 按天的 token、请求数与金额，并与本机 CC Switch 同窗口数据对账；原始 CSV 留档到 history\\official-usage-*.csv。v2 不再提供 reasoning_effort 与逐条请求明细。", false);
        AddSourceRow(grid, "整段未命中提醒：单条缓存读 = 0 且请求体 ≥ 20K token 时，会单独计数（额度页「60分 … (整段未命中N条)」、环境自检行、弹窗）。这类请求多半是子任务 / 新上下文的首轮，本来就没有可复用前缀，不算链路故障；但它们会被窗口平均稀释，所以单独列出来。", false);
        AddSourceRow(grid, "账号档案（环境自检页「账号档案」行，存在 tools/accounts.txt）：每条档案 = 标签 + API 密钥（sk-，读 5小时/本周/本月额度）+ 服务密钥（oc_sk-，读官方用量与工作区身份）+ 额度接口。点「切换到此账号」后：两把密钥写回配置并立即刷新，5 小时 / 本周 / 本月 的已用%与重置时间全部以新工作区返回为准。", false);
        AddSourceRow(grid, "跨账号共用：本机会话数据日志（CC Switch 数据库 + history 留档）不随账号切换而隔离，继续共用；切换账号只影响“读哪个账号的额度与官方用量”。", false);
        AddSourceRow(grid, "弹窗预警前提：若客户端已经停止请求（最近一条大请求超过 10 分钟），样本已过期，不再弹窗告警（仅界面显示）——避免客户端已经停了还反复提醒。", false);
        AddSourceRow(grid, "弹窗开关（环境自检页「命中率异常时弹窗」，存入配置 cacheAlertPopup）：默认开启；关掉后命中率异常只在额度页确认文字与连通性表「缓存命中率」列里显示，不再弹系统通知/程序内弹窗。", false);
        AddSourceRow(grid, "「缓存命中率」列（最近 10 次请求连通性表，思考列右侧）：单条请求的命中率。Codex = 缓存读 ÷ 总输入（input 已含缓存）；Claude = 缓存读 ÷（未命中输入 + 缓存读）。颜色档位同 Token 曲线：≥99.9% 紫 / 99~99.9% 模黄 / 95~99% 青蓝 / 10~95% 白 / ≤10% 红。", false);
        AddSourceRow(grid, "「模型（实际）」为什么会出现 claude-fable-5：失败行（502/403/400…）上游没有返回，该列会回填成客户端请求的模型名，不代表真把 claude-fable-5 发给了上游；成功行才显示网关映射后的实际模型（如 deepseek-v4.1-flash）。", false);
        AddSourceRow(grid, "缓存命中率判定（额度页「当前缓存命中率」与弹窗）：样本只取单条 ≥5k token 的大请求，并排除冷启动（距上一条大请求 >10 分钟且完全未命中的那条不计）。判定窗口共 4 个：最近5条 / 10条 / 15条 / 20条（均为 ≥5k token 的大请求、已排除冷启动）。严格判定取样本足够的最长窗口（20 → 15 → 10 → 5），其中 15/20 条严格执行 94%；5/10 条容忍新会话工具调用的正常波动（单条未命中就是当轮新内容），只有 <80% 才算崩。60 分钟累计仅作参考显示，不参与判定。", false);
        AddSourceRow(grid, "告警阈值：实时缓存读 <94%（持续下降）或比基线（近期最好水平）猛降 ≥5 个点（如 99.9% → 94.9%）；命中后系统通知 + 程序内右下角弹窗（需手动确认，同一轮异常只提醒一次）。轮换支持状态：Claude 支持轮换（点「立即轮换会话值」并重启 Claude 桌面版）；Codex 暂未设置；OpenCode 不支持轮换。", false);
        AddSourceRow(grid, "Token 曲线口径（复合分布图，按小时 / 按天，查看天数可选 1/3/7/14/30/90 天）：上方 1/5 红绿柱 = 输出（绿，下段）/ 输入（红，上段，含缓存读 + 未命中输入）token 占比。下方 4/5：柱高 = 该时段合计 token（左轴九档 1M、5M、10M、20M、30M、50M、80M、100M、100M+，含缓存读，≥100M 归 100M+ 档）；柱内五色 = 该时段 token 的实际缓存命中率档位构成（自下而上：黄 <90%、灰 90–95%、橙 95–99%、粉 99–99.9%、紫 ≥99.9%，各段高度 = 该档 token 占比）。右侧不是百分比刻度轴，而是「颜色 = 缓存命中率档位」图例：紫 ≥99.9%、粉 99–99.9%、橙 95–99%、灰 90–95%、黄 <90%（掉缓存）；黄/灰分界即 90% 标准线。", false);
        AddSourceRow(grid, "蓝色曲线 + 圆点：圆点在该时段柱顶（点高 = 合计 token 档位），点上方标合计 token（含缓存读），点下方标该时段平均缓存命中率%（按命中率档位着色；低于 95% 用深红字提示）。平均命中率是该时段 token 加权均值，可能高于 90% 但仍含少量黄段（部分请求 <90%）。点位过密（每格宽度 < 约 44 像素）时自动隐藏逐点文字标签，鼠标悬停显示该时段标签与明细。", false);
        AddSourceRow(grid, "三种月套餐推算（额度页）：① 已用按实际（含已发生异常）+ 剩余额度按“稳定后理想缓存”折算，括号内为“纯按当前实际线性外推”；② 按本账号正常基准折算 = 从官方用量导出按天剔除大异常日（单日缓存读 <50%）后按 token 加权的缓存读占比；③ 按理想缓存命中率 99% 折算。折算系数 = 缓存读占比×1 + 未命中占比×50（未命中输入单价是缓存读的 50 倍）。「本次缓存异常已吃掉」= 推算② − 推算①纯线性（只给 token 数量，不做金额换算）。", false);
        AddSourceRow(grid, "月额度与价目来源：官方 /v1/models（每模型 go.monthly_usage = Go 套餐美元月额度；cost = 单价与 Peak 倍数）自动同步，6 小时缓存于 history\\go-models-cache.json；取不到时回退本地表。官方文档（每月限制 / 预估请求数）见 https://opencode.ai/docs/zh-cn/go。旧版 limit-config.json 的促销倍数已停用（恒取 1.0）。", false);
            lblSrcDb = AddSourceRow(grid, "调用记录来源：" + Loader.DbPath(), false);
            lblSrcCsv = AddSourceRow(grid, "留档文件：" + Path.Combine(Loader.ToolsDir(), "history", "usage-log.csv"), false);
            lblSrcCsvInfo = AddSourceRow(grid, "留档状态：等待查询", false);

            string python = Proc.FindPython();
            lblSrcDep = AddSourceRow(grid, "依赖：python.exe（用于读取 CC Switch 数据库） -> " + (python == null ? "未找到" : python), false);
            AddSourceRow(grid, " ", false);
            AddSourceRow(grid, "月额度自动同步：平台调节月额度（例如 DeepSeek V4.1 Flash 先后调成 60 → 80 → 100 美元）后不用改程序——刷新时会重新读官方 /v1/models 的 go.monthly_usage 并显示新额度；同步时间与模型数显示在额度页「本套餐前三消耗模型」的口径行里。旧版 4x 促销机制停用（limit-config.json 的促销倍数恒取 1.0）。", false);
            AddSourceRow(grid, "提醒条：促销提醒与倒计时已移除；历史确认记录仍在 history\\promo-4x-ack.txt（不再使用）。", false);
            AddSourceRow(grid, "功能预览：点击“刷新查询”后会先只读读取 CC Switch 记录并核对模型，再按需把结果追加到上面的留档文件；本次要写入的行数与时间会在“留档状态”里显示。", false);
            AddSourceRow(grid, " ", false);

            AddSourceRow(grid, "一键修复（窗口顶部工具栏按钮，以及本页的「一键修复（Claude 网关认证 / 会话头）」）：只处理 Claude 桌面版第三方推理配置里的 x-opencode-session 请求头。", false);
        AddSourceRow(grid, "修复范围：本程序不写入 ~/.codex/config.toml（不改 Codex 的 provider、重试、超时、header）。tools\fix-codex-session.py 仍保留，但只供手动执行，避免与专门管理 Codex 配置的工具抢写。", false);
            AddSourceRow(grid, "对应问题：OpenCode Go 要求该请求头非空；空值会让请求返回 HTTP 400 MissingSessionID，并在欢迎页提示“Configured model not available”。", false);
            AddSourceRow(grid, "不涉及：CC Switch 的模型映射、Claude Code（claude）、Codex 以及额度查询本身。修复前先预览将要改动的文件，原文件自动备份为 *.bak-opencode-session。", false);
            AddSourceRow(grid, " ", false);

            var buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.WrapContents = false;
            buttons.Margin = new Padding(0, 6, 0, 0);

            var btnOpenCsv = new Button();
            btnOpenCsv.Text = "打开留档目录";
            btnOpenCsv.Width = 130;
            btnOpenCsv.Height = 28;
            btnOpenCsv.Click += delegate { OpenFolder(Path.Combine(Loader.ToolsDir(), "history")); };
            buttons.Controls.Add(btnOpenCsv);

            var btnOpenTools = new Button();
            btnOpenTools.Text = "打开工具目录";
            btnOpenTools.Width = 130;
            btnOpenTools.Height = 28;
            btnOpenTools.Click += delegate { OpenFolder(Loader.ToolsDir()); };
            buttons.Controls.Add(btnOpenTools);


            var btnCopy = new Button();
            btnCopy.Text = "复制本次结果";
            btnCopy.Width = 130;
            btnCopy.Height = 28;
            btnCopy.Click += delegate
            {
                if (lastText.Length == 0) { return; }
                try { Clipboard.SetText(lastText); lblStatus.Text = "已复制本次结果到剪贴板。"; }
                catch (Exception ex) { lblStatus.Text = "复制失败：" + ex.Message; }
            };
            buttons.Controls.Add(btnCopy);

            grid.Controls.Add(buttons, 0, grid.RowCount - 1);

            scroll.Controls.Add(grid);
            page.Controls.Add(scroll);
            return page;
        }

        private static Label AddSourceRow(TableLayoutPanel grid, string text, bool bold)
        {
            var label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Margin = new Padding(4, 4, 4, 4);
            if (bold) { label.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold); label.ForeColor = DeepGreen; }
            grid.RowCount = grid.RowCount + 1;
            grid.Controls.Add(label, 0, grid.RowCount - 2);
            return label;
        }

        private void FixSessionHeader()
        {
            string python = Proc.FindPython();
            string helper = Path.Combine(Loader.ToolsDir(), "fix-opencode-session.py");
            if (python == null)
            {
                MessageBox.Show(this, "没有找到 python.exe。", "无法修复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!File.Exists(helper))
            {
                MessageBox.Show(this, "缺少修复脚本：" + helper, "无法修复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string scope = "修复对象：Claude 桌面版（Claude Desktop）的第三方推理配置。" + Environment.NewLine
                + "检查三层：① CC Switch 本地网关 ccs- 认证；② x-opencode-session；③ OpenCode 云端模型区域。前两项可自动修复；若返回 requires Global regions，必须由用户在当前工作区 Privacy 中选择 Global。" + Environment.NewLine
                + "不涉及：CC Switch 的模型映射、Claude Code（claude）、Codex 和额度查询本身。" + Environment.NewLine
                + "原文件会按本机时间自动备份为 *.bak-opencode-session-*。程序不会结束 Claude 或其他桌面客户端进程。";

            string previewOut, previewErr;
            string preview;
            try
            {
                Proc.Run(python, Proc.Quote(helper) + " --dry-run", out previewOut, out previewErr);
                preview = previewOut.Trim();
            }
            catch (Exception ex)
            {
                preview = "（预览失败：" + ex.Message + "）";
            }

            DialogResult confirm = MessageBox.Show(this,
                scope + Environment.NewLine + Environment.NewLine
                + "预览（dry-run，尚未写入）：" + Environment.NewLine + preview + Environment.NewLine + Environment.NewLine
                + "确认执行修复吗？",
                "一键修复 — Claude 桌面版网关认证 / 会话头",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (confirm != DialogResult.OK)
            {
                lblStatus.ForeColor = Color.DimGray;
                lblStatus.Text = "已取消一键修复（未做任何修改）。";
                return;
            }

            string stdout, stderr;
            int code;
            try
            {
                code = Proc.Run(python, Proc.Quote(helper), out stdout, out stderr);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "修复失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string message = stdout.Trim();
            if (stderr.Trim().Length > 0)
            {
                message = message + "\r\n" + stderr.Trim();
            }

            bool globalRegionBlocked = message.IndexOf("GLOBAL_REGIONS_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0;
            if (code == 0 && globalRegionBlocked)
            {
                lblStatus.ForeColor = Color.DarkGoldenrod;
                lblStatus.Text = "Claude 本地网关已修复；剩余阻断：OpenCode 工作区 Privacy 需要选择 Global。";
            }
            else if (code == 0)
            {
                lblStatus.ForeColor = DeepGreen;
                lblStatus.Text = "Claude 本地网关认证与 x-opencode-session 检查通过；重启 Claude 后发消息验证上游模型。";
            }
            else
            {
                lblStatus.ForeColor = Color.Firebrick;
                lblStatus.Text = "Claude 网关修复脚本返回代码 " + code + "。";
            }
            if (globalRegionBlocked)
            {
                message += Environment.NewLine + Environment.NewLine
                    + "结论：HTTP 400 已不再是本地网关令牌或会话头问题。请求已经到达 OpenCode 上游，但 deepseek-v4.1-flash 要求 Global regions。"
                    + Environment.NewLine + "请打开 OpenCode 控制台 → 当前工作区 → Privacy → 选择 Global。程序不会自动修改云端隐私/数据区域设置。";
            }
            MessageBox.Show(this, scope + Environment.NewLine + Environment.NewLine + "本次执行结果：" + Environment.NewLine + message,
                "诊断 / 修复 — Claude 网关", MessageBoxButtons.OK, (code == 0 && !globalRegionBlocked) ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path)) { Directory.CreateDirectory(path); }
                Process.Start("explorer.exe", Proc.Quote(path));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "打开失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RefreshData()
        {
            RefreshData(false);
        }

        private void RefreshData(bool silent)
        {
            int days = (int)numDays.Value;
            string expected = txtExpected.Text.Trim();
            bool writeCsv = chkCsv.Checked;
            bool queued;
            lock (refreshGate)
            {
                refreshRequestId++;
                refreshReqDays = days;
                refreshReqExpected = expected;
                refreshReqWriteCsv = writeCsv;
                refreshReqSilent = silent;
                queued = refreshLoopRunning;
            }
            lastQueryDays = days;
            if (queued)
            {
                // 上一次查询还在进行：不丢弃本次选择，等当前 Gather 结束后立即按最新天数/配置重取。
                lblStatus.ForeColor = Color.DarkGoldenrod;
                lblStatus.Text = "查询中…（已改为最近 " + days.ToString(CultureInfo.InvariantCulture) + " 天，当前查询结束后立即按新天数重取）";
                return;
            }
            btnRefresh.Enabled = false;
            if (!silent) { Cursor = Cursors.WaitCursor; }
            if (!silent)
            {
                lblStatus.ForeColor = Color.DarkGoldenrod;
                lblStatus.Text = "查询中…";
            }
            ThreadPool.QueueUserWorkItem(delegate { RefreshWorker(); });
        }

        // 后台取数循环：每次只保留最新一次请求；用户连续改天数/配置时，旧结果直接作废，不覆盖新状态。
        private void RefreshWorker()
        {
            while (true)
            {
                int reqId, days;
                string expected;
                bool writeCsv, silent;
                lock (refreshGate)
                {
                    reqId = refreshRequestId;
                    days = refreshReqDays;
                    expected = refreshReqExpected;
                    writeCsv = refreshReqWriteCsv;
                    silent = refreshReqSilent;
                }
                Snapshot snap = null;
                string error = null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Loader.StepSink = delegate(string step)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (refreshLoopRunning) { SetStatus("查询中…" + step, Color.DarkGoldenrod); }
                        });
                    }
                    catch { }
                };
                try
                {
                    snap = Loader.Gather(days, expected, writeCsv);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                finally
                {
                    Loader.StepSink = null;
                }
                watch.Stop();
                lastRefreshSeconds = watch.Elapsed.TotalSeconds;

                bool stale;
                lock (refreshGate) { stale = (refreshRequestId != reqId); }
                if (stale)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            lblStatus.ForeColor = Color.DarkGoldenrod;
                            lblStatus.Text = "已切换到最新选择（最近 " + refreshReqDays.ToString(CultureInfo.InvariantCulture) + " 天），正在按新范围重新取数…";
                        });
                    }
                    catch { }
                    continue;
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate { FinishRefresh(reqId, snap, error, silent, days); });
                }
                catch (Exception)
                {
                    lock (refreshGate) { refreshLoopRunning = false; }
                }
                return;
            }
        }

        private void FinishRefresh(int reqId, Snapshot snap, string error, bool silent, int days)
        {
            bool stale;
            lock (refreshGate) { stale = (refreshRequestId != reqId); }
            if (stale)
            {
                // 后台结果即将显示前用户又改了选择：不应用旧结果，继续按最新请求重取。
                lblStatus.ForeColor = Color.DarkGoldenrod;
                lblStatus.Text = "已切换到最新选择（最近 " + refreshReqDays.ToString(CultureInfo.InvariantCulture) + " 天），正在按新范围重新取数…";
                ThreadPool.QueueUserWorkItem(delegate { RefreshWorker(); });
                return;
            }
            lock (refreshGate) { refreshLoopRunning = false; }
            Cursor = Cursors.Default;
            btnRefresh.Enabled = true;
            if (error != null)
            {
                if (silent)
                {
                    lblStatus.ForeColor = Color.DarkGoldenrod;
                    lblStatus.Text = "自动刷新失败（" + DateTime.Now.ToString("HH:mm:ss") + "），下一轮重试：" + error;
                    Loader.AppendAutoRefreshLog("失败", error);
                    UpdateAutoState(DateTime.Now.ToString("HH:mm:ss") + " 失败");
                    return;
                }
                lblStatus.ForeColor = Color.Firebrick;
                lblStatus.Text = "查询失败：" + error;
                return;
            }
            Apply(snap);
            if (silent)
            {
                string officialNote = FetchOfficialUsageIfConfigured();
                string detail = "额度 " + snap.Quota.Count.ToString(CultureInfo.InvariantCulture) + " 项；密钥 "
                    + snap.KeyMasked + "；" + officialNote;
                Loader.AppendAutoRefreshLog("成功", detail);
                UpdateAutoState(DateTime.Now.ToString("HH:mm:ss") + " 成功");
            }
            else if (!File.Exists(Loader.DbPath()))
            {
                // 新电脑没有 CC S：手动刷新也自动拉官方用量（API 密钥即可），让官方用量 / 窗口 token 基准尽快就绪
                string officialNote = FetchOfficialUsageIfConfigured();
                if (officialNote.IndexOf("失败", StringComparison.Ordinal) < 0)
                {
                    string tip2;
                    string tot2 = Loader.OfficialTotalsLine(out tip2);
                    snap.OfficialTotals = tot2;
                    snap.OfficialTotalsTip = tip2;
                    if (tot2.Length > 0 && lblOfficialAll != null && !quotaViewAll)
                    {
                        lblOfficialAll.Text = tot2;
                        lblOfficialAll.ForeColor = Color.FromArgb(20, 80, 150);
                    }
                }
            }
        }

        private void RenderRequestEstimate(Snapshot snap)
        {
            if (lblReqEst == null) { return; }
            string model = txtExpected == null ? "" : txtExpected.Text.Trim();
            if (model.Length == 0) { model = Loader.ExpectedDefault; }

            LimitRow found = null;
            foreach (LimitRow row in snap.Limits)
            {
                if (string.Equals(row.Model, model, StringComparison.OrdinalIgnoreCase)) { found = row; break; }
            }
            if (found == null)
            {
                QuotaTokenInfo month = QuotaInfoOf(snap, 2);
                if (month != null && month.Top.Count > 0)
                {
                    foreach (LimitRow row in snap.Limits)
                    {
                        if (row.Model == month.Top[0].Model) { found = row; break; }
                    }
                }
            }
            if (found == null)
            {
                lblReqEst.Text = "官方预估请求数：本机没有 " + model + " 的官方额度记录。";
                lblReqEst.ForeColor = Color.DimGray;
                return;
            }

            long[] local = new long[3];
            for (int i = 0; i < 3; i++)
            {
                QuotaTokenInfo info = QuotaInfoOf(snap, i);
                local[i] = info == null ? 0 : info.Requests;
            }

            var sb = new StringBuilder();
            sb.AppendFormat("官方预估请求数 · {0}：5 小时 {1:N0} / 每周 {2:N0} / 每月 {3:N0}",
                found.Model, (double)found.Eff5, (double)found.EffWeek, (double)found.EffMonth);
            sb.AppendFormat("　｜　本机实际请求：5 小时 {0:N0}（占 {1:N1}%）/ 每周 {2:N0}（占 {3:N1}%）/ 每月 {4:N0}（占 {5:N1}%）",
                local[0], PercentOf(local[0], found.Eff5), local[1], PercentOf(local[1], found.EffWeek),
                local[2], PercentOf(local[2], found.EffMonth));

            sb.AppendFormat("；月额度按官方 /v1/models 自动同步（{0} = ${1:N0}，Go 套餐）。", found.Model, found.EffectiveUsd);
            lblReqEst.ForeColor = DeepGreen;
            sb.Append("口径：官方文档《预估请求数》按典型 Go 使用模式给出，仅作参考；本机实际请求数来自 CC Switch 记录。");
            lblReqEst.Text = sb.ToString();
        }

        private static double PercentOf(long value, long total)
        {
            if (total <= 0) { return 0; }
            return value * 100.0 / total;
        }

        private static QuotaTokenInfo QuotaInfoOf(Snapshot snap, int index)
        {
            string label = index == 0 ? "5 小时" : (index == 1 ? "每周" : "每月");
            foreach (QuotaTokenInfo item in snap.QuotaTokens)
            {
                if (item.Label == label) { return item; }
            }
            return null;
        }

        // 本机 CC Switch 库里存着多个账号的历史：切号后窗口 token 会把旧账号算进来，需要标注
        private bool AccountHistoryMixed()
        {
            try
            {
                string path = AccountsPath();
                if (!File.Exists(path)) { return false; }
                string cur = "";
                var seen = new List<string>();
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) { continue; }
                    if (line.StartsWith("current=")) { cur = line.Substring(8).Trim(); continue; }
                    seen.Add(line);
                }
                if (cur.Length == 0 || seen.Count < 2) { return false; }
                for (int i = 0; i < seen.Count; i++)
                {
                    string[] f = seen[i].Split('|');
                    if (f.Length >= 2 && f[0] == cur)
                    {
                        return f[1].IndexOf("New Go account", StringComparison.OrdinalIgnoreCase) >= 0
                            || f[1].IndexOf("2026-10-08", StringComparison.Ordinal) >= 0
                            || seen.Count > 1;
                    }
                }
            }
            catch { }
            return false;
        }

        private void SetQuotaView(bool all)
        {
            quotaViewAll = all;
            Loader.SaveConfigValue("quotaView", all ? "all" : "current");
            StyleQuotaViewLinks();
            if (lastSnap != null) { Apply(lastSnap); }
        }

        private void StyleQuotaViewLinks()
        {
            if (lnkQuotaCur == null || lnkQuotaAll == null) { return; }
            lnkQuotaCur.LinkColor = quotaViewAll ? Color.Gray : DeepGreen;
            lnkQuotaCur.Font = new Font("Microsoft YaHei UI", 9.5F, quotaViewAll ? FontStyle.Regular : FontStyle.Bold);
            lnkQuotaAll.LinkColor = quotaViewAll ? DeepGreen : Color.Gray;
            lnkQuotaAll.Font = new Font("Microsoft YaHei UI", 9.5F, quotaViewAll ? FontStyle.Bold : FontStyle.Regular);
        }

        private void Apply(Snapshot snap)
        {
            lblStamp.Text = "查询时间(本机)：" + snap.Stamp
                + (lastRefreshSeconds >= 0
                    ? "　（本次取数耗时 " + lastRefreshSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " 秒）"
                    : "");
            string perfLog = Path.Combine(Loader.ToolsDir(), "history", "apply-perf.log");
            var swPerf = System.Diagnostics.Stopwatch.StartNew();
            Action<string> mark = delegate (string stage)
            {
                double ms = swPerf.Elapsed.TotalMilliseconds;
                if (ms >= 300)
                {
                    try
                    {
                        File.AppendAllText(perfLog, DateTime.Now.ToString("HH:mm:ss.fff") + "\t" + stage + "\t" + ms.ToString("0") + "ms\r\n", new UTF8Encoding(false));
                    }
                    catch { }
                }
                swPerf.Restart();
            };
            lblKey.Text = "查询密钥：" + snap.KeyMasked;
            UpdateActualMonthlyQuotaDisplay(snap);
            CheckCacheAnomaly(snap);
            CheckModelContextWarnings(snap);
            List<string> eventNotices = new List<string>();
            EventWarningStore.ScanSnapshot(snap, eventNotices);
            SessionRiskGuard.Observe(snap);
            RenderRiskView();
            RefreshEventFilterOptions();
            DrainRiskNotifications();
            NotifyEventWarnings(eventNotices);
            mark("1 缓存异常检测");

            for (int i = 0; i < 3; i++)
            {
                if (i < snap.Quota.Count)
                {
                    QuotaPeriod p = snap.Quota[i];
                    int value = (int)Math.Round(p.Percent);
                    if (value < 0) { value = 0; }
                    if (value > 100) { value = 100; }
                    bars[i].Value = value;
                    barTexts[i].Text = string.Format("已用 {0:N1}% / 剩余 {1:N1}%（状态 {2}）", p.Percent, 100 - p.Percent, p.Status);
                    double elapsedDays = Loader.QuotaWindowElapsedDays(p, i);
                    barResets[i].Text = "重置时间(本机)：" + p.ResetText
                        + (elapsedDays >= 0 ? string.Format("　统计区间 {0:N1} 天", elapsedDays) : "");
                }
                else
                {
                    bars[i].Value = 0;
                    barTexts[i].Text = "已用 -- / 剩余 --";
                    barResets[i].Text = "重置时间(本机)：--";
                }
            }

            for (int i = 0; i < 3; i++)
            {
                QuotaTokenInfo info = QuotaInfoOf(snap, i);
                if (info == null || info.Tokens <= 0)
                {
                    barTokens[i].Text = "已消耗 token：--";
                    barTokens[i].ForeColor = Color.DimGray;
                    continue;
                }
                double cacheShare = info.CacheRead * 100.0 / info.Tokens;
                barTokens[i].Text = string.Format("已消耗 token：{0}（缓存读占 {1:N1}%）· {2}{3}",
                    Loader.TokenUnit(info.Tokens), cacheShare, quotaViewAll ? "所有账号" : "当前账号",
                    info.FromOfficial ? "（官方用量·UTC 日汇总近似）" : "");
                barTokens[i].ForeColor = quotaViewAll ? Color.FromArgb(20, 80, 150) : DeepGreen;
            }

            if (lblOfficialAll != null)
            {
                if (quotaViewAll)
                {
                    if (snap.AllTimeTokens > 0)
                    {
                        lblOfficialAll.Text = string.Format("所有账号用量（本机全部记录 · 全部时间）：{0} token｜请求 {1:N0} 次｜按官方价目折算 ${2:N2}",
                            Loader.TokenUnit(snap.AllTimeTokens), snap.AllTimeRequests, snap.AllTimeCost);
                        lblOfficialAll.ForeColor = Color.FromArgb(20, 80, 150);
                    }
                    else
                    {
                        lblOfficialAll.Text = "所有账号用量（本机全部记录 · 全部时间）：暂无本机记录";
                        lblOfficialAll.ForeColor = Color.DimGray;
                    }
                }
                else if (snap.OfficialTotals.Length > 0)
                {
                    lblOfficialAll.Text = snap.OfficialTotals;
                    lblOfficialAll.ForeColor = Color.FromArgb(20, 80, 150);
                }
                else
                {
                    lblOfficialAll.Text = "OC 服务密钥查询 · OpenCode 套餐全部时间 token 使用量：暂不可用（" + snap.OfficialTotalsTip + "）";
                    lblOfficialAll.ForeColor = Color.DimGray;
                }
            }

            FitQuotaColumns();
            mark("2 额度条/官方行/列宽");

            // 订阅初始日 = 每月窗口重置时间往前推一个日历月（原来按 −30 天算，遇到 31 天的月份
            // 起点会落到 12-26，统计区间就从 12-26 起 → 漏掉 12-25 整天。2026-12-25 21:35 订阅、2027-01-25 21:35 重置）
            QuotaPeriod monthPeriod = null;
            foreach (QuotaPeriod item in snap.Quota)
            {
                if (item.Label == "每月") { monthPeriod = item; break; }
            }
            if (monthPeriod != null && monthPeriod.ResetEpoch > 0)
            {
                DateTime startLocal = DateTimeOffset.FromUnixTimeSeconds(monthPeriod.ResetEpoch).ToLocalTime().AddMonths(-1).Date;
                int span = (DateTime.Today - startLocal).Days + 1;
                subscriptionDays = Math.Max(1, Math.Min(90, span));
            }
            ApplySubscriptionDays();
            UpdateDaysHint();
            if (!manualDays && subscriptionDays > 0 && !daysRequeryDone && lastQueryDays != (int)numDays.Value)
            {
                daysRequeryDone = true;
                RefreshData(false);
            }

            string[] leftNames = new string[] { "未来 5 小时", "当前本周", "当前月" };
            string[] leftParts = new string[3];
            int tightestIndex = -1;
            double tightestLeft = double.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                QuotaTokenInfo leftInfo = QuotaInfoOf(snap, i);
                if (leftInfo == null || leftInfo.Tokens <= 0 || i >= snap.Quota.Count)
                {
                    leftParts[i] = leftNames[i] + " --";
                    continue;
                }
                double leftUsed = snap.Quota[i].Percent;
                if (leftUsed <= 0)
                {
                    leftParts[i] = leftNames[i] + " 已用 0%，暂不外推";
                    continue;
                }
                if (leftUsed >= 100)
                {
                    leftParts[i] = leftNames[i] + " 已用 100%";
                    continue;
                }
                double leftTokens = leftInfo.Tokens * (100.0 - leftUsed) / leftUsed;
                leftParts[i] = string.Format("{0} 还能用约 {1}", leftNames[i], Loader.TokenUnit((long)Math.Round(leftTokens)));
                if (100.0 - leftUsed < tightestLeft)
                {
                    tightestLeft = 100.0 - leftUsed;
                    tightestIndex = i;
                }
            }
            string tightestText = "";
            if (tightestIndex >= 0)
            {
                tightestText = "　（当前最紧：" + leftNames[tightestIndex];
                QuotaTokenInfo monthInfo = QuotaInfoOf(snap, 2);
                if (monthInfo != null && monthInfo.Tokens > 0)
                {
                    tightestText += "　本月已用 " + Loader.TokenUnit(monthInfo.Tokens) + " token";
                    double monthPct = snap.Quota.Count > 2 ? snap.Quota[2].Percent : 0;
                    if (monthPct > 0)
                    {
                        long totalCap = (long)Math.Round(monthInfo.Tokens * 100.0 / monthPct);
                        double shareNow = monthInfo.Tokens > 0 ? (double)monthInfo.CacheRead / monthInfo.Tokens : 0;
                        const double MissMultiplier = 50.0;        // 未命中输入单价 $0.15/M ÷ 缓存读 $0.003/M = 50 倍
                        double costNow = shareNow + (1 - shareNow) * MissMultiplier;

                        double measuredNormal = Loader.OfficialNormalShare;   // 自动测量：健康日加权缓存读占比
                        const double IdealShare = 0.99;                        // 理想：缓存完全正常（99%+）

                        // ① 已发生的按实际（含缓存异常）＋ 剩余额度按“稳定后理想缓存”折算
                        double costIdealBase = IdealShare + (1 - IdealShare) * MissMultiplier;
                        double idealFactor = (costNow > 0 && costIdealBase > 0) ? costNow / costIdealBase : 1.0;
                        double remainFrac = monthPct > 0 ? (100.0 - monthPct) / monthPct : 0;
                        long cap1 = (long)Math.Round(monthInfo.Tokens + monthInfo.Tokens * remainFrac * idealFactor);

                        cacheCapLinear = totalCap;
                        cacheCapNormal = -1;
                        var capText = new StringBuilder();
                        capText.Append(string.Format("推算① 实际已用＋剩余按理想折算 约 {0} token（纯线性外推 {1}）",
                            Loader.TokenUnit(cap1), Loader.TokenUnit(totalCap)));
                        long capNormal = -1;
                        if (costNow > 0)
                        {
                            if (measuredNormal > 0.5)
                            {
                                double costNormal = measuredNormal + (1 - measuredNormal) * MissMultiplier;
                                capNormal = (long)Math.Round(totalCap * costNow / costNormal);
                                cacheCapNormal = capNormal;
                                capText.Append(string.Format("　｜　推算② 按本账号正常基准（实测 {0:N1}%／{1} 正常日）约 {2} token",
                                    measuredNormal * 100, Loader.OfficialNormalDays, Loader.TokenUnit(capNormal)));
                            }
                            else
                            {
                                capText.Append("　｜　推算② 数据不足（需先拉取官方用量导出，且至少 3 个正常日）");
                            }

                            double costIdeal = costIdealBase;
                            long capIdeal = (long)Math.Round(totalCap * costNow / costIdeal);
                            capText.Append(string.Format("　｜　推算③ 按理想缓存命中率 {0:N0}% 约 {1} token", IdealShare * 100, Loader.TokenUnit(capIdeal)));
                        }
                        string lossText = capNormal > totalCap
                            ? string.Format("本次缓存异常已吃掉约 {0} token 的月套餐容量（推算② − 推算①纯线性）。", Loader.TokenUnit(capNormal - totalCap))
                            : "";
                        if (lblLeftNote != null)
                        {
                            lblLeftNote.Text = lossText + "算法："
                                + "推算① = 已用部分按当前实际（含缓存异常）＋剩余额度按“稳定后理想缓存”折算，括号内为“纯按当前实际线性外推”；"
                                + "推算② = 按本账号正常基准折算（从官方用量导出按天剔除大异常日「单日缓存读 <50%」后，按 token 加权的实测缓存读占比）；"
                                + "推算③ = 按理想缓存命中率 99% 折算。"
                                + "折算系数 = 缓存读占比×1 + 未命中占比×50（未命中输入单价是缓存读的 50 倍）。"
                                + "「未来 5 小时 / 本周 / 本月 还能用」= 本窗口已消耗 token ×（1 − 已用比例）÷ 已用比例。"
                                + "②③ 表示“如果缓存一直正常，月套餐大概能跑多少”（只给 token 数量，不做金额换算）。";
                        }
                        if (lblLeftCap != null) { lblLeftCap.Text = capText.ToString(); }
                    }
                }
                tightestText += "）";
            }
            lblLeft.Text = string.Join("　｜　", leftParts) + tightestText;
            mark("3 剩余推算");

            // 主界面：当前各客户的缓存命中率（近 60 分钟大请求；<90% 黄、<50% 红）
            if (lblZeroMiss != null)
            {
                if (snap.ZeroMissCount <= 0)
                {
                    lblZeroMiss.Text = "今日整段未命中（缓存读=0 且请求体 ≥20K）：0 条 — 没有整段未命中";
                    lblZeroMiss.ForeColor = DeepGreen;
                }
                else
                {
                    string advice = snap.ZeroMissRecentZero >= 2
                        ? "　⚠ 最近 10 条里已出现 " + snap.ZeroMissRecentZero.ToString(CultureInfo.InvariantCulture) + " 条 → Claude 可点「一键轮换会话值」并重启 Claude（Codex 暂未设置；OpenCode 不支持轮换）"
                        : "（偶发单条属上游抖动，可先观察）";
                    lblZeroMiss.Text = string.Format("今日整段未命中（缓存读=0 且请求体 ≥20K）：{0} 条，未命中 {1} token，多花约 ${2:N3}{3}",
                        snap.ZeroMissCount.ToString(CultureInfo.InvariantCulture), Loader.TokenUnit(snap.ZeroMissTokens), snap.ZeroMissWasted, advice);
                    lblZeroMiss.ForeColor = snap.ZeroMissRecentZero >= 2 ? Color.Firebrick : Color.DarkGoldenrod;
                }
            }

            if (lblRate429 != null)
            {
                string srcText = string.Format("CC S 代理 {0} 条 / Codex 直连日志 {1} 条",
                    snap.Rate429Ccs.ToString(CultureInfo.InvariantCulture),
                    snap.Rate429Log.ToString(CultureInfo.InvariantCulture));
                if (snap.Rate429Count <= 0)
                {
                    lblRate429.Text = "429 限流：最近 60 分钟 0 次（" + srcText + "）";
                    lblRate429.ForeColor = DeepGreen;
                }
                else
                {
                    string when = snap.Rate429LastEpoch > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(snap.Rate429LastEpoch).ToLocalTime().ToString("HH:mm:ss")
                        : "--";
                    lblRate429.Text = string.Format(
                        "⚠ 429 限流：最近 60 分钟 {0} 次（最近 {1}；{2}{3}）—— 这不代表套餐额度用尽，多为出口 IP 被 Cloudflare 限流或上游网关限流；建议等 30~60 秒重发，频繁出现就换出口节点。",
                        snap.Rate429Count.ToString(CultureInfo.InvariantCulture), when, srcText,
                        snap.Rate429Ray.Length > 0 ? "；CF-RAY " + snap.Rate429Ray : "");
                    lblRate429.ForeColor = snap.Rate429Count >= 2 ? Color.Firebrick : Color.DarkGoldenrod;
                }
            }

            if (lblCacheRate != null)
            {
                var cacheLine = new StringBuilder("当前缓存命中率（5/10/15/20 条大请求）：");
                var cacheShown = new List<CacheStat>();
                foreach (CacheStat stat in ComputeCacheStats(snap.Conn))
                {
                    if (stat.Big >= 5) { cacheShown.Add(stat); }
                }
                // 正常的排前面、异常的排后面，这样末尾那句“命中低于 93%”不会看错对象
                cacheShown.Sort(delegate (CacheStat a, CacheStat b) { return b.Pct.CompareTo(a.Pct); });
                bool any = false;
                double worst = 101;
                string worstTag = "近60分钟";
                CacheStat worstStat = null;
                foreach (CacheStat stat in cacheShown)
                {
                    if (any) { cacheLine.Append("　｜　"); }
                    string coldNote = stat.ColdSkipped > 0 ? string.Format("，排除冷启动 {0}", stat.ColdSkipped) : "";
                    string jt0; double jv0;
                    JudgeOf(stat, out jv0, out jt0);
                    string jvText = jv0 >= 0 ? jv0.ToString("N1", CultureInfo.InvariantCulture) + "%" : "--";
                    string shortTag = jt0.Replace("最近", "");
                    cacheLine.Append(string.Format("{0} 5/10/15/20={1}/{2}/{3}/{4}｜严格{5} {6}｜60分 {7:N1}%{8}",
                        stat.Label, RecentTextShort(stat.Recent5Pct), RecentTextShort(stat.Recent10Pct),
                        RecentTextShort(stat.Recent15Pct), RecentTextShort(stat.Recent20Pct),
                        shortTag, jvText, stat.Pct,
                        stat.ZeroBig > 0 ? string.Format("(整段未命中{0}条)", stat.ZeroBig) : ""));
                    any = true;
                    double jv; string jt;
                    JudgeOf(stat, out jv, out jt);
                    if (jv < worst) { worst = jv; worstTag = jt; worstStat = stat; }
                }
                if (!any)
                {
                    cacheLine.Append("样本不足（近 60 分钟内没有足够的大请求，需 ≥5 条；有了会同时给出「最近 5 条 / 最近 10 条」两个窗口）");
                    lblCacheRate.ForeColor = Color.DimGray;
                    if (lblCacheAlertText != null) { lblCacheAlertText.Text = ""; }
                }
                else
                {
                    lblCacheRate.ForeColor = worst < 94 ? Color.Firebrick : DeepGreen;
                    if (lblCacheAlertText != null)
                    {
                        if (worst < 94)
                        {
                            string worstWho = worstStat == null ? "" : (worstStat.Label + (worstStat.TopModel.Length > 0 ? "（" + worstStat.TopModel + "）" : "") + " ");
                            lblCacheAlertText.Text = string.Format("⚠ 缓存命中率下降：{0}{1} {2:N1}%（低于 94% ＝ 持续下降；比基线猛降 ≥5 个点 ＝ 不稳定，可能直接掉到 0%）—— 额度加速消耗，模型表现也可能不稳定", worstWho, worstTag, worst);
                            lblCacheAlertText.ForeColor = Color.Firebrick;
                            lblCacheAlertText.Font = new Font("Microsoft YaHei UI", 11.5F, FontStyle.Bold);
                        }
                        else
                        {
                            lblCacheAlertText.Text = "正常（≥94%）";
                            lblCacheAlertText.ForeColor = DeepGreen;
                            lblCacheAlertText.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular);
                        }
                    }
                }
                lblCacheRate.Text = cacheLine.ToString();
            }

            mark("4 缓存命中率行");
            QuotaTokenInfo month = QuotaInfoOf(snap, 2);
            string[] marks = new string[] { "①", "②", "③" };
            for (int i = 0; i < 3; i++)
            {
                if (month == null || i >= month.Top.Count)
                {
                    lblTop3[i].Text = marks[i] + " --（本窗口没有 Go 套餐记录）";
                    lblTop3[i].ForeColor = Color.DimGray;
                    continue;
                }
                QuotaModelRow row = month.Top[i];
                double tokenShare = month.Tokens > 0 ? row.Tokens * 100.0 / month.Tokens : 0;
                string quotaText = row.MonthlyLimit > 0
                    ? string.Format("估算 ${0:N2} / 月额度 ${1:N0} = {2:N1}%", row.Cost, row.MonthlyLimit, row.Cost * 100.0 / row.MonthlyLimit)
                    : string.Format("估算 ${0:N2} / 月额度未知", row.Cost);
                lblTop3[i].Text = string.Format("{0} {1}　token {2}（占本窗口 {3:N1}%）　{4}",
                    marks[i], row.Model, Loader.TokenUnit(row.Tokens), tokenShare, quotaText);
                lblTop3[i].ForeColor = i == 0 ? DeepGreen : Color.FromArgb(17, 17, 17);
            }

            if (lblTop3Note != null)
            {
                string syncText = snap.GoModelsCount > 0 && snap.GoModelsAt > 0
                    ? "最近同步 " + DateTimeOffset.FromUnixTimeSeconds(snap.GoModelsAt).ToLocalTime().ToString("yyyy.MM.dd HH:mm:ss")
                        + "（" + snap.GoModelsCount.ToString(CultureInfo.InvariantCulture) + " 个模型）"
                    : "尚未同步成功（回退本地表）";
                lblTop3Note.Text = "口径：只统计 OpenCode Go 套餐流量（CC Switch 里名为 OpenCode Go 的提供商，加上 Codex 侧走 Go 的会话）。\n"
                    + "月额度 / 单价：按官方 /v1/models 的 go.monthly_usage 与 cost 自动同步（" + syncText + "），取不到时回退本地表；DeepSeek 已区分 Peak / Off-Peak。"
                    + (month != null && month.FromOfficial ? "\n本机没有 CC S 记录：本窗口 token / 前三模型来自官方用量导出 CSV（按 UTC 日汇总，近似值）。" : "");
            }

            RenderRequestEstimate(snap);
            mark("5 请求数估算");
            RenderConn(snap);
            mark("6 连通性表");
            RenderCallsTable(snap);
            mark("7 调用表");
            SyncDaysCombos((int)numDays.Value);
            UpdateHourlyView(snap);
            mark("8 按小时分布");

            string csvPath = snap.CsvPath.Length > 0 ? snap.CsvPath : Path.Combine(Loader.ToolsDir(), "history", "usage-log.csv");
            lblSrcCsv.Text = "留档文件：" + csvPath;
            if (snap.CsvError.Length > 0)
            {
                lblSrcCsvInfo.Text = "留档状态：写入失败 - " + snap.CsvError;
            }
            else if (snap.CsvRows > 0)
            {
                lblSrcCsvInfo.Text = string.Format("留档状态：本次已写入 {0} 行（额度 {1} 行 + 调用 {2} 行），本机时间 {3}", snap.CsvRows, snap.Quota.Count, snap.Calls.Count, snap.Stamp);
            }
            else
            {
                lblSrcCsvInfo.Text = "留档状态：本次未写入（未勾选“写入 CSV 留档”）。";
            }

            if (snap.Warnings.Count == 0)
            {
                lblQuotaWarn.Text = "";
                lblStatus.ForeColor = DeepGreen;
                lblStatus.Text = string.Format("完成：额度 {0} 项，调用 {1} 行；最近请求已刷新到 {2}。", snap.Quota.Count, snap.Calls.Count,
                    snap.Conn.Count > 0 ? snap.Conn[0].Stamp : "无记录");
            }
            else
            {
                lblQuotaWarn.Text = string.Join("\r\n", snap.Warnings.ToArray());
                lblStatus.ForeColor = Color.DarkGoldenrod;
                lblStatus.Text = string.Format("完成（有 {0} 条提示）：额度 {1} 项，调用 {2} 行；最近请求已刷新到 {3}。", snap.Warnings.Count, snap.Quota.Count, snap.Calls.Count,
                    snap.Conn.Count > 0 ? snap.Conn[0].Stamp : "无记录");
            }

            lastText = BuildPlainText(snap);
            mark("9 纯文本");
            lastSnap = snap;
            RenderCache();
            mark("10 缓存页");
            RenderWindow();
            mark("11 窗口余量页");
            RenderChart();
            mark("12 曲线页");
        }

        private void UpdateHourlyView(Snapshot snap)
        {
            if (txtHourly == null) { return; }
            var rows = new List<HourlyRow>();
            List<HourItem> source = snap.Hourly;
            string header = "读法：日期 小时（本机） | 次数条（青绿小柱 = 这一小时请求多少，共 24 格，越多柱越长）| 请求次数 | 合计 token（= 输入 + 输出 + 缓存读）| 按应用·模型明细（×次数）";
            if (source.Count == 0)
            {
                txtHourly.SetData("（该时间段没有调用记录）", rows);
                return;
            }
            var keys = new List<string>();
            var items = new Dictionary<string, List<HourItem>>();
            var totals = new Dictionary<string, int>();
            foreach (HourItem item in source)
            {
                if (!items.ContainsKey(item.Bucket))
                {
                    items[item.Bucket] = new List<HourItem>();
                    keys.Add(item.Bucket);
                }
                items[item.Bucket].Add(item);
            }
            keys.Sort(StringComparer.Ordinal);
            int max = 1;
            foreach (string key in keys)
            {
                int sum = 0;
                foreach (HourItem item in items[key]) { sum += item.Calls; }
                totals[key] = sum;
                if (sum > max) { max = sum; }
            }
            foreach (string key in keys)
            {
                int total = totals[key];
                int width = (int)Math.Round((double)total / max * 24.0);
                if (width < 1) { width = 1; }
                if (width > 24) { width = 24; }
                var list = new List<HourItem>(items[key]);
                list.Sort(delegate(HourItem a, HourItem b) { return b.Calls.CompareTo(a.Calls); });
                long inSum = 0, outSum = 0, crSum = 0;
                var parts = new List<string>();
                foreach (HourItem item in list)
                {
                    inSum += item.InTokens;
                    outSum += item.OutTokens;
                    crSum += item.CacheRead;
                    parts.Add(string.Format("{0} · {1} ×{2} 次", Loader.AppLabel(item.AppType), item.Model, item.Calls));
                }
                long grand = inSum + outSum + crSum;
                var row = new HourlyRow();
                row.TimeLabel = key + ":00";
                row.BarWidth = width;
                row.Rest = string.Format("{0,4} 次  合计 {1} token（输入 {2} + 输出 {3} + 缓存读 {4}）  {5}",
                    total, Loader.TokenText(grand), Loader.TokenText(inSum), Loader.TokenText(outSum), Loader.TokenText(crSum),
                    string.Join(" ； ", parts.ToArray()));
                rows.Add(row);
            }
            txtHourly.SetData(header, rows);
        }

        private string BuildHourlyText(Snapshot snap)
        {
            return BuildBucketText(snap.Hourly, "该时间段没有调用记录");
        }

        private string BuildBucketText(List<HourItem> source, string emptyText)
        {
            if (source.Count == 0) { return "（" + emptyText + "）"; }

            var keys = new List<string>();
            var items = new Dictionary<string, List<HourItem>>();
            var totals = new Dictionary<string, int>();
            foreach (HourItem item in source)
            {
                if (!items.ContainsKey(item.Bucket))
                {
                    items[item.Bucket] = new List<HourItem>();
                    keys.Add(item.Bucket);
                }
                items[item.Bucket].Add(item);
            }
            keys.Sort(StringComparer.Ordinal);

            int max = 1;
            foreach (string key in keys)
            {
                int sum = 0;
                foreach (HourItem item in items[key]) { sum += item.Calls; }
                totals[key] = sum;
                if (sum > max) { max = sum; }
            }

            var text = new StringBuilder();
            text.AppendLine("读法：小时 | 次数条（█ 越长 = 这一小时请求越多，最长 24 格）| 请求次数 | 合计 token（= 输入 + 输出 + 缓存读）| 按应用·模型明细（×次数）");
            text.AppendLine();
            foreach (string key in keys)
            {
                int total = totals[key];
                int width = (int)Math.Round((double)total / max * 24.0);
                if (width < 1) { width = 1; }
                if (width > 24) { width = 24; }

                var list = new List<HourItem>(items[key]);
                list.Sort(delegate(HourItem a, HourItem b) { return b.Calls.CompareTo(a.Calls); });

                long inSum = 0;
                long outSum = 0;
                long crSum = 0;
                var parts = new List<string>();
                foreach (HourItem item in list)
                {
                    inSum += item.InTokens;
                    outSum += item.OutTokens;
                    crSum += item.CacheRead;
                    parts.Add(string.Format("{0} · {1} ×{2} 次", Loader.AppLabel(item.AppType), item.Model, item.Calls));
                }
                long grand = inSum + outSum + crSum;
                text.AppendLine(string.Format("{0}:00  {1}  {2,4} 次  合计 {3} token（输入 {4} + 输出 {5} + 缓存读 {6}）  {7}",
                    key, new string('█', width).PadRight(24, ' '), total,
                    Loader.TokenText(grand), Loader.TokenText(inSum), Loader.TokenText(outSum), Loader.TokenText(crSum),
                    string.Join(" ； ", parts.ToArray())));
            }
            return text.ToString();
        }

        private string BuildPlainText(Snapshot snap)
        {
            var text = new StringBuilder();
            text.AppendLine("OpenCode Go 额度查询结果（本机时间 " + snap.Stamp + "）");
            text.AppendLine("程序来源：" + Application.ExecutablePath);
            text.AppendLine("最近更新：" + File.GetLastWriteTime(Application.ExecutablePath).ToString("yyyy.MM.dd HH:mm:ss"));
            text.AppendLine("查询密钥：" + snap.KeyMasked);
            text.AppendLine();
            text.AppendLine("[额度]");
            foreach (QuotaPeriod item in snap.Quota)
            {
                text.AppendLine(string.Format("  {0}：已用 {1:N1}%，剩余 {2:N1}%，状态 {3}，重置 {4}", item.Label, item.Percent, 100 - item.Percent, item.Status, item.ResetText));
            }
            text.AppendLine();
            text.AppendLine("[实际调用]");
            text.AppendLine("  应用\t请求模型\t实际模型\t次数\t成功/失败\ttoken(入/出)\t最近(本机)\t符合预期");
            foreach (CallRow row in snap.Calls)
            {
                text.AppendLine(string.Format("  {0}\t{1}\t{2}\t{3}\t{4}/{5}\t{6}/{7}\t{8}\t{9}",
                    row.AppLabel, row.RequestModel, row.ActualModel, row.Count, row.Ok, row.Fail,
                    Loader.TokenText(row.InTokens), Loader.TokenText(row.OutTokens), row.Last, row.Match));
            }
            text.AppendLine();
            text.AppendLine("[按小时分布]");
            text.AppendLine(BuildHourlyText(snap));
            return text.ToString();
        }
    }
}