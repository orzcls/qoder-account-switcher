// Qoder 桌面版切号工具：只替换两个身份文件，会话/项目/skills/插件/MCP/偏好/设备标识一律不动。
// 编译：build.cmd（/define:CN 生成国内版，否则国际版）
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
#if CN
[assembly: System.Reflection.AssemblyTitle("Qoder CN 切号工具")]
#else
[assembly: System.Reflection.AssemblyTitle("Qoder 切号工具")]
#endif

class Meta
{
    public string account { get; set; }
    public List<string> hashes { get; set; }
    public string savedAt { get; set; }
    public string keyId { get; set; }
}

class SwitchState
{
    public string active { get; set; }
    public string exe { get; set; }
}

class Profile
{
    public string Name;
    public Meta Meta;
}

class AppStatus
{
    public bool LoggedIn;
    public string Name;
}

class UserError : Exception
{
    public UserError(string m) : base(m) { }
}

static class Program
{
#if CN
    const string Key = "cn", Title = "Qoder CN", ProcName = "Qoder CN", ExeName = "Qoder CN.exe";
    const string RoamDirName = "com.qodercn.app.stable", HomeDirName = ".qoder-cn";
    static readonly Regex UninstallName = new Regex(@"^Qoder CN \d");
#else
    const string Key = "intl", Title = "Qoder", ProcName = "Qoder", ExeName = "Qoder.exe";
    const string RoamDirName = "com.qoder.app.stable", HomeDirName = ".qoder";
    static readonly Regex UninstallName = new Regex(@"^Qoder \d");
#endif
    // 登录前后 diff 实测：只有这两个文件随账号变化；内容由 Local State 中的 DPAPI 密钥加密
    static readonly string[] IdentityFiles = { "auth.v1.dat", "auth-profile-overlays.v1.dat" };
    const string StashName = "_切换前";

    static readonly string Roam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), RoamDirName);
    static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), HomeDirName);
    static readonly string ToolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "qoder-switch");
    static readonly string Store = Path.Combine(ToolDir, "profiles", Key);
    static readonly string StateFile = Path.Combine(ToolDir, Key + ".state.json");
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    static bool DryRun;

    static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        var flags = new HashSet<string>(args.Where(a => a.StartsWith("--")).Select(a => a.ToLowerInvariant()));
        var pos = args.Where(a => !a.StartsWith("--")).ToList();
        DryRun = flags.Contains("--dry-run");
        try
        {
            if (pos.Count == 0) { Interactive(); return 0; }
            string cmd = pos[0].ToLowerInvariant();
            string name = pos.Count > 1 ? pos[1] : null;
            switch (cmd)
            {
                case "status": PrintStatus(); break;
                case "list": PrintList(); break;
                case "save": EnsureClosed(flags.Contains("--close"), false); Save(Require(name), flags.Contains("--force"), false); break;
                case "use": Use(Require(name), flags.Contains("--close"), flags.Contains("--launch"), false); break;
                case "remove": Remove(Require(name)); break;
                default: PrintHelp(); return 2;
            }
            return 0;
        }
        catch (UserError e) { Console.Error.WriteLine("✗ " + e.Message); return 1; }
    }

    static string Require(string name)
    {
        if (name == null) throw new UserError("缺少存档名称。");
        return name;
    }

    static void PrintHelp()
    {
        string exe = Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName);
        Console.WriteLine(Title + " 切号工具（直接双击进入菜单）");
        Console.WriteLine("  " + exe + " status");
        Console.WriteLine("  " + exe + " list");
        Console.WriteLine("  " + exe + " save <名称> [--force] [--close]");
        Console.WriteLine("  " + exe + " use <名称> [--launch] [--close] [--dry-run]");
        Console.WriteLine("  " + exe + " remove <名称>");
        Console.WriteLine("--close：" + Title + " 运行中时先请求关闭，10 秒未退出则强制结束");
    }

    // ---------- 基础读取 ----------

    static string Sha(string path)
    {
        using (var s = SHA256.Create())
        using (var f = File.OpenRead(path))
            return BitConverter.ToString(s.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
    }

    static List<string> CurrentHashes()
    {
        return IdentityFiles.Select(f => { string p = Path.Combine(Roam, f); return File.Exists(p) ? Sha(p) : null; }).ToList();
    }

    static bool Complete(List<string> h) { return h != null && h.Count == IdentityFiles.Length && h.All(x => x != null); }

    static bool Same(List<string> a, List<string> b)
    {
        return a != null && b != null && a.Count == b.Count && a.Zip(b, (x, y) => x == y).All(t => t);
    }

    static string KeyId()
    {
        try
        {
            var j = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(Roam, "Local State")));
            var oc = j["os_crypt"] as Dictionary<string, object>;
            string k = oc["encrypted_key"] as string;
            if (string.IsNullOrEmpty(k)) return null;
            using (var s = SHA256.Create())
                return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(k))).Replace("-", "").Substring(0, 16).ToLowerInvariant();
        }
        catch { return null; }
    }

    static AppStatus ReadAppStatus()
    {
        var r = new AppStatus();
        try
        {
            var j = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(Home, ".qoder-app-status.json")));
            object v;
            r.LoggedIn = j.TryGetValue("logged_in", out v) && v is bool && (bool)v;
            r.Name = j.TryGetValue("name", out v) ? v as string : null;
        }
        catch { }
        return r;
    }

    static SwitchState ReadState()
    {
        try { return Json.Deserialize<SwitchState>(File.ReadAllText(StateFile)) ?? new SwitchState(); }
        catch { return new SwitchState(); }
    }

    static void WriteState(SwitchState s)
    {
        if (DryRun) return;
        Directory.CreateDirectory(ToolDir);
        File.WriteAllText(StateFile, Json.Serialize(s), new UTF8Encoding(false));
    }

    static List<Profile> Profiles()
    {
        var list = new List<Profile>();
        if (!Directory.Exists(Store)) return list;
        foreach (var d in Directory.GetDirectories(Store).OrderBy(x => x, StringComparer.CurrentCulture))
        {
            string mp = Path.Combine(d, "meta.json");
            if (!File.Exists(mp)) continue;
            try { list.Add(new Profile { Name = Path.GetFileName(d), Meta = Json.Deserialize<Meta>(File.ReadAllText(mp)) }); }
            catch { }
        }
        return list;
    }

    static Profile FindExact(List<string> cur)
    {
        if (!Complete(cur)) return null;
        var p = Profiles().FirstOrDefault(x => Same(x.Meta.hashes, cur));
        // 与当前文件逐字节一致，说明该存档必然由本机密钥加密，顺手补记旧版存档缺失的密钥指纹
        if (p != null && p.Meta.keyId == null && !DryRun)
        {
            string k = KeyId();
            if (k != null) { p.Meta.keyId = k; WriteMeta(p.Name, p.Meta); }
        }
        return p;
    }

    static void ValidateName(string n)
    {
        if (string.IsNullOrWhiteSpace(n) || !Regex.IsMatch(n, @"^[\w@.\-]+$"))
            throw new UserError("名称只能包含字母、数字、中文和 _ @ . -");
    }

    static string Sanitize(string n)
    {
        if (string.IsNullOrWhiteSpace(n)) return "account";
        string s = Regex.Replace(n.Trim(), @"[^\w@.\-]", "_");
        return s.Length > 40 ? s.Substring(0, 40) : s;
    }

    // ---------- 进程与安装位置 ----------

    static List<Process> Running()
    {
        int sid = Process.GetCurrentProcess().SessionId;
        return Process.GetProcessesByName(ProcName).Where(p => { try { return p.SessionId == sid; } catch { return false; } }).ToList();
    }

    static bool LooksInstalled(string exe)
    {
        return !string.IsNullOrEmpty(exe) && File.Exists(exe)
            && File.Exists(Path.Combine(Path.GetDirectoryName(exe), "resources", "app.asar"));
    }

    static void RememberExe()
    {
        foreach (var p in Running())
        {
            try
            {
                string f = p.MainModule.FileName;
                if (!LooksInstalled(f)) continue;
                var st = ReadState();
                if (!string.Equals(st.exe, f, StringComparison.OrdinalIgnoreCase)) { st.exe = f; WriteState(st); }
                return;
            }
            catch { }
        }
    }

    static string FindExe()
    {
        var st = ReadState();
        if (LooksInstalled(st.exe)) return st.exe;
        var hives = new[] {
            new { Hive = RegistryHive.LocalMachine, View = RegistryView.Registry64 },
            new { Hive = RegistryHive.LocalMachine, View = RegistryView.Registry32 },
            new { Hive = RegistryHive.CurrentUser, View = RegistryView.Default },
        };
        foreach (var h in hives)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(h.Hive, h.View))
                using (var u = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (u == null) continue;
                    foreach (var sub in u.GetSubKeyNames())
                    {
                        using (var k = u.OpenSubKey(sub))
                        {
                            string dn = k == null ? null : k.GetValue("DisplayName") as string;
                            if (dn == null || !UninstallName.IsMatch(dn)) continue;
                            foreach (var dir in new[] { k.GetValue("InstallLocation") as string, DirOf(k.GetValue("UninstallString") as string), DirOf(k.GetValue("DisplayIcon") as string) })
                            {
                                if (string.IsNullOrEmpty(dir)) continue;
                                string exe = Path.Combine(dir, ExeName);
                                if (LooksInstalled(exe)) return exe;
                            }
                        }
                    }
                }
            }
            catch { }
        }
        foreach (var root in new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            if (string.IsNullOrEmpty(root)) continue;
            string exe = Path.Combine(root, Title, ExeName);
            if (LooksInstalled(exe)) return exe;
        }
        return null;
    }

    static string DirOf(string cmdLine)
    {
        if (string.IsNullOrEmpty(cmdLine)) return null;
        var m = Regex.Match(cmdLine, "^\\s*\"([^\"]+)\"");
        string path = m.Success ? m.Groups[1].Value : cmdLine.Split(',')[0].Trim();
        try { return Path.GetDirectoryName(path); } catch { return null; }
    }

    static void EnsureClosed(bool allowClose, bool interactive)
    {
        RememberExe();
        if (Running().Count == 0) return;
        if (!allowClose && interactive)
            allowClose = Ask(Title + " 正在运行，需要先退出。现在关闭它吗？", false);
        if (!allowClose)
            throw new UserError(Title + " 正在运行。请先完全退出（含托盘图标），或加 --close。");
        Console.WriteLine("正在请求 " + Title + " 退出…");
        foreach (var p in Running()) { try { p.CloseMainWindow(); } catch { } }
        if (WaitExit(10)) return;
        if (interactive && !Ask(Title + " 未退出（可能最小化到托盘）。强制结束吗？", false))
            throw new UserError("已取消。请手动退出 " + Title + " 后重试。");
        foreach (var p in Running()) { try { p.Kill(); } catch { } }
        if (!WaitExit(10)) throw new UserError("无法结束 " + Title + "，请手动退出后重试。");
    }

    static bool WaitExit(int seconds)
    {
        for (int i = 0; i < seconds * 4; i++)
        {
            if (Running().Count == 0) { Thread.Sleep(800); return true; }
            Thread.Sleep(250);
        }
        return false;
    }

    static IEnumerable<string> LaunchTargets()
    {
        string launcher = Title + " Launcher";
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Title, launcher, launcher + ".exe");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Title, launcher, launcher + ".exe");
        yield return FindExe();
    }

    static void Launch()
    {
        string target = LaunchTargets().FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));
        if (target == null) { Console.WriteLine("未找到 " + Title + " 的安装位置，请手动启动。"); return; }
        // Electron 默认附着到父进程控制台：直接由本工具启动会刷日志，且关闭窗口会连带结束应用。
        // 交给 explorer 启动，与开始菜单点击一致，环境也是干净的用户环境。
        try
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, "\"" + target + "\"") { UseShellExecute = false });
        }
        catch
        {
            var psi = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target) };
            psi.EnvironmentVariables["ELECTRON_NO_ATTACH_CONSOLE"] = "1";
            Process.Start(psi);
        }
        for (int i = 0; i < 60; i++)
        {
            if (Running().Count > 0) { Console.WriteLine("已启动 " + Title + "，可以关闭本窗口。"); return; }
            Thread.Sleep(500);
        }
        Console.WriteLine("已发出启动请求，30 秒内未检测到 " + Title + " 进程，请手动确认。");
    }

    // ---------- 存档操作 ----------

    static void WriteMeta(string name, Meta m)
    {
        File.WriteAllText(Path.Combine(Store, name, "meta.json"), Json.Serialize(m), new UTF8Encoding(false));
    }

    static Meta SaveFiles(string name, string account)
    {
        var missing = IdentityFiles.Where(f => !File.Exists(Path.Combine(Roam, f))).ToList();
        if (missing.Count > 0) throw new UserError("缺少身份文件 " + string.Join(", ", missing) + "，当前可能未登录。");
        var meta = new Meta { account = account ?? "(未知)", hashes = CurrentHashes(), savedAt = DateTime.UtcNow.ToString("o"), keyId = KeyId() };
        if (DryRun) return meta;
        string dir = Path.Combine(Store, name);
        Directory.CreateDirectory(dir);
        foreach (var f in IdentityFiles) File.Copy(Path.Combine(Roam, f), Path.Combine(dir, f), true);
        WriteMeta(name, meta);
        return meta;
    }

    // 应用运行期间会刷新 auth.v1.dat；切走前把当前账号的最新文件写回它自己的存档，避免旧令牌失效
    static string SyncBack()
    {
        var cur = CurrentHashes();
        if (!Complete(cur) || FindExact(cur) != null) return null;
        var st = ReadAppStatus();
        if (!st.LoggedIn || string.IsNullOrEmpty(st.Name)) return null;
        string key = KeyId();
        var cands = Profiles().Where(p => p.Meta.account == st.Name && (p.Meta.keyId == null || p.Meta.keyId == key)).ToList();
        if (cands.Count == 0) return null;
        foreach (var p in cands) SaveFiles(p.Name, st.Name);
        return string.Join("、", cands.Select(p => p.Name));
    }

    static Profile SameAccount(string account, string except)
    {
        if (string.IsNullOrEmpty(account)) return null;
        return Profiles().FirstOrDefault(p => p.Name != except && p.Name != StashName && p.Meta.account == account);
    }

    static void Save(string name, bool force, bool interactive)
    {
        ValidateName(name);
        var cur = CurrentHashes();
        var dup = FindExact(cur);
        if (dup != null && dup.Name != name && !force)
            throw new UserError("当前账号已保存为「" + dup.Name + "」。");
        var same = SameAccount(ReadAppStatus().Name, name);
        if (same != null && !force)
        {
            if (!interactive) throw new UserError("该账号已有存档「" + same.Name + "」，更新它请用 save " + same.Name + " --force。");
            if (Ask("该账号已有存档「" + same.Name + "」，改为更新它吗？", true)) { name = same.Name; force = true; }
        }
        bool exists = Directory.Exists(Path.Combine(Store, name));
        if (exists && (dup == null || dup.Name != name) && !force)
        {
            if (!interactive || !Ask("存档「" + name + "」已存在，覆盖吗？", false))
                throw new UserError("存档「" + name + "」已存在，覆盖请加 --force。");
        }
        string account = ReadAppStatus().Name;
        SaveFiles(name, account);
        var s = ReadState(); s.active = name; WriteState(s);
        Console.WriteLine((DryRun ? "[dry-run] " : "✓ ") + "已保存「" + name + "」（" + (account ?? "未知") + "）");
    }

    static void Use(string name, bool allowClose, bool launch, bool interactive)
    {
        ValidateName(name);
        var target = Profiles().FirstOrDefault(p => p.Name == name);
        if (target == null) throw new UserError("没有存档「" + name + "」。");
        string key = KeyId();
        if (target.Meta.keyId != null && key != null && target.Meta.keyId != key)
            throw new UserError("存档「" + name + "」来自其他设备，或本机 " + Title + " 重装过，无法在本机使用。请在本机登录该账号后重新保存。");
        if (key == null)
            Console.WriteLine("! 未找到本机 " + Title + " 的 Local State，请确认至少启动并登录过一次。");
        string pre = DryRun ? "[dry-run] " : "";
        if (!DryRun) EnsureClosed(allowClose, interactive);

        string synced = SyncBack();
        if (synced != null) Console.WriteLine(pre + "已把当前登录状态同步回存档「" + synced + "」");

        var cur = CurrentHashes();
        var exact = FindExact(cur);
        if (exact != null && exact.Name == name) { Console.WriteLine("当前已是「" + name + "」，无需切换。"); if (launch && !DryRun) Launch(); return; }
        if (exact == null && synced == null && Complete(cur))
        {
            Console.WriteLine(pre + "当前账号未保存，先暂存到「" + StashName + "」（单槽位，每次覆盖）");
            SaveFiles(StashName, ReadAppStatus().Name);
        }
        Console.WriteLine(pre + "切换到「" + name + "」（" + target.Meta.account + "），只替换：");
        foreach (var f in IdentityFiles) Console.WriteLine("    " + Path.Combine(Roam, f));
        if (DryRun) return;

        Directory.CreateDirectory(Roam);
        foreach (var f in IdentityFiles)
        {
            string src = Path.Combine(Store, name, f), dst = Path.Combine(Roam, f), tmp = dst + ".qswitch-tmp";
            File.Copy(src, tmp, true);
            if (File.Exists(dst)) File.Replace(tmp, dst, null); else File.Move(tmp, dst);
        }
        if (!Same(CurrentHashes(), target.Meta.hashes)) throw new UserError("写入后校验不一致，请检查 " + Roam);
        var s = ReadState(); s.active = name; WriteState(s);
        Console.WriteLine("✓ 已切换并校验。会话、项目、本地自动化、skills、插件、MCP、偏好均未改动。");
        Console.WriteLine("  云端自动化存在各账号的服务器上，只在创建它的账号下可见。");
        if (launch) Launch();
    }

    static void Remove(string name)
    {
        ValidateName(name);
        string dir = Path.Combine(Store, name);
        if (!Directory.Exists(dir)) throw new UserError("没有存档「" + name + "」。");
        if (DryRun) { Console.WriteLine("[dry-run] 将删除存档「" + name + "」"); return; }
        Directory.Delete(dir, true);
        Console.WriteLine("✓ 已删除存档「" + name + "」");
    }

    // ---------- 输出 ----------

    static void PrintStatus()
    {
        RememberExe();
        var st = ReadAppStatus();
        var exact = FindExact(CurrentHashes());
        Console.WriteLine("产品：" + Title + (Running().Count > 0 ? "（运行中）" : "（未运行）"));
        Console.WriteLine("安装位置：" + (FindExe() ?? "未找到"));
        Console.WriteLine("最后登录：" + (st.LoggedIn ? st.Name : "(未登录)"));
        Console.WriteLine("当前对应存档：" + (exact != null ? exact.Name : "（未保存）"));
        Console.WriteLine("存档目录：" + Store);
    }

    static void PrintList()
    {
        var ps = Profiles();
        var exact = FindExact(CurrentHashes());
        string key = KeyId();
        if (ps.Count == 0) { Console.WriteLine("（暂无存档）"); return; }
        for (int i = 0; i < ps.Count; i++)
        {
            var p = ps[i];
            string mark = exact != null && exact.Name == p.Name ? "*" : " ";
            string warn = p.Meta.keyId != null && key != null && p.Meta.keyId != key ? "  [非本机存档，不可用]" : "";
            string at = p.Meta.savedAt;
            DateTime t; if (DateTime.TryParse(at, null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) at = t.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            Console.WriteLine(string.Format(" {0} {1,2}) {2,-18} {3,-22} {4}{5}", mark, i + 1, p.Name, p.Meta.account, at, warn));
        }
    }

    static bool Ask(string q, bool def)
    {
        Console.Write(q + (def ? " [Y/n] " : " [y/N] "));
        string a = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
        return a.Length == 0 ? def : a == "y" || a == "yes" || a == "是";
    }

    static void Interactive()
    {
        while (true)
        {
            Console.WriteLine();
            Console.WriteLine("==== " + Title + " 切号工具 ====");
            PrintStatus();
            Console.WriteLine("---- 存档（* 为当前）----");
            PrintList();
            Console.WriteLine("----");
            Console.WriteLine("输入序号切换 | s 保存当前账号 | d 删除存档 | q 退出");
            Console.Write("> ");
            string c = Console.ReadLine();
            if (c == null) return;
            c = c.Trim();
            try
            {
                if (c == "q" || c == "Q") return;
                var ps = Profiles();
                int idx;
                if (int.TryParse(c, out idx))
                {
                    if (idx < 1 || idx > ps.Count) throw new UserError("没有这个序号。");
                    bool launch = Ask("切换后启动 " + Title + "？", true);
                    Use(ps[idx - 1].Name, false, launch, true);
                }
                else if (c == "s" || c == "S")
                {
                    EnsureClosed(false, true);
                    var existing = SameAccount(ReadAppStatus().Name, null);
                    string def = existing != null ? existing.Name : Sanitize(ReadAppStatus().Name);
                    Console.Write("存档名称（回车使用「" + def + "」）：");
                    string n = (Console.ReadLine() ?? "").Trim();
                    Save(n.Length == 0 ? def : n, false, true);
                }
                else if (c == "d" || c == "D")
                {
                    Console.Write("要删除的序号：");
                    string s = (Console.ReadLine() ?? "").Trim();
                    if (!int.TryParse(s, out idx) || idx < 1 || idx > ps.Count) throw new UserError("没有这个序号。");
                    if (Ask("确认删除存档「" + ps[idx - 1].Name + "」？", false)) Remove(ps[idx - 1].Name);
                }
                else if (c.Length > 0) Console.WriteLine("无效输入。");
            }
            catch (UserError e) { Console.WriteLine("✗ " + e.Message); }
            catch (Exception e) { Console.WriteLine("✗ 出错：" + e.Message); }
        }
    }
}
