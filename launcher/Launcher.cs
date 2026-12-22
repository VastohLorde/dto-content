// Distrust Online launcher (12-18: the 12-17 content installer grew into a launcher). Open source, MIT licence.
// What it does, and all it does:
//   * downloads the server's content packs from GitHub and unpacks them into <garrysmod>\addons\dto_<id>\
//   * checks for pack updates and for a new version of itself (launcher.json in the dto-content repo)
//   * starts the game THROUGH STEAM (steam://connect/<server>): Steam checks ownership and starts Garry's Mod as usual.
// It never touches game files outside garrysmod\addons, never injects into or patches the game, ships no game files,
// and asks for no Steam login. Unofficial: not made by, affiliated with or endorsed by Facepunch Studios or Valve.
// (12-17 history: rewrite of the old .bat + PowerShell installer, which antivirus kept flagging.)
// Downloads the server's content packs from GitHub and UNPACKS each one into <garrysmod>\addons\dto_<id>\ :
// Garry's Mod does not load a loose .gma dropped into addons\, it only loads folders (and Workshop subscriptions).
// Every 32 MB piece is checked against the manifest while it downloads; downloads resume where they stopped.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Distrust Online launcher")]
[assembly: System.Reflection.AssemblyDescription("Unofficial community launcher: installs the Distrust Online content packs and joins the server through Steam")]
[assembly: System.Reflection.AssemblyProduct("DTO-Launcher")]
[assembly: System.Reflection.AssemblyCompany("Distrust Online community")]
[assembly: System.Reflection.AssemblyCopyright("MIT licence - https://github.com/VastohLorde/dto-content")]
[assembly: System.Reflection.AssemblyVersion("3.3.3.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.3.3.0")]

namespace DtoInstaller
{
    class Pack
    {
        public string Id, Ws, Title, File, Url, Sha256;
        public long Size, Chunk;
        public double Order;
        public List<string> Chunks = new List<string>();
        public List<string> Mirrors = new List<string>();
        public List<string> Probes = new List<string>();
        public Dictionary<string, long> ProbeSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public bool Orphan; // a dto_ folder of a pack the server no longer uses
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; // TLS 1.2 / 1.3
            ServicePointManager.DefaultConnectionLimit = 16;
            Core.AvoidBrokenIPv6();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    class ServerEntry
    {
        public string Id, Name, NameZh, Addr, Count;
        public override string ToString()
        {
            var n = L.Zh && !string.IsNullOrEmpty(NameZh) ? NameZh : Name;
            return Count == null ? n : n + "   (" + Count + ")";
        }
    }

    class LauncherInfo
    {
        public Version Version;
        public string Url, Sha256, Notes, StatusUrl, Page;
        public long Size;
        public List<ServerEntry> Servers = new List<ServerEntry>();
    }

    // 12-18 owner: English / 中文 toggle. Strings are written in English in the code; T() swaps in the Chinese text.
    // Status strings stay English inside (they are compared), only the shown text is translated.
    static class L
    {
        public static bool Zh;
        public static string T(string en) { string z; return Zh && ZH.TryGetValue(en, out z) ? z : en; }
        static readonly Dictionary<string, string> ZH = new Dictionary<string, string>
        {
            { "Distrust Online launcher", "Distrust Online 启动器" },
            { "PLAY", "开始游戏" },
            { "Content packs: downloaded into Garry's Mod so you do not need the Steam Workshop. Packs you already get from the Workshop are skipped.\nDownloaded a .gma by hand? Drop it on this window (or press \"Import .gma...\"): a loose .gma in addons is not loaded by the game.",
              "内容包：直接下载到 Garry's Mod，无需 Steam 创意工坊。已通过创意工坊订阅的内容包会自动跳过。\n手动下载了 .gma 文件？把它拖到这个窗口（或点击“导入 .gma...”）：直接放进 addons 文件夹的 .gma 游戏不会加载。" },
            { "Pack", "内容包" }, { "Size", "大小" }, { "Status", "状态" },
            { "Install / update all", "全部安装 / 更新" }, { "Install selected", "安装所选" }, { "Remove selected", "删除所选" },
            { "Import .gma...", "导入 .gma..." }, { "Check for updates", "检查更新" }, { "Open addons folder", "打开 addons 文件夹" },
            { "Game folder...", "游戏文件夹..." }, { "Stop", "停止" },
            { "Unofficial community launcher, not affiliated with Facepunch Studios or Valve. Starts the game through Steam, only writes to garrysmod\\addons. Source (MIT):",
              "非官方社区启动器，与 Facepunch Studios 和 Valve 无关。通过 Steam 启动游戏，只写入 garrysmod\\addons。源代码（MIT）：" },
            { "Stopping... (what is downloaded is kept, it continues next time)", "正在停止...（已下载的部分会保留，下次继续）" },
            { "A download is running. Stop it and close? It continues next time.", "正在下载。要停止并关闭吗？下次会继续下载。" },
            { "Close", "关闭" },
            { "Garry's Mod was not found automatically.\nPick its \"garrysmod\" folder now?\n(...\\steamapps\\common\\GarrysMod\\garrysmod)", "没有自动找到 Garry's Mod。\n现在手动选择它的 \"garrysmod\" 文件夹吗？\n(...\\steamapps\\common\\GarrysMod\\garrysmod)" },
            { "Find Garry's Mod", "查找 Garry's Mod" },
            { "Installed", "已安装" }, { "Update available", "有更新" }, { "From Workshop", "来自创意工坊" },
            { "Not loaded (loose .gma)", "未加载（散装 .gma）" }, { "Not installed (imported .gma)", "未安装（已导入 .gma）" }, { "Not installed", "未安装" },
            { "Garry's Mod was not found. Press \"Game folder...\" and pick the garrysmod folder (...\\steamapps\\common\\GarrysMod\\garrysmod).", "没有找到 Garry's Mod。请点击“游戏文件夹...”并选择 garrysmod 文件夹 (...\\steamapps\\common\\GarrysMod\\garrysmod)。" },
            { "Loading the pack list ...", "正在加载内容包列表..." },
            { "Could not load the pack list: {0}\nCheck your internet connection and press Refresh.", "无法加载内容包列表：{0}\n请检查网络连接，然后点击“检查更新”。" },
            { "Install / update {0}", "安装 / 更新 {0} 个" }, { "Everything up to date", "全部已是最新" },
            { "Game folder: {0}\n{1} packs: everything is installed and up to date.", "游戏文件夹：{0}\n共 {1} 个内容包：全部已安装且为最新。" },
            { "Game folder: {0}\n{1} packs: {2} to install{3}, {4}.", "游戏文件夹：{0}\n共 {1} 个内容包：需要安装 {2} 个{3}，共 {4}。" },
            { " ({0} updated)", "（其中 {0} 个有更新）" },
            { "Pick the \"garrysmod\" folder (...\\steamapps\\common\\GarrysMod\\garrysmod)", "选择 \"garrysmod\" 文件夹 (...\\steamapps\\common\\GarrysMod\\garrysmod)" },
            { "That is not the garrysmod folder.", "这不是 garrysmod 文件夹。" },
            { "Everything is installed and up to date (or comes from the Workshop).", "全部已安装且为最新（或来自创意工坊）。" },
            { "Download {0} pack(s), {1} in total?", "下载 {0} 个内容包，共 {1}？" }, { "Install everything missing", "安装全部缺少的内容" },
            { "Remove {0} pack(s) from Garry's Mod?", "从 Garry's Mod 删除 {0} 个内容包？" }, { "Remove", "删除" },
            { "Removed {0} pack(s).", "已删除 {0} 个内容包。" }, { "Could not remove: {0}", "无法删除：{0}" }, { "\nClose Garry's Mod first.", "\n请先关闭 Garry's Mod。" },
            { "Garry's Mod is running. New packs load the next time it starts, and updating a pack it has open can fail.\nContinue anyway?", "Garry's Mod 正在运行。新内容包会在下次启动时加载，更新正在使用的内容包可能会失败。\n仍然继续吗？" },
            { "Garry's Mod is running", "Garry's Mod 正在运行" },
            { "Not enough free disk space: each pack needs about twice its size while it installs ({0} free needed).", "磁盘空间不足：安装时每个内容包大约需要两倍大小的空间（需要 {0} 可用空间）。" },
            { "Downloading", "正在下载" }, { "Checking", "正在校验" }, { "Unpacking", "正在解压" },
            { "no permission to write to the game folder (run the launcher as administrator)", "没有写入游戏文件夹的权限（请以管理员身份运行启动器）" },
            { "Stopped. Press Install again to continue where it stopped.", "已停止。再次点击安装即可从中断处继续。" },
            { "Some packs failed:\n{0}", "部分内容包失败：\n{0}" },
            { "Done.", "完成。" }, { " Press PLAY (restart Garry's Mod first if it is open).", " 点击“开始游戏”（如果 Garry's Mod 已打开，请先重启）。" },
            { "all", "全部" },
            { "Launcher {0} is available (you have {1}){2}  -  click to update", "启动器 {0} 已发布（你的版本 {1}）{2}  -  点击更新" },
            { "A new version of the launcher is available ({0}).\n{1}\n\nUpdate now?", "启动器有新版本（{0}）。\n{1}\n\n现在更新吗？" },
            { "Launcher update", "启动器更新" },
            { "no permission to replace the launcher here (move it out of Program Files, or download it again)", "没有权限替换此处的启动器（请把它移出 Program Files，或重新下载）" },
            { "the downloaded launcher is damaged", "下载的启动器已损坏" },
            { "Launcher update failed: {0}", "启动器更新失败：{0}" },
            { "The launcher could not update itself:\n{0}\n\nOpen the download page?", "启动器无法自动更新：\n{0}\n\n打开下载页面吗？" },
            { "The server list could not be loaded yet. Press \"Check for updates\" and try again.", "服务器列表还没有加载。请点击“检查更新”后再试。" },
            { "Garry's Mod is already running: Steam asks it to join {0}.", "Garry's Mod 已在运行：Steam 会让它加入 {0}。" },
            { "Starting Garry's Mod through Steam and joining {0} ...", "正在通过 Steam 启动 Garry's Mod 并加入 {0}..." },
            { "{0} content pack(s) are missing or out of date ({1}).\nWithout them some things show as errors or missing textures.\n\nYes = install them first, then play\nNo = play now",
              "有 {0} 个内容包缺失或需要更新（{1}）。\n缺少它们时，部分内容会显示为错误或缺失材质。\n\n是 = 先安装再开始游戏\n否 = 直接开始游戏" },
            { "Play", "开始游戏" },
            { "Garry's Mod addon (*.gma)|*.gma", "Garry's Mod 插件 (*.gma)|*.gma" }, { "Pick the .gma files you downloaded", "选择你下载的 .gma 文件" },
            { "Not one of the server's packs (skipped):\n{0}", "不是服务器的内容包（已跳过）：\n{0}" }, { "Import .gma", "导入 .gma" },
            { "the download is damaged, try again", "下载的文件已损坏，请重试" },
            { "{0}/{1} players", "{0}/{1} 名玩家" }, { "offline", "离线" },
            { "install {0}", "安装 {0} 个" }, { "update {0}", "更新 {0} 个" }, { "repair {0}", "修复 {0} 个" },
            { "Game folder: {0}", "游戏文件夹：{0}" }, { "All {0} packs are installed and up to date.", "全部 {0} 个内容包都已安装且为最新。" },
            { " and {0} more", " 等另外 {0} 个" }, { "{0} of {1} packs need attention: {2}.", "{1} 个内容包中有 {0} 个需要处理：{2}。" },
            { "{0} still downloading in Steam.", "{0} 个正在由 Steam 下载。" }, { "{0} old pack(s) can be removed.", "{0} 个旧内容包可以删除。" },
            { "Download {0} in total?", "共下载 {0}？" }, { "Checking...", "检查中..." },
            { "Damaged (files missing)", "已损坏（缺少文件）" }, { "Workshop (Steam is still downloading)", "创意工坊（Steam 仍在下载）" },
            { "Downloaded in game", "已在游戏内下载" }, { "Update available (in-game copy is old)", "有更新（游戏内下载的版本较旧）" },
            { "Already there (another addon)", "已存在（其他插件中）" }, { "Not used by the server any more", "服务器已不再使用" },
            { "{0} other addon(s) found ({1}).\nAddons not made for Distrust Online can conflict with it: pink/black squares, missing HUD, errors. Click to see them.",
              "发现 {0} 个其他插件（{1}）。\n不是为 Distrust Online 制作的插件可能与其冲突：粉黑方块、HUD 缺失、报错。点击查看。" },
            { "{0} from the Workshop", "{0} 个来自创意工坊" }, { "{0} in the addons folder", "{0} 个在 addons 文件夹中" },
            { "Other addons", "其他插件" },
            { "These addons are not part of Distrust Online. They load on every server you join and can conflict with Distrust Online content (pink/black squares, missing HUD, Lua errors).\nIf something looks wrong in game, unsubscribe from them / move them out of the addons folder first.",
              "这些插件不属于 Distrust Online。它们会在你加入的每个服务器上加载，可能与 Distrust Online 的内容冲突（粉黑方块、HUD 缺失、Lua 报错）。\n如果游戏中显示异常，请先取消订阅它们 / 把它们移出 addons 文件夹。" },
            { "Workshop", "创意工坊" }, { "addons folder", "addons 文件夹" }, { "Name", "名称" }, { "Where", "位置" },
            { "Open Workshop subscriptions", "打开创意工坊订阅" },
            { "{0} other addon(s) found ({1}), {2} of them replace Distrust Online files.\nThese cause pink/black squares, missing HUD and errors. Click to see them, then remove or unsubscribe.",
              "发现 {0} 个其他插件（{1}），其中 {2} 个替换了 Distrust Online 的文件。\n这会导致粉黑方块、HUD 缺失和报错。点击查看，然后删除或取消订阅。" },
            { "Conflict", "冲突" }, { "replaces {0} Distrust Online file(s)", "替换了 {0} 个 Distrust Online 文件" }, { "no shared files", "没有相同的文件" },
        };
    }

    static class Core
    {
        public static readonly Version Version = new Version(3, 3, 3);
        public const string Repo = "https://github.com/VastohLorde/dto-content";
        public const string UA = "DTO-Launcher/3";
        static readonly string[] Bases = {
            "https://raw.githubusercontent.com/VastohLorde/dto-content/main/",
            "https://cdn.jsdelivr.net/gh/VastohLorde/dto-content@main/",
        };
        public static readonly string[] Sources = Bases.Select(b => b + "manifest.json").ToArray();
        public const string FolderPrefix = "dto_";
        public const string Marker = "dto_pack.json";

        // ------------------------------------------------------------ Garry's Mod / Steam
        public static List<string> SteamLibraries()
        {
            var libs = new List<string>();
            foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
                foreach (var name in new[] { "SteamPath", "InstallPath" })
                {
                    var v = Registry.GetValue(key, name, null) as string;
                    if (!string.IsNullOrEmpty(v)) libs.Add(v.Replace('/', '\\'));
                }
            foreach (var l in libs.ToArray())
            {
                var vdf = Path.Combine(l, @"steamapps\libraryfolders.vdf");
                try
                {
                    if (System.IO.File.Exists(vdf))
                        foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                            libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                }
                catch { }
            }
            return libs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static bool IsGmod(string g) { return Directory.Exists(g) && (Directory.Exists(Path.Combine(g, "addons")) || System.IO.File.Exists(Path.Combine(g, @"..\hl2.exe")) || System.IO.File.Exists(Path.Combine(g, @"..\gmod.exe"))); }

        // 1. Steam's registry + every library in libraryfolders.vdf  2. a running Garry's Mod  3. usual Steam folders on every drive
        public static string FindGmod()
        {
            foreach (var l in SteamLibraries())
            {
                var g = Path.Combine(l, @"steamapps\common\GarrysMod\garrysmod");
                if (IsGmod(g)) return g;
            }
            foreach (var name in new[] { "gmod", "hl2" })
                foreach (var pr in Process.GetProcessesByName(name))
                {
                    try
                    {
                        var g = Path.Combine(Path.GetDirectoryName(pr.MainModule.FileName), "garrysmod");
                        if (!IsGmod(g)) g = Path.Combine(Path.GetDirectoryName(pr.MainModule.FileName), @"..\..\garrysmod");
                        if (IsGmod(g)) return Path.GetFullPath(g);
                    }
                    catch { }
                }
            var roots = new[] { @"Program Files (x86)\Steam", @"Program Files\Steam", "Steam", "SteamLibrary", @"Games\Steam", @"Games\SteamLibrary", @"Program Files (x86)\SteamLibrary", @"Program Files\SteamLibrary" };
            foreach (var drive in DriveInfo.GetDrives())
            {
                try { if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue; } catch { continue; }
                foreach (var r in roots)
                {
                    var g = Path.Combine(drive.RootDirectory.FullName, r, @"steamapps\common\GarrysMod\garrysmod");
                    if (IsGmod(g)) return g;
                }
            }
            return null;
        }

        // the Steam account logged in now (32-bit account id); 0 = unknown
        public static long SteamAccount()
        {
            try
            {
                var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null);
                if (v != null && Convert.ToInt64(v) != 0) return Convert.ToInt64(v);
            }
            catch { }
            // Steam not running: the account marked MostRecent in loginusers.vdf
            foreach (var l in SteamLibraries())
            {
                try
                {
                    var f = Path.Combine(l, @"config\loginusers.vdf");
                    if (!System.IO.File.Exists(f)) continue;
                    foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(f), "\"(7656\\d{13})\"\\s*\\{([^}]*)\\}"))
                        if (Regex.IsMatch(m.Groups[2].Value, "\"MostRecent\"\\s+\"1\"")) return long.Parse(m.Groups[1].Value) - 76561197960265728L;
                }
                catch { }
            }
            return 0;
        }

        // Workshop items the CURRENT Steam account subscribed to and Steam has downloaded. The Workshop folder is shared by every
        // account on the PC, so a folder alone means nothing: appworkshop_4000.acf lists who subscribed to each item ("subscribedby").
        public static HashSet<string> WorkshopIds() { HashSet<string> p; Dictionary<string, string> g; return WorkshopScan(out p, out g); }

        // gmas: Workshop id -> its .gma (for the file index); pending: subscribed, but Steam has not downloaded it yet
        public static HashSet<string> WorkshopScan(out HashSet<string> pending, out Dictionary<string, string> gmas)
        {
            var ids = new HashSet<string>();
            pending = new HashSet<string>(); gmas = new Dictionary<string, string>();
            string me = SteamAccount().ToString();
            if (me == "0") return ids;
            foreach (var l in SteamLibraries())
            {
                try
                {
                    var acf = Path.Combine(l, @"steamapps\workshop\appworkshop_4000.acf");
                    if (!System.IO.File.Exists(acf)) continue;
                    var text = System.IO.File.ReadAllText(acf);
                    int at = text.IndexOf("\"WorkshopItemDetails\"", StringComparison.OrdinalIgnoreCase);
                    if (at < 0) continue;
                    foreach (Match m in Regex.Matches(text.Substring(at), "\"(\\d+)\"\\s*\\{([^}]*)\\}"))
                    {
                        var sub = Regex.Match(m.Groups[2].Value, "\"subscribedby\"\\s+\"([^\"]*)\"");
                        if (!sub.Success || !sub.Groups[1].Value.Split(',').Contains(me)) continue;
                        var dir = Path.Combine(l, @"steamapps\workshop\content\4000", m.Groups[1].Value);
                        var g = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.gma").OrderByDescending(x => new FileInfo(x).Length).FirstOrDefault() : null;
                        if (g != null) { ids.Add(m.Groups[1].Value); gmas[m.Groups[1].Value] = g; }
                        else pending.Add(m.Groups[1].Value);
                    }
                }
                catch { }
            }
            return ids;
        }

        // ------------------------------------------------------------ other addons
        // Everything the game loads that is not ours: Workshop items this account subscribed to that are not one of the packs,
        // and folders / .gma files in garrysmod\addons that are not dto_ pack folders. They can override or break our content.
        public class External { public string Kind, Name, Where; public int Conflicts; public string Example; }

        public static string GmaTitle(string gma)
        {
            try
            {
                using (var r = new BinaryReader(System.IO.File.OpenRead(gma)))
                {
                    if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GMAD") return null;
                    byte ver = r.ReadByte(); r.ReadBytes(16);
                    if (ver > 1) while (CStr(r).Length > 0) { }
                    var t = CStr(r);
                    return t.Length > 0 ? t : null;
                }
            }
            catch { return null; }
        }

        public static List<External> ExternalAddons(string gmod, List<Pack> packs)
        {
            var list = new List<External>();
            var ours = new HashSet<string>(packs.Where(p => p.Ws != null).Select(p => p.Ws));
            HashSet<string> pending; Dictionary<string, string> gmas;
            var ws = WorkshopScan(out pending, out gmas);
            foreach (var id in ws.Concat(pending).Distinct().OrderBy(x => x))
            {
                if (ours.Contains(id)) continue;
                string g; gmas.TryGetValue(id, out g);
                list.Add(new External { Kind = "Workshop", Name = (g != null ? GmaTitle(g) : null) ?? id, Where = id });
            }
            if (gmod == null) return list;
            var addons = Path.Combine(gmod, "addons");
            try
            {
                foreach (var d in Directory.GetDirectories(addons))
                {
                    var name = Path.GetFileName(d);
                    if (name.StartsWith(".")) continue;
                    if (name.StartsWith(FolderPrefix, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(Path.Combine(d, Marker))) continue;
                    var aj = ReadJson(Path.Combine(d, "addon.json"));
                    list.Add(new External { Kind = "addons folder", Name = (aj != null ? Str(aj, "title") : null) ?? name, Where = d });
                }
                var loose = new HashSet<string>(packs.SelectMany(p => LooseGmas(gmod, p)).Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(addons, "*.gma"))
                    if (!loose.Contains(Path.GetFileName(f)))
                        list.Add(new External { Kind = "addons folder", Name = GmaTitle(f) ?? Path.GetFileName(f), Where = f });
            }
            catch { }
            if (list.Count > 0) FindConflicts(list, gmod, packs, ws, gmas);
            return list;
        }

        static readonly HashSet<string> NotContent = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "addon.json", "addon.txt", Marker };

        static IEnumerable<string> FolderFiles(string dir)
        {
            IEnumerable<FileInfo> fs;
            try { fs = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).ToList(); } catch { yield break; }
            foreach (var f in fs)
            {
                var rel = f.FullName.Substring(dir.Length).TrimStart('\\').Replace('\\', '/');
                if (rel.IndexOf('/') < 0 && NotContent.Contains(rel)) continue;
                yield return rel;
            }
        }

        // An addon that ships a file one of our packs also ships (same path) replaces or is replaced by it: whichever the game
        // mounts first wins, which is how an old UI pack or a custom HUD gives pink/black squares or the wrong pictures.
        static void FindConflicts(List<External> list, string gmod, List<Pack> packs, HashSet<string> ws, Dictionary<string, string> gmas)
        {
            var ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in packs)
            {
                var dir = PackDir(gmod, p);
                if (Directory.Exists(dir)) foreach (var f in FolderFiles(dir)) ours.Add(f);
                string g;
                if (p.Ws != null && gmas.TryGetValue(p.Ws, out g)) foreach (var f in GmaIndex(g).Keys) ours.Add(f);
            }
            if (ours.Count == 0) return;
            foreach (var x in list)
            {
                IEnumerable<string> files;
                string g;
                if (x.Kind == "Workshop") files = gmas.TryGetValue(x.Where, out g) ? (IEnumerable<string>)GmaIndex(g).Keys : new string[0];
                else if (Directory.Exists(x.Where)) files = FolderFiles(x.Where);
                else files = GmaIndex(x.Where).Keys;
                foreach (var f in files)
                {
                    if (f.EndsWith("/addon.json", StringComparison.OrdinalIgnoreCase) || !ours.Contains(f)) continue;
                    x.Conflicts++;
                    if (x.Example == null) x.Example = f;
                }
            }
        }

        // ------------------------------------------------------------ manifest
        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : null; }
        static long Num(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v) : 0; }

        public static List<Pack> FetchPacks(out string error)
        {
            error = null;
            foreach (var src in Sources)
            {
                try
                {
                    string body;
                    using (var resp = Open(src + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute, 20000, q => q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate))
                    using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = r.ReadToEnd();
                    var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    var root = (Dictionary<string, object>)js.DeserializeObject(body);
                    var list = new List<Pack>();
                    foreach (Dictionary<string, object> p in (object[])root["packs"])
                    {
                        if (p.ContainsKey("parts") && !p.ContainsKey("chunks")) continue; // old byte-split entries: never loadable
                        var pk = new Pack
                        {
                            Id = Str(p, "id"), Title = Str(p, "title") ?? Str(p, "id"), File = Str(p, "file"), Url = Str(p, "url"),
                            Sha256 = (Str(p, "sha256") ?? "").ToLowerInvariant(), Size = Num(p, "size"), Chunk = Num(p, "chunk"),
                        };
                        pk.Ws = Str(p, "ws") ?? pk.Id;
                        double o; pk.Order = double.TryParse(Str(p, "order"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out o) ? o : 100;
                        object c; if (p.TryGetValue("chunks", out c) && c is object[]) foreach (var h in (object[])c) pk.Chunks.Add(((string)h).ToLowerInvariant());
                        object m; if (p.TryGetValue("mirrors", out m) && m is object[]) foreach (var u in (object[])m) pk.Mirrors.Add((string)u);
                        object pr; if (p.TryGetValue("probes", out pr) && pr is object[]) foreach (var u in (object[])pr) if (u is string) pk.Probes.Add((string)u);
                        if (pk.Probes.Count == 0 && !string.IsNullOrEmpty(Str(p, "probe"))) pk.Probes.Add(Str(p, "probe"));
                        object ps; if (p.TryGetValue("probe_sizes", out ps) && ps is Dictionary<string, object>) foreach (var kv in (Dictionary<string, object>)ps) pk.ProbeSizes[kv.Key] = Convert.ToInt64(kv.Value);
                        if (!string.IsNullOrEmpty(pk.Id) && !string.IsNullOrEmpty(pk.Url)) list.Add(pk);
                    }
                    return list.OrderBy(x => x.Order).ThenBy(x => x.Title).ToList();
                }
                catch (Exception e) { error = (error == null ? "" : error + " | ") + e.Message; }
            }
            return null;
        }

        // ------------------------------------------------------------ broken IPv6
        // .NET Framework's HttpWebRequest tries a host's IPv6 address first and, when the PC has IPv6 that does not really
        // work, waits for the whole timeout instead of falling back to IPv4 like browsers do (every download "times out").
        // So: one quick IPv6 connect to GitHub; if it fails, every request of this program is bound to IPv4 (Open below).
        static bool ipv4Only;
        public static void AvoidBrokenIPv6()
        {
            try
            {
                if (!System.Net.Sockets.Socket.OSSupportsIPv6) return;
                var v6 = Dns.GetHostAddresses("raw.githubusercontent.com").Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6).ToArray();
                if (v6.Length == 0) return;
                using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetworkV6, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp))
                {
                    var t = Task.Factory.FromAsync(s.BeginConnect, s.EndConnect, (EndPoint)new IPEndPoint(v6[0], 443), null);
                    if (t.Wait(2500) && s.Connected) return;
                }
            }
            catch { }
            ipv4Only = true;
        }

        // Refusing an IPv6 address makes .NET go on to the host's next address, which is an IPv4 one.
        static IPEndPoint BindIPv4(ServicePoint sp, IPEndPoint remote, int retry)
        {
            if (remote.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) throw new InvalidOperationException("IPv6 does not work on this PC");
            return new IPEndPoint(IPAddress.Any, 0);
        }

        // Every download goes through here. Redirects are followed by hand because the IPv4 binding is per host, and GitHub
        // sends release downloads on to a second host.
        static HttpWebResponse Open(string url, int timeout, Action<HttpWebRequest> setup)
        {
            var uri = new Uri(url);
            for (int hop = 0; hop < 10; hop++)
            {
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.UserAgent = UA; req.Timeout = timeout; req.AllowAutoRedirect = false;
                setup(req);
                if (ipv4Only) req.ServicePoint.BindIPEndPointDelegate = BindIPv4;
                var resp = (HttpWebResponse)req.GetResponse();
                int code = (int)resp.StatusCode;
                if (code != 301 && code != 302 && code != 303 && code != 307 && code != 308) return resp;
                var to = resp.Headers["Location"];
                resp.Close();
                if (string.IsNullOrEmpty(to)) throw new WebException("redirect without an address");
                var next = new Uri(uri, to);
                if (next.Scheme != "https" && next.Scheme != uri.Scheme) throw new WebException("redirect to an insecure address");
                uri = next;
            }
            throw new WebException("too many redirects");
        }

        // ------------------------------------------------------------ launcher.json (version, servers)
        public static string GetText(string url, int timeout)
        {
            using (var resp = Open(url, timeout, q => q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate))
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
        }

        public static LauncherInfo FetchInfo()
        {
            foreach (var b in Bases)
            {
                try
                {
                    var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(GetText(b + "launcher.json?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute, 15000));
                    var info = new LauncherInfo
                    {
                        Url = Str(d, "url"), Sha256 = (Str(d, "sha256") ?? "").ToLowerInvariant(), Size = Num(d, "size"),
                        Notes = L.Zh && !string.IsNullOrEmpty(Str(d, "notes_zh")) ? Str(d, "notes_zh") : Str(d, "notes"), StatusUrl = Str(d, "status_url"), Page = Str(d, "page") ?? Repo + "/releases/tag/installer",
                    };
                    Version v; info.Version = Version.TryParse(Str(d, "version") ?? "", out v) ? v : new Version(0, 0);
                    object sv;
                    if (d.TryGetValue("servers", out sv) && sv is object[])
                        foreach (Dictionary<string, object> e in (object[])sv)
                            if (!string.IsNullOrEmpty(Str(e, "addr"))) info.Servers.Add(new ServerEntry { Id = Str(e, "id"), Name = Str(e, "name") ?? Str(e, "addr"), NameZh = Str(e, "name_zh"), Addr = Str(e, "addr") });
                    return info;
                }
                catch { }
            }
            return null;
        }

        // player counts by server address, from the cluster's public status.json; empty when it cannot be read
        public static Dictionary<string, string> FetchCounts(string url)
        {
            var o = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(url)) return o;
            try
            {
                var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(GetText(url, 8000));
                foreach (var kv in d)
                {
                    var e = kv.Value as Dictionary<string, object>;
                    if (e == null) continue;
                    o[kv.Key] = Str(e, "online") == "True" ? string.Format(L.T("{0}/{1} players"), Str(e, "players"), Str(e, "max")) : L.T("offline");
                }
            }
            catch { }
            return o;
        }

        // Self update: the new exe is checked against launcher.json's sha256, then swapped in. Windows lets a running exe
        // be renamed (not deleted), so the old one becomes <exe>.old and is deleted at the next start.
        public static void SelfUpdate(LauncherInfo info, Action<long> progress, CancellationToken ct)
        {
            var exe = Application.ExecutablePath;
            var fresh = exe + ".new";
            var p = new Pack { Id = "launcher", Url = info.Url, Size = info.Size, Sha256 = info.Sha256 };
            if (System.IO.File.Exists(fresh)) System.IO.File.Delete(fresh);
            Download(p, fresh, progress, ct);
            if (string.IsNullOrEmpty(info.Sha256) || FileSha(fresh, n => { }) != info.Sha256) { System.IO.File.Delete(fresh); throw new Exception(L.T("the downloaded launcher is damaged")); }
            var old = exe + ".old";
            if (System.IO.File.Exists(old)) System.IO.File.Delete(old);
            System.IO.File.Move(exe, old);
            System.IO.File.Move(fresh, exe);
        }

        public static void CleanOldExe()
        {
            var old = Application.ExecutablePath + ".old";
            for (int i = 0; i < 10 && System.IO.File.Exists(old); i++) { try { System.IO.File.Delete(old); } catch { Thread.Sleep(300); } }
        }

        // Garry's Mod does not mount a loose .gma in addons\. People who downloaded one by hand (the release page names them
        // "<Addon-Name>_<id>.gma") get it unpacked instead of downloaded again: the .gma's id must match a pack, and its
        // size + sha256 must match the manifest.
        static readonly Regex GmaId = new Regex(@"(?:^|_)(\d{6,}(?:_\d)?)\.gma$", RegexOptions.IgnoreCase);
        public static string IdFromGmaName(string path) { var m = GmaId.Match(Path.GetFileName(path)); return m.Success ? m.Groups[1].Value : null; }

        public static IEnumerable<string> LooseGmas(string gmod, Pack p)
        {
            var addons = Path.Combine(gmod, "addons");
            if (!string.IsNullOrEmpty(p.File)) yield return Path.Combine(addons, p.File);
            yield return OldGma(gmod, p);
            var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!string.IsNullOrEmpty(p.File)) yield return Path.Combine(dl, p.File);
        }

        public static bool LooseInAddons(string gmod, Pack p)
        {
            var addons = Path.Combine(gmod, "addons");
            return (!string.IsNullOrEmpty(p.File) && System.IO.File.Exists(Path.Combine(addons, p.File))) || System.IO.File.Exists(OldGma(gmod, p));
        }

        public static bool GmaMatches(string path, Pack p, Action<long> progress)
        {
            try
            {
                if (!System.IO.File.Exists(path) || new FileInfo(path).Length != p.Size || string.IsNullOrEmpty(p.Sha256)) return false;
                return FileSha(path, progress) == p.Sha256;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ install state
        public static string PackDir(string gmod, Pack p) { return Path.Combine(gmod, "addons", FolderPrefix + p.Id); }

        public static string InstalledSha(string gmod, Pack p)
        {
            try
            {
                var f = Path.Combine(PackDir(gmod, p), Marker);
                if (!System.IO.File.Exists(f)) return null;
                var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(System.IO.File.ReadAllText(f));
                return Str(d, "sha256");
            }
            catch { return null; }
        }

        // the old installer wrote <addons>\<id>.gma, which the game never loaded
        public static string OldGma(string gmod, Pack p) { return Path.Combine(gmod, "addons", p.Id + ".gma"); }

        // ------------------------------------------------------------ download (resumable, every piece verified)
        public static string TempDir(string gmod)
        {
            var d = Path.Combine(gmod, "addons", ".dto_download");
            Directory.CreateDirectory(d);
            return d;
        }

        static string Sha(byte[] b, int n)
        {
            using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(b, 0, n)).Replace("-", "").ToLowerInvariant();
        }

        public static void Download(Pack p, string dest, Action<long> progress, CancellationToken ct)
        {
            var urls = new List<string> { p.Url };
            urls.AddRange(p.Mirrors);
            bool pieces = p.Chunk > 0 && p.Chunks.Count > 0;
            long have = System.IO.File.Exists(dest) ? new FileInfo(dest).Length : 0;
            if (have > p.Size) { System.IO.File.Delete(dest); have = 0; }
            if (pieces)
            {
                // keep only whole pieces that still match (a piece can be half written when a download stops)
                long whole = Math.Min(have / p.Chunk, p.Chunks.Count);
                long good = 0;
                if (whole > 0)
                {
                    var buf = new byte[p.Chunk];
                    using (var f = new FileStream(dest, FileMode.Open, FileAccess.Read))
                        for (int i = 0; i < whole; i++)
                        {
                            int n = ReadFull(f, buf, (int)p.Chunk);
                            if (Sha(buf, n) != p.Chunks[i]) break;
                            good = i + 1;
                            progress(good * p.Chunk);
                        }
                }
                have = good * p.Chunk;
                using (var f = new FileStream(dest, FileMode.OpenOrCreate, FileAccess.Write)) f.SetLength(have);
                DownloadPieces(p, urls, dest, (int)good, progress, ct);
                return;
            }
            int src = 0, fails = 0;
            while (have < p.Size)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    have = Fetch(urls[src], p, dest, have, progress, ct);
                    fails = 0;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e)
                {
                    if (++fails >= 4) { fails = 0; if (++src >= urls.Count) throw new Exception("download failed: " + e.Message); }
                    Thread.Sleep(2000 * Math.Max(1, fails));
                    have = System.IO.File.Exists(dest) ? new FileInfo(dest).Length : 0;
                    if (pieces) { have -= have % p.Chunk; using (var f = new FileStream(dest, FileMode.OpenOrCreate, FileAccess.Write)) f.SetLength(have); }
                }
            }
        }

        // GitHub gives each connection only a few MB/s, so PARALLEL pieces download at once (Range requests); each is checked
        // against its hash and the file is written strictly in order, so a stop leaves only whole, good pieces behind.
        public const int PARALLEL = 4;
        static void DownloadPieces(Pack p, List<string> urls, string dest, int first, Action<long> progress, CancellationToken ct)
        {
            int n = p.Chunks.Count;
            int src = 0;
            long[] got = new long[n];
            using (var f = new FileStream(dest, FileMode.Append, FileAccess.Write, FileShare.None, 1 << 20))
            {
                for (int start = first; start < n; start += PARALLEL)
                {
                    ct.ThrowIfCancellationRequested();
                    int count = Math.Min(PARALLEL, n - start);
                    var bufs = new byte[count][];
                    var errors = new Exception[count];
                    var tasks = new Task[count];
                    for (int j = 0; j < count; j++)
                    {
                        int i = start + j, jj = j, mySrc = src;
                        tasks[j] = Task.Run(() =>
                        {
                            long from = i * p.Chunk;
                            int want = (int)Math.Min(p.Chunk, p.Size - from);
                            for (int attempt = 1; ; attempt++)
                            {
                                ct.ThrowIfCancellationRequested();
                                try
                                {
                                    var buf = new byte[want];
                                    int have = 0, r;
                                    using (var resp = Open(urls[Math.Min(mySrc + (attempt - 1) / 4, urls.Count - 1)], 30000, q => { q.ReadWriteTimeout = 60000; q.AddRange(from, from + want - 1); }))
                                    using (var input = resp.GetResponseStream())
                                    {
                                        if (resp.StatusCode != HttpStatusCode.PartialContent) throw new IOException("server ignored the range");
                                        while (have < want && (r = input.Read(buf, have, Math.Min(want - have, 1 << 18))) > 0)
                                        {
                                            have += r; Interlocked.Exchange(ref got[i], have);
                                            ct.ThrowIfCancellationRequested();
                                        }
                                    }
                                    if (have < want) throw new IOException("connection closed");
                                    if (Sha(buf, want) != p.Chunks[i]) throw new IOException("piece " + (i + 1) + " is damaged");
                                    bufs[jj] = buf;
                                    return;
                                }
                                catch (OperationCanceledException) { throw; }
                                catch (Exception e)
                                {
                                    Interlocked.Exchange(ref got[i], 0);
                                    if (attempt >= 4 * urls.Count) { errors[jj] = e; return; }
                                    Thread.Sleep(1500 * Math.Min(attempt, 5));
                                }
                            }
                        }, ct);
                    }
                    try
                    {
                        while (!Task.WaitAll(tasks, 150))
                        {
                            long sum = (long)start * p.Chunk;
                            for (int j = 0; j < count; j++) sum += Interlocked.Read(ref got[start + j]);
                            progress(sum);
                        }
                    }
                    catch (AggregateException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
                    for (int j = 0; j < count; j++)
                    {
                        if (errors[j] != null) throw new Exception("download failed: " + errors[j].Message);
                        f.Write(bufs[j], 0, bufs[j].Length);
                    }
                    f.Flush();
                    progress(Math.Min(p.Size, (long)(start + count) * p.Chunk));
                }
            }
        }

        static int ReadFull(Stream s, byte[] buf, int want)
        {
            int got = 0, n;
            while (got < want && (n = s.Read(buf, got, want - got)) > 0) got += n;
            return got;
        }

        // streams from `have` to the end; with piece hashes each piece is checked before it is written
        static long Fetch(string url, Pack p, string dest, long have, Action<long> progress, CancellationToken ct)
        {
            long at = have;
            using (var resp = Open(url, 30000, q => { q.ReadWriteTimeout = 60000; if (at > 0) q.AddRange(at); }))
            {
                if (have > 0 && resp.StatusCode != HttpStatusCode.PartialContent) have = 0; // the server ignored the range
                using (var input = resp.GetResponseStream())
                using (var f = new FileStream(dest, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    bool pieces = p.Chunk > 0 && p.Chunks.Count > 0;
                    var buf = new byte[pieces ? p.Chunk : 1 << 20];
                    while (have < p.Size)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (pieces)
                        {
                            int idx = (int)(have / p.Chunk);
                            int want = (int)Math.Min(p.Chunk, p.Size - have);
                            int got = 0, n;
                            while (got < want && (n = input.Read(buf, got, Math.Min(want - got, 1 << 20))) > 0)
                            {
                                got += n;
                                progress(have + got);
                                ct.ThrowIfCancellationRequested();
                            }
                            if (got < want) throw new IOException("connection closed");
                            if (Sha(buf, got) != p.Chunks[idx]) throw new IOException("piece " + (idx + 1) + " is damaged");
                            f.Write(buf, 0, got); f.Flush();
                            have += got;
                        }
                        else
                        {
                            int n = input.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            f.Write(buf, 0, n); have += n; progress(have);
                        }
                    }
                }
            }
            if (have < p.Size) throw new IOException("connection closed");
            return have;
        }

        public static string FileSha(string path, Action<long> progress)
        {
            using (var s = SHA256.Create())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            {
                var buf = new byte[1 << 22]; int n; long done = 0;
                while ((n = f.Read(buf, 0, buf.Length)) > 0) { s.TransformBlock(buf, 0, n, null, 0); done += n; progress(done); }
                s.TransformFinalBlock(buf, 0, 0);
                return BitConverter.ToString(s.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        // ------------------------------------------------------------ .gma -> folder
        static string CStr(BinaryReader r)
        {
            var b = new List<byte>();
            byte c;
            while ((c = r.ReadByte()) != 0) b.Add(c);
            return Encoding.UTF8.GetString(b.ToArray());
        }

        // These two packs ship their own base animation files. From addons\ they load ahead of the dance pack
        // (3839283990) and every dance / emote disappears. The servers only use the dance pack's copies.
        static readonly string[] AnimOverridePacks = { "3839283085", "3839283529" };
        static readonly string[] AnimOverrideFiles = { "models/m_anm.mdl", "models/f_anm.mdl" };

        public static bool IsAnimOverride(string packId, string name)
        {
            return AnimOverridePacks.Contains(packId) && AnimOverrideFiles.Contains(name.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
        }

        // Packs installed by an older launcher: delete the files and take them off the marker's totals,
        // so the pack does not show as damaged. A file in use (game running) is retried at the next scan.
        public static void RemoveAnimOverrides(string gmod)
        {
            foreach (var id in AnimOverridePacks)
            {
                var dir = Path.Combine(gmod, "addons", FolderPrefix + id);
                var marker = Path.Combine(dir, Marker);
                var mk = ReadJson(marker);
                if (mk == null) continue;
                long files = Num(mk, "files"), bytes = Num(mk, "bytes");
                bool changed = false;
                foreach (var name in AnimOverrideFiles)
                {
                    var full = Path.Combine(dir, name.Replace('/', '\\'));
                    // ".off" is the same file renamed by hand: it still counts towards the totals
                    foreach (var f in new[] { full, full + ".off" })
                    {
                        try
                        {
                            if (!System.IO.File.Exists(f)) continue;
                            long len = new FileInfo(f).Length;
                            System.IO.File.Delete(f);
                            files--; bytes -= len; changed = true;
                        }
                        catch { }
                    }
                }
                if (!changed) continue;
                mk["files"] = Math.Max(0, files); mk["bytes"] = Math.Max(0, bytes);
                try { System.IO.File.WriteAllText(marker, new JavaScriptSerializer().Serialize(mk)); } catch { }
            }
        }

        public static void Extract(string gma, string outDir, Pack p, Action<long> progress, CancellationToken ct)
        {
            int fileCount = 0; long fileBytes = 0;
            using (var f = new FileStream(gma, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var r = new BinaryReader(f))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GMAD") throw new Exception("not a .gma file");
                byte ver = r.ReadByte();
                r.ReadBytes(16);
                if (ver > 1) while (CStr(r) != "") { }
                CStr(r); CStr(r); CStr(r); r.ReadInt32();
                var names = new List<string>(); var sizes = new List<long>();
                while (r.ReadUInt32() != 0)
                {
                    names.Add(CStr(r)); sizes.Add(r.ReadInt64()); r.ReadUInt32();
                }
                string root = Path.GetFullPath(outDir) + Path.DirectorySeparatorChar;
                var buf = new byte[1 << 20];
                long done = 0;
                for (int i = 0; i < names.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string full = Path.GetFullPath(Path.Combine(outDir, names[i].Replace('/', '\\')));
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("bad path in pack: " + names[i]);
                    if (IsAnimOverride(p.Id, names[i]))
                    {
                        // skipped: read past it in the pack
                        f.Seek(sizes[i], SeekOrigin.Current); done += sizes[i];
                        progress(done);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    using (var o = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                    {
                        long left = sizes[i];
                        while (left > 0)
                        {
                            int n = f.Read(buf, 0, (int)Math.Min(buf.Length, left));
                            if (n <= 0) throw new EndOfStreamException("pack is cut short");
                            o.Write(buf, 0, n); left -= n; done += n;
                        }
                    }
                    progress(done);
                }
                for (int i = 0; i < names.Count; i++)
                    if (!IsAnimOverride(p.Id, names[i])) { fileCount++; fileBytes += sizes[i]; }
            }
            var js = new JavaScriptSerializer();
            System.IO.File.WriteAllText(Path.Combine(outDir, "addon.json"),
                js.Serialize(new Dictionary<string, object> { { "title", p.Title }, { "type", "servercontent" }, { "tags", new string[0] }, { "ignore", new string[0] } }));
            System.IO.File.WriteAllText(Path.Combine(outDir, Marker),
                js.Serialize(new Dictionary<string, object> { { "id", p.Id }, { "ws", p.Ws }, { "sha256", p.Sha256 }, { "size", p.Size }, { "files", fileCount }, { "bytes", fileBytes }, { "at", DateTime.UtcNow.ToString("s") } }));
        }

        public static void DeleteDir(string d)
        {
            if (!Directory.Exists(d)) return;
            for (int i = 0; ; i++)
            {
                try { Directory.Delete(d, true); return; }
                catch (IOException) { if (i >= 5) throw; Thread.Sleep(500); }
                catch (UnauthorizedAccessException) { if (i >= 5) throw; Thread.Sleep(500); }
            }
        }

        // ------------------------------------------------------------ smart scan
        // A .gma's file list (path -> size), read from its header only. Cached by path + size + time.
        static readonly Dictionary<string, Dictionary<string, long>> gmaIndex = new Dictionary<string, Dictionary<string, long>>();
        public static Dictionary<string, long> GmaIndex(string gma)
        {
            var fi = new FileInfo(gma);
            var key = gma + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            lock (gmaIndex) { Dictionary<string, long> c; if (gmaIndex.TryGetValue(key, out c)) return c; }
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var f = new FileStream(gma, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
                using (var r = new BinaryReader(f))
                {
                    if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GMAD") return d;
                    byte ver = r.ReadByte(); r.ReadBytes(16);
                    if (ver > 1) while (CStr(r) != "") { }
                    CStr(r); CStr(r); CStr(r); r.ReadInt32();
                    while (r.ReadUInt32() != 0) { var n = CStr(r).Replace('\\', '/'); d[n] = r.ReadInt64(); r.ReadUInt32(); }
                }
            }
            catch { }
            lock (gmaIndex) gmaIndex[key] = d;
            return d;
        }

        static Dictionary<string, object> ReadJson(string f)
        {
            try { return System.IO.File.Exists(f) ? (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(System.IO.File.ReadAllText(f)) : null; } catch { return null; }
        }

        // Every source the game would load a pack from, checked for each pack, most trusted first:
        //   1. our dto_<id> folder: right version (marker sha) AND every file still there (file count + total bytes);
        //   2. the Workshop: subscribed by the logged-in account and downloaded (or still downloading);
        //   3. the in-game download (!packs, garrysmod/data/st_packs): right version, file on disk;
        //   4. the pack's unique files ("probes", same as the in-game check) inside another addon folder or a subscribed
        //      Workshop item: the content is already there under another name;
        //   5. a loose / imported .gma, which the game does not load.
        // Also lists dto_ folders of packs the server no longer uses.
        public static Dictionary<string, string> Scan(string gmod, List<Pack> packs, ICollection<string> imported, out List<Pack> orphans)
        {
            var st = new Dictionary<string, string>();
            orphans = new List<Pack>();
            RemoveAnimOverrides(gmod);
            HashSet<string> pending; Dictionary<string, string> wsGma;
            var ws = WorkshopScan(out pending, out wsGma);
            var addons = Path.Combine(gmod, "addons");
            var folders = new List<string>();
            try { folders = Directory.GetDirectories(addons).Where(d => !Path.GetFileName(d).StartsWith(".")).ToList(); } catch { }
            var ingame = ReadJson(Path.Combine(gmod, @"data\st_packs\state.json"));
            var known = new HashSet<string>(packs.Select(p => FolderPrefix + p.Id), StringComparer.OrdinalIgnoreCase);

            foreach (var p in packs)
            {
                var dir = PackDir(gmod, p);
                var mk = ReadJson(Path.Combine(dir, Marker));
                if (mk != null)
                {
                    if ((Str(mk, "sha256") ?? "") != p.Sha256) { st[p.Id] = "Update available"; continue; }
                    long files = Num(mk, "files"), bytes = Num(mk, "bytes");
                    if (files > 0)
                    {
                        long n = 0, b = 0;
                        try
                        {
                            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
                                if (f.Name != Marker && !(f.Name == "addon.json" && f.DirectoryName.TrimEnd('\\') == dir.TrimEnd('\\'))) { n++; b += f.Length; }
                        }
                        catch { }
                        if (n < files || b < bytes) { st[p.Id] = "Damaged (files missing)"; continue; }
                    }
                    st[p.Id] = "Installed"; continue;
                }
                if (ws.Contains(p.Ws)) { st[p.Id] = "From Workshop"; continue; }
                if (pending.Contains(p.Ws)) { st[p.Id] = "Workshop (Steam is still downloading)"; continue; }
                object e;
                if (ingame != null && ingame.TryGetValue(p.Id, out e) && e is Dictionary<string, object>)
                {
                    var sha = (Str((Dictionary<string, object>)e, "sha256") ?? "").ToLowerInvariant();
                    var dat = Path.Combine(gmod, @"data\st_packs", p.Id + "_" + (sha.Length >= 8 ? sha.Substring(0, 8) : "") + ".dat");
                    if (sha == p.Sha256 && (System.IO.File.Exists(dat) || System.IO.File.Exists(Path.Combine(gmod, @"data\st_packs", p.Id + ".dat")))) { st[p.Id] = "Downloaded in game"; continue; }
                    if (sha != "" && sha != p.Sha256) { st[p.Id] = "Update available (in-game copy is old)"; continue; }
                }
                if (ProbesFound(p, folders, wsGma.Values)) { st[p.Id] = "Already there (another addon)"; continue; }
                if (LooseInAddons(gmod, p)) { st[p.Id] = "Not loaded (loose .gma)"; continue; }
                if (imported != null && imported.Contains(p.Id)) { st[p.Id] = "Not installed (imported .gma)"; continue; }
                st[p.Id] = "Not installed";
            }

            foreach (var d in folders)
            {
                var name = Path.GetFileName(d);
                if (!name.StartsWith(FolderPrefix, StringComparison.OrdinalIgnoreCase) || known.Contains(name)) continue;
                var mk = ReadJson(Path.Combine(d, Marker));
                if (mk == null) continue; // not ours
                var aj = ReadJson(Path.Combine(d, "addon.json"));
                long size = 0;
                try { size = new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { }
                var o = new Pack { Id = name.Substring(FolderPrefix.Length), Title = (aj != null ? Str(aj, "title") : null) ?? name, Size = size, Orphan = true };
                orphans.Add(o);
                st[o.Id] = "Not used by the server any more";
            }
            return st;
        }

        // Stricter than the in-game rule: every manifest probe_sizes file (files only THIS version has, picked by
        // tools/content/probe_sizes.py) must be there with that exact size. The game's own probes are not used: their paths
        // and sizes also match an older version of the same addon (old Pink UI). No probe_sizes: no probe check.
        static bool ProbesFound(Pack p, List<string> folders, IEnumerable<string> wsGmas)
        {
            var mine = FolderPrefix + p.Id;
            var idx = wsGmas.Select(GmaIndex).ToList();
            Func<string, long> sizeOf = path =>
            {
                foreach (var d in folders)
                {
                    if (string.Equals(Path.GetFileName(d), mine, StringComparison.OrdinalIgnoreCase)) continue;
                    var f = Path.Combine(d, path.Replace('/', '\\'));
                    if (System.IO.File.Exists(f)) return new FileInfo(f).Length;
                }
                foreach (var i in idx) { long z; if (i.TryGetValue(path, out z)) return z; }
                return -1;
            };
            // manifest probe_sizes: files whose exact (path, size) only THIS version has
            if (p.ProbeSizes.Count == 0) return false;
            foreach (var kv in p.ProbeSizes) if (sizeOf(kv.Key) != kv.Value) return false;
            return true;
        }

        // the game reads data/st_packs/state.json for its own downloads; when our folder replaces one, drop that entry
        // (the .dat itself is deleted by the game at its next start, P.Cleanup) so the game does not call it outdated
        public static void ForgetInGameCopy(string gmod, Pack p)
        {
            try
            {
                var f = Path.Combine(gmod, @"data\st_packs\state.json");
                var d = ReadJson(f);
                if (d == null || !d.ContainsKey(p.Id)) return;
                d.Remove(p.Id);
                System.IO.File.WriteAllText(f, new JavaScriptSerializer().Serialize(d));
            }
            catch { }
        }

        public static long FreeBytes(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace; } catch { return long.MaxValue; }
        }
    }

    class MainForm : Form
    {
        string gmod;
        List<Pack> packs = new List<Pack>();
        Dictionary<string, string> status = new Dictionary<string, string>();
        List<Pack> orphans = new List<Pack>();
        int scanGen;
        readonly ListView lv = new ListView();
        readonly Button bInstall = new Button(), bAll = new Button(), bRemove = new Button(), bRefresh = new Button(), bFolder = new Button(), bGame = new Button(), bCancel = new Button();
        readonly Button bPlay = new Button(), bImport = new Button(), bSelf = new Button(), bLang = new Button();
        readonly ComboBox cbServer = new ComboBox();
        readonly LinkLabel foot = new LinkLabel();
        LauncherInfo info;
        readonly Dictionary<string, string> imported = new Dictionary<string, string>(); // pack id -> a .gma the user gave us
        readonly ProgressBar bar = new ProgressBar(), barAll = new ProgressBar();
        readonly Label msg = new Label(), head = new Label();
        readonly Button bWarn = new Button();
        List<Core.External> externals = new List<Core.External>();
        CancellationTokenSource cts;
        bool busy;

        static readonly Color Pink = Color.FromArgb(255, 100, 178), Bg = Color.FromArgb(28, 22, 30), Panel = Color.FromArgb(40, 32, 44);

        public MainForm()
        {
            Text = L.T("Distrust Online launcher") + " " + Core.Version.ToString(3);
            ClientSize = new Size(900, 640); MinimumSize = new Size(760, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f); BackColor = Bg; ForeColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // play bar: server picker + Play (joins through Steam)
            cbServer.SetBounds(14, 14, 430, 30); cbServer.DropDownStyle = ComboBoxStyle.DropDownList; cbServer.FlatStyle = FlatStyle.Flat;
            cbServer.BackColor = Panel; cbServer.ForeColor = Color.White; cbServer.Font = new Font("Segoe UI", 11f);
            cbServer.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(cbServer);
            bLang.SetBounds(452, 10, 86, 40); bLang.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bLang.FlatStyle = FlatStyle.Flat; bLang.FlatAppearance.BorderColor = Pink; bLang.BackColor = Panel; bLang.ForeColor = Color.White;
            bLang.Font = new Font("Microsoft YaHei UI", 10f);
            bLang.Click += (s, e) => { L.Zh = !L.Zh; SaveSetting("lang", L.Zh ? "zh" : "en"); ApplyTexts(); Fill(); LoadList(); CheckLauncher(false); };
            Controls.Add(bLang);
            bPlay.SetBounds(546, 10, 340, 40); bPlay.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bPlay.FlatStyle = FlatStyle.Flat; bPlay.FlatAppearance.BorderColor = Pink; bPlay.BackColor = Pink; bPlay.ForeColor = Color.Black;
            bPlay.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            Controls.Add(bPlay);
            bSelf.SetBounds(14, 58, 872, 30); bSelf.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bSelf.FlatStyle = FlatStyle.Flat; bSelf.FlatAppearance.BorderColor = Pink; bSelf.BackColor = Panel; bSelf.ForeColor = Pink; bSelf.Visible = false;
            Controls.Add(bSelf);
            bWarn.SetBounds(14, 58, 872, 44); bWarn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bWarn.FlatStyle = FlatStyle.Flat; bWarn.FlatAppearance.BorderColor = Color.FromArgb(240, 200, 90);
            bWarn.BackColor = Color.FromArgb(58, 48, 24); bWarn.ForeColor = Color.FromArgb(255, 220, 120);
            bWarn.TextAlign = ContentAlignment.MiddleLeft; bWarn.Visible = false;
            bWarn.Click += (s, e) => ShowExternals();
            Controls.Add(bWarn);

            head.SetBounds(14, 96, 872, 40); head.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(head);

            lv.SetBounds(14, 140, 700, 396); lv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = true; lv.CheckBoxes = false; lv.HideSelection = false;
            lv.BackColor = Panel; lv.ForeColor = Color.White; lv.BorderStyle = BorderStyle.None;
            lv.Columns.Add("", 380); lv.Columns.Add("", 90, HorizontalAlignment.Right); lv.Columns.Add("", 200);
            lv.SelectedIndexChanged += (s, e) => UpdateButtons();
            Controls.Add(lv);

            int y = 140;
            foreach (var t in sideButtons)
            {
                var b = t.Item1; b.SetBounds(726, y, 160, 36); b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Pink; b.BackColor = Panel; b.ForeColor = Color.White;
                Controls.Add(b); y += t.Item1 == bAll ? 54 : 44;
            }
            bAll.BackColor = Pink; bAll.ForeColor = Color.Black;
            bCancel.Visible = false;

            bar.SetBounds(14, 544, 872, 14); bar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(bar);
            barAll.SetBounds(14, 562, 872, 8); barAll.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(barAll);
            msg.SetBounds(14, 574, 872, 40); msg.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(msg);
            foot.LinkColor = Pink; foot.ActiveLinkColor = Color.White; foot.ForeColor = Color.Gray; foot.Font = new Font("Segoe UI", 8f);
            foot.SetBounds(14, 616, 872, 18); foot.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(foot);
            foot.LinkClicked += (s, e) => OpenUrl(Core.Repo);
            var lang = LoadSetting("lang");
            L.Zh = lang != null ? lang == "zh" : System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            ApplyTexts();

            bPlay.Click += (s, e) => Play();
            bImport.Click += (s, e) => PickImport();
            bSelf.Click += (s, e) => UpdateSelf();
            AllowDrop = true; lv.AllowDrop = true;
            DragEventHandler enter = (s, e) => { e.Effect = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            DragEventHandler drop = (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) Import(f); };
            DragEnter += enter; DragDrop += drop; lv.DragEnter += enter; lv.DragDrop += drop;

            bInstall.Click += (s, e) => Run(lv.SelectedItems.Cast<ListViewItem>().Select(i => (Pack)i.Tag).Where(p => !p.Orphan).ToList());
            bAll.Click += (s, e) => InstallAll();
            bRemove.Click += (s, e) => RemoveSelected();
            bRefresh.Click += (s, e) => { LoadList(); CheckLauncher(false); };
            // the Workshop finishes a download, the game deletes a file, a new pack goes up on GitHub: noticed without a click
            Activated += (s, e) => { if (!busy && Environment.TickCount - lastScan > 5000) { lastScan = Environment.TickCount; Rescan(); } };
            var poll = new System.Windows.Forms.Timer { Interval = 15 * 60 * 1000 };
            poll.Tick += (s, e) => { if (!busy) { LoadList(); CheckLauncher(false); } };
            poll.Start();
            bFolder.Click += (s, e) => { if (gmod != null) Process.Start("explorer.exe", "\"" + Path.Combine(gmod, "addons") + "\""); };
            bGame.Click += (s, e) => PickGame();
            bCancel.Click += (s, e) => { if (cts != null) cts.Cancel(); Say(L.T("Stopping... (what is downloaded is kept, it continues next time)")); };
            FormClosing += (s, e) => { if (busy && MessageBox.Show(this, L.T("A download is running. Stop it and close? It continues next time."), L.T("Close"), MessageBoxButtons.YesNo) != DialogResult.Yes) e.Cancel = true; else if (cts != null) cts.Cancel(); };
            Shown += (s, e) =>
            {
                Core.CleanOldExe();
                gmod = LoadSavedGame() ?? Core.FindGmod();
                LoadList();
                CheckLauncher(true);
                if (gmod == null && MessageBox.Show(this, L.T("Garry's Mod was not found automatically.\nPick its \"garrysmod\" folder now?\n(...\\steamapps\\common\\GarrysMod\\garrysmod)"), L.T("Find Garry's Mod"), MessageBoxButtons.YesNo) == DialogResult.Yes) PickGame();
            };
        }

        Tuple<Button, string>[] sideButtons { get { return new[] { Tuple.Create(bAll, "Install / update all"), Tuple.Create(bInstall, "Install selected"), Tuple.Create(bRemove, "Remove selected"), Tuple.Create(bImport, "Import .gma..."), Tuple.Create(bRefresh, "Check for updates"), Tuple.Create(bFolder, "Open addons folder"), Tuple.Create(bGame, "Game folder..."), Tuple.Create(bCancel, "Stop") }; } }

        void ApplyTexts()
        {
            var f = L.Zh ? "Microsoft YaHei UI" : "Segoe UI";
            Font = new Font(f, 9.5f);
            Text = L.T("Distrust Online launcher") + " " + Core.Version.ToString(3);
            bLang.Text = L.Zh ? "English" : "中文";
            bPlay.Text = L.T("PLAY");
            head.Text = L.T("Content packs: downloaded into Garry's Mod so you do not need the Steam Workshop. Packs you already get from the Workshop are skipped.\nDownloaded a .gma by hand? Drop it on this window (or press \"Import .gma...\"): a loose .gma in addons is not loaded by the game.");
            lv.Columns[0].Text = L.T("Pack"); lv.Columns[1].Text = L.T("Size"); lv.Columns[2].Text = L.T("Status");
            foreach (var t in sideButtons) t.Item1.Text = L.T(t.Item2);
            var ft = L.T("Unofficial community launcher, not affiliated with Facepunch Studios or Valve. Starts the game through Steam, only writes to garrysmod\\addons. Source (MIT):") + " GitHub";
            foot.Text = ft; foot.LinkArea = new LinkArea(ft.Length - 6, 6);
            foot.Font = new Font(f, 8f);
            var sel = cbServer.SelectedIndex; var items = cbServer.Items.Cast<object>().ToArray();
            cbServer.Items.Clear(); cbServer.Items.AddRange(items); cbServer.SelectedIndex = sel;
        }

        static string CfgPath { get { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DTO-Installer"); Directory.CreateDirectory(d); return Path.Combine(d, "game.txt"); } }
        static string LoadSavedGame() { try { var g = File.ReadAllText(CfgPath).Trim(); return Directory.Exists(g) ? g : null; } catch { return null; } }

        void Say(string t) { if (InvokeRequired) { BeginInvoke(new Action(() => Say(t))); return; } msg.Text = t; }
        static string MB(long n) { return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.00") + " GB" : (n / (double)(1 << 20)).ToString("0.0") + " MB"; }

        string Status(Pack p) { string st; return status.TryGetValue(p.Id, out st) ? st : "Checking..."; }
        static bool Needs(string st) { return st.StartsWith("Not installed") || st.StartsWith("Update available") || st.StartsWith("Not loaded") || st.StartsWith("Damaged"); }
        static bool Good(string st) { return st == "Installed" || st == "From Workshop" || st == "Downloaded in game" || st == "Already there (another addon)"; }

        // what "Install / update" would do, e.g. "Install 2 + update 1"
        string ActionText(IEnumerable<Pack> todo)
        {
            int inst = 0, upd = 0, fix = 0;
            foreach (var p in todo) { var st = Status(p); if (st.StartsWith("Update")) upd++; else if (st.StartsWith("Damaged")) fix++; else inst++; }
            var parts = new List<string>();
            if (inst > 0) parts.Add(string.Format(L.T("install {0}"), inst));
            if (upd > 0) parts.Add(string.Format(L.T("update {0}"), upd));
            if (fix > 0) parts.Add(string.Format(L.T("repair {0}"), fix));
            var t = string.Join(" + ", parts);
            return t.Length > 0 ? char.ToUpper(t[0]) + t.Substring(1) : t;
        }

        // re-checks every source on disk (fast, no download); runs after every install/remove, on focus and every 15 min
        void Rescan()
        {
            if (gmod == null || packs.Count == 0) return;
            int gen = ++scanGen;
            var list = packs.ToList(); var imp = imported.Keys.ToList(); var g = gmod;
            Task.Run(() =>
            {
                List<Pack> orph;
                var st = Core.Scan(g, list, imp, out orph);
                var ext = Core.ExternalAddons(g, list);
                BeginInvoke(new Action(() =>
                {
                    if (gen != scanGen) return;
                    status = st; orphans = orph; externals = ext; Fill(); Summary(); ShowWarn();
                }));
            });
        }

        void Summary()
        {
            var todo = packs.Where(p => Needs(Status(p))).ToList();
            bAll.Text = todo.Count > 0 ? ActionText(todo) + "  (" + MB(todo.Sum(p => p.Size)) + ")" : L.T("Everything up to date");
            if (busy) return;
            var lines = new List<string> { string.Format(L.T("Game folder: {0}"), gmod) };
            if (todo.Count == 0) lines.Add(string.Format(L.T("All {0} packs are installed and up to date."), packs.Count));
            else
            {
                var names = string.Join(", ", todo.Take(4).Select(p => p.Title)) + (todo.Count > 4 ? string.Format(L.T(" and {0} more"), todo.Count - 4) : "");
                lines.Add(string.Format(L.T("{0} of {1} packs need attention: {2}."), todo.Count, packs.Count, names));
            }
            var wait = packs.Count(p => Status(p).StartsWith("Workshop ("));
            if (wait > 0) lines[lines.Count - 1] += " " + string.Format(L.T("{0} still downloading in Steam."), wait);
            if (orphans.Count > 0) lines[lines.Count - 1] += " " + string.Format(L.T("{0} old pack(s) can be removed."), orphans.Count);
            Say(string.Join("\n", lines));
        }

        void LoadList()
        {
            if (gmod == null) { Say(L.T("Garry's Mod was not found. Press \"Game folder...\" and pick the garrysmod folder (...\\steamapps\\common\\GarrysMod\\garrysmod).")); UpdateButtons(); return; }
            Say(L.T("Loading the pack list ..."));
            Task.Run(() =>
            {
                string err;
                var list = Core.FetchPacks(out err);
                BeginInvoke(new Action(() =>
                {
                    if (list == null) { Say(string.Format(L.T("Could not load the pack list: {0}\nCheck your internet connection and press Refresh."), err)); return; }
                    packs = list; status.Clear(); Fill(); Rescan();
                }));
            });
        }

        void Fill()
        {
            var keep = new HashSet<string>(lv.SelectedItems.Cast<ListViewItem>().Select(i => ((Pack)i.Tag).Id));
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (var p in packs.Concat(orphans))
            {
                var st = Status(p);
                var it = new ListViewItem(new[] { p.Title, MB(p.Size), L.T(st) }) { Tag = p, UseItemStyleForSubItems = false };
                it.BackColor = Panel; it.ForeColor = Color.White;
                it.SubItems[1].BackColor = Panel; it.SubItems[1].ForeColor = Color.Gainsboro;
                it.SubItems[2].BackColor = Panel;
                it.SubItems[2].ForeColor = Good(st) ? Color.FromArgb(120, 220, 140) : Needs(st) ? Pink : st.StartsWith("Workshop (") ? Color.FromArgb(240, 200, 90) : Color.Gainsboro;
                it.Selected = keep.Contains(p.Id);
                lv.Items.Add(it);
            }
            lv.EndUpdate(); UpdateButtons();
        }

        void UpdateButtons()
        {
            bool ok = !busy && gmod != null;
            bInstall.Enabled = ok && lv.SelectedItems.Cast<ListViewItem>().Any(i => !((Pack)i.Tag).Orphan);
            bRemove.Enabled = ok && lv.SelectedItems.Cast<ListViewItem>().Any(i => Directory.Exists(Core.PackDir(gmod, (Pack)i.Tag)) || (!((Pack)i.Tag).Orphan && Core.LooseInAddons(gmod, (Pack)i.Tag)));
            bAll.Enabled = ok && packs.Any(p => Needs(Status(p))); bRefresh.Enabled = !busy; bGame.Enabled = !busy; bFolder.Enabled = gmod != null;
            bImport.Enabled = ok; bPlay.Enabled = !busy; bSelf.Enabled = !busy;
            bCancel.Visible = busy;
        }

        void PickGame()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Pick the \"garrysmod\" folder (...\\steamapps\\common\\GarrysMod\\garrysmod)") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var g = d.SelectedPath;
                if (Directory.Exists(Path.Combine(g, "garrysmod"))) g = Path.Combine(g, "garrysmod");
                if (!File.Exists(Path.Combine(g, "..", "hl2.exe")) && !Directory.Exists(Path.Combine(g, "addons"))) { MessageBox.Show(this, L.T("That is not the garrysmod folder.")); return; }
                Directory.CreateDirectory(Path.Combine(g, "addons"));
                gmod = g; try { File.WriteAllText(CfgPath, g); } catch { }
                LoadList();
            }
        }

        void InstallAll()
        {
            var todo = packs.Where(p => Needs(Status(p))).ToList();
            if (todo.Count == 0) { Say(L.T("Everything is installed and up to date (or comes from the Workshop).")); return; }
            if (MessageBox.Show(this, ActionText(todo) + ":\n" + string.Join("\n", todo.Take(12).Select(p => "  " + p.Title + "  (" + L.T(Status(p)) + ")")) + (todo.Count > 12 ? "\n  ..." : "") + "\n\n" + string.Format(L.T("Download {0} in total?"), MB(todo.Sum(p => p.Size))), L.T("Install everything missing"), MessageBoxButtons.YesNo) == DialogResult.Yes) Run(todo);
        }

        void RemoveSelected()
        {
            var sel = lv.SelectedItems.Cast<ListViewItem>().Select(i => (Pack)i.Tag).ToList();
            if (MessageBox.Show(this, string.Format(L.T("Remove {0} pack(s) from Garry's Mod?"), sel.Count), L.T("Remove"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                foreach (var p in sel)
                {
                    Core.DeleteDir(Core.PackDir(gmod, p));
                    if (!p.Orphan) foreach (var g in Core.LooseGmas(gmod, p).Take(2)) if (File.Exists(g)) File.Delete(g);
                }
                Say(string.Format(L.T("Removed {0} pack(s)."), sel.Count));
            }
            catch (Exception e) { Say(string.Format(L.T("Could not remove: {0}"), e.Message) + (GameRunning() ? L.T("\nClose Garry's Mod first.") : "")); }
            Rescan();
        }

        static bool GameRunning() { return Process.GetProcessesByName("gmod").Length + Process.GetProcessesByName("hl2").Length > 0; }

        void Run(List<Pack> list, Action then = null)
        {
            if (list.Count == 0) { if (then != null) then(); return; }
            if (GameRunning() && MessageBox.Show(this, L.T("Garry's Mod is running. New packs load the next time it starts, and updating a pack it has open can fail.\nContinue anyway?"), L.T("Garry's Mod is running"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            long need = list.Max(p => p.Size) * 2 + (256L << 20);
            if (Core.FreeBytes(gmod) < need) { MessageBox.Show(this, string.Format(L.T("Not enough free disk space: each pack needs about twice its size while it installs ({0} free needed)."), MB(need))); return; }
            busy = true; cts = new CancellationTokenSource(); UpdateButtons();
            var ct = cts.Token;
            long total = list.Sum(p => p.Size), before = 0;
            Task.Run(() =>
            {
                var failed = new List<string>();
                for (int k = 0; k < list.Count && !ct.IsCancellationRequested; k++)
                {
                    var p = list[k];
                    string label = "(" + (k + 1) + "/" + list.Count + ") " + p.Title;
                    long b0 = before;
                    try { InstallOne(p, label, n => Progress(label, L.T("Downloading"), n, p.Size, b0 + n, total), ct); }
                    catch (OperationCanceledException) { break; }
                    catch (UnauthorizedAccessException) { failed.Add(p.Title + ": " + L.T("no permission to write to the game folder (run the launcher as administrator)")); }
                    catch (Exception e) { failed.Add(p.Title + ": " + e.Message); }
                    before += p.Size;
                }
                BeginInvoke(new Action(() =>
                {
                    busy = false; Fill(); Rescan(); bar.Value = 0; barAll.Value = 0;
                    if (ct.IsCancellationRequested) Say(L.T("Stopped. Press Install again to continue where it stopped."));
                    else if (failed.Count > 0) Say(string.Format(L.T("Some packs failed:\n{0}"), string.Join("\n", failed.Take(3)) + (failed.Count > 3 ? "\n..." : "")));
                    else
                    {
                        Say(L.T("Done.") + (then == null ? L.T(" Press PLAY (restart Garry's Mod first if it is open).") : ""));
                        if (then != null) then();
                    }
                }));
            });
        }

        void Progress(string label, string what, long done, long size, long all, long total)
        {
            if (Environment.TickCount - lastTick < 100 && done < size) return;
            lastTick = Environment.TickCount;
            BeginInvoke(new Action(() =>
            {
                bar.Value = size > 0 ? (int)Math.Min(100, done * 100 / size) : 0;
                barAll.Value = total > 0 ? (int)Math.Min(100, all * 100 / total) : 0;
                msg.Text = what + " " + label + "\n" + MB(done) + " / " + MB(size) + "   (" + L.T("all") + ": " + MB(all) + " / " + MB(total) + ")";
            }));
        }
        int lastTick, lastScan;

        static void OpenUrl(string u) { try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { } }

        // ------------------------------------------------------------ launcher update + servers
        void CheckLauncher(bool startup)
        {
            Task.Run(() =>
            {
                var i = Core.FetchInfo();
                var counts = i != null ? Core.FetchCounts(i.StatusUrl) : new Dictionary<string, string>();
                BeginInvoke(new Action(() =>
                {
                    if (i == null) return;
                    info = i;
                    var keep = cbServer.SelectedItem as ServerEntry;
                    var saved = LoadSetting("server");
                    cbServer.Items.Clear();
                    foreach (var sv in i.Servers)
                    {
                        string c; sv.Count = sv.Id != null && counts.TryGetValue(sv.Id, out c) ? c : null;
                        cbServer.Items.Add(sv);
                    }
                    var want = keep != null ? keep.Addr : saved;
                    cbServer.SelectedItem = i.Servers.FirstOrDefault(x => x.Addr == want) ?? i.Servers.FirstOrDefault();
                    if (i.Version > Core.Version && !string.IsNullOrEmpty(i.Url))
                    {
                        bSelf.Text = string.Format(L.T("Launcher {0} is available (you have {1}){2}  -  click to update"), i.Version.ToString(3), Core.Version.ToString(3), string.IsNullOrEmpty(i.Notes) ? "" : ": " + i.Notes);
                        bSelf.Visible = true; Relayout();
                        if (startup && !busy && MessageBox.Show(this, string.Format(L.T("A new version of the launcher is available ({0}).\n{1}\n\nUpdate now?"), i.Version.ToString(3), i.Notes ?? ""), L.T("Launcher update"), MessageBoxButtons.YesNo) == DialogResult.Yes) UpdateSelf();
                    }
                    else { bSelf.Visible = false; Relayout(); }
                }));
            });
        }

        void ShowWarn()
        {
            int w = externals.Count(x => x.Kind == "Workshop"), f = externals.Count - w;
            var parts = new List<string>();
            if (w > 0) parts.Add(string.Format(L.T("{0} from the Workshop"), w));
            if (f > 0) parts.Add(string.Format(L.T("{0} in the addons folder"), f));
            int bad = externals.Count(x => x.Conflicts > 0);
            bWarn.Text = "\u26A0  " + (bad > 0
                ? string.Format(L.T("{0} other addon(s) found ({1}), {2} of them replace Distrust Online files.\nThese cause pink/black squares, missing HUD and errors. Click to see them, then remove or unsubscribe."), externals.Count, string.Join(", ", parts), bad)
                : string.Format(L.T("{0} other addon(s) found ({1}).\nAddons not made for Distrust Online can conflict with it: pink/black squares, missing HUD, errors. Click to see them."), externals.Count, string.Join(", ", parts)));
            var red = bad > 0;
            bWarn.FlatAppearance.BorderColor = red ? Color.FromArgb(255, 90, 90) : Color.FromArgb(240, 200, 90);
            bWarn.BackColor = red ? Color.FromArgb(70, 24, 28) : Color.FromArgb(58, 48, 24);
            bWarn.ForeColor = red ? Color.FromArgb(255, 150, 150) : Color.FromArgb(255, 220, 120);
            bWarn.Visible = externals.Count > 0;
            Relayout();
        }

        // bars on top: the launcher update and the other-addons warning, then the text and the list
        void Relayout()
        {
            int y = 58;
            if (bSelf.Visible) { bSelf.Top = y; y += 36; }
            if (bWarn.Visible) { bWarn.Top = y; y += 50; }
            int headTop = Math.Max(96, y + 2), shift = headTop - head.Top;
            if (shift == 0) return;
            head.Top = headTop;
            lv.Top += shift; lv.Height -= shift;
            foreach (var t in sideButtons) t.Item1.Top += shift;
        }

        void ShowExternals()
        {
            var f = new Form { Text = L.T("Other addons"), ClientSize = new Size(760, 440), StartPosition = FormStartPosition.CenterParent, BackColor = Bg, ForeColor = Color.White, Font = Font, MinimizeBox = false, ShowIcon = false };
            var t = new Label { Text = L.T("These addons are not part of Distrust Online. They load on every server you join and can conflict with Distrust Online content (pink/black squares, missing HUD, Lua errors).\nIf something looks wrong in game, unsubscribe from them / move them out of the addons folder first."), ForeColor = Color.FromArgb(255, 220, 120) };
            t.SetBounds(12, 10, 736, 52); t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var l = new ListView { View = View.Details, FullRowSelect = true, BackColor = Panel, ForeColor = Color.White, BorderStyle = BorderStyle.None };
            l.SetBounds(12, 66, 736, 316); l.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            l.Columns.Add(L.T("Name"), 240); l.Columns.Add(L.T("Where"), 200); l.Columns.Add(L.T("Conflict"), 280);
            l.ShowItemToolTips = true;
            foreach (var x in externals.OrderByDescending(e => e.Conflicts))
            {
                var it = new ListViewItem(new[] { x.Name, x.Kind == "Workshop" ? L.T("Workshop") + " #" + x.Where : "addons\\" + Path.GetFileName(x.Where),
                    x.Conflicts > 0 ? string.Format(L.T("replaces {0} Distrust Online file(s)"), x.Conflicts) : L.T("no shared files") }) { Tag = x, UseItemStyleForSubItems = false };
                foreach (ListViewItem.ListViewSubItem si in it.SubItems) { si.BackColor = Panel; si.ForeColor = Color.White; }
                it.SubItems[2].ForeColor = x.Conflicts > 0 ? Color.FromArgb(255, 120, 120) : Color.Gray;
                if (x.Example != null) it.ToolTipText = x.Example;
                l.Items.Add(it);
            }
            l.DoubleClick += (s, e) =>
            {
                var x = l.SelectedItems.Count > 0 ? (Core.External)l.SelectedItems[0].Tag : null;
                if (x == null) return;
                if (x.Kind == "Workshop") OpenUrl("steam://url/CommunityFilePage/" + x.Where);
                else Process.Start("explorer.exe", "/select,\"" + x.Where + "\"");
            };
            Func<string, int, Button> mk = (txt, x) => { var b = new Button { Text = txt, FlatStyle = FlatStyle.Flat, BackColor = Panel, ForeColor = Color.White }; b.FlatAppearance.BorderColor = Pink; b.SetBounds(x, 392, 230, 36); b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; f.Controls.Add(b); return b; };
            mk(L.T("Open Workshop subscriptions"), 12).Click += (s, e) => OpenUrl("steam://openurl/https://steamcommunity.com/my/myworkshopfiles/?appid=4000&browsefilter=mysubscriptions");
            mk(L.T("Open addons folder"), 252).Click += (s, e) => { if (gmod != null) Process.Start("explorer.exe", "\"" + Path.Combine(gmod, "addons") + "\""); };
            var c = mk(L.T("Close"), 518); c.Anchor = AnchorStyles.Bottom | AnchorStyles.Right; c.Click += (s, e) => f.Close();
            f.Controls.Add(t); f.Controls.Add(l);
            f.ShowDialog(this);
            Rescan();
        }

        void UpdateSelf()
        {
            if (info == null || busy) return;
            busy = true; cts = new CancellationTokenSource(); UpdateButtons();
            var ct = cts.Token;
            Task.Run(() =>
            {
                string err = null;
                try { Core.SelfUpdate(info, n => Progress("launcher " + info.Version.ToString(3), L.T("Downloading"), n, info.Size, n, info.Size), ct); }
                catch (UnauthorizedAccessException) { err = L.T("no permission to replace the launcher here (move it out of Program Files, or download it again)"); }
                catch (Exception e) { err = e.Message; }
                BeginInvoke(new Action(() =>
                {
                    busy = false; UpdateButtons(); bar.Value = 0; barAll.Value = 0;
                    if (err != null)
                    {
                        Say(string.Format(L.T("Launcher update failed: {0}"), err));
                        if (MessageBox.Show(this, string.Format(L.T("The launcher could not update itself:\n{0}\n\nOpen the download page?"), err), L.T("Launcher update"), MessageBoxButtons.YesNo) == DialogResult.Yes) OpenUrl(info.Page);
                        return;
                    }
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false }); } catch { }
                    busy = false; Application.Exit();
                }));
            });
        }

        static string SettingPath(string k) { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DTO-Installer"); Directory.CreateDirectory(d); return Path.Combine(d, k + ".txt"); }
        static string LoadSetting(string k) { try { return File.ReadAllText(SettingPath(k)).Trim(); } catch { return null; } }
        static void SaveSetting(string k, string v) { try { File.WriteAllText(SettingPath(k), v); } catch { } }

        // Play = Steam's own connect link. Steam checks that Garry's Mod is owned and starts it (or tells the running game to
        // connect); the launcher never starts the game executable itself and passes nothing else.
        void Play()
        {
            var sv = cbServer.SelectedItem as ServerEntry;
            if (sv == null) { Say(L.T("The server list could not be loaded yet. Press \"Check for updates\" and try again.")); CheckLauncher(false); return; }
            SaveSetting("server", sv.Addr);
            Action go = () =>
            {
                if (GameRunning()) Say(string.Format(L.T("Garry's Mod is already running: Steam asks it to join {0}."), sv));
                else Say(string.Format(L.T("Starting Garry's Mod through Steam and joining {0} ..."), sv));
                OpenUrl("steam://connect/" + sv.Addr);
            };
            var todo = gmod == null ? new List<Pack>() : packs.Where(p => Needs(Status(p))).ToList();
            if (todo.Count == 0) { go(); return; }
            var r = MessageBox.Show(this, string.Format(L.T("{0} content pack(s) are missing or out of date ({1}).\nWithout them some things show as errors or missing textures.\n\nYes = install them first, then play\nNo = play now"), todo.Count, MB(todo.Sum(p => p.Size))), L.T("Play"), MessageBoxButtons.YesNoCancel);
            if (r == DialogResult.Yes) Run(todo, go);
            else if (r == DialogResult.No) go();
        }

        // ------------------------------------------------------------ manual .gma files
        void PickImport()
        {
            using (var d = new OpenFileDialog { Filter = L.T("Garry's Mod addon (*.gma)|*.gma"), Multiselect = true, Title = L.T("Pick the .gma files you downloaded") })
                if (d.ShowDialog(this) == DialogResult.OK) Import(d.FileNames);
        }

        void Import(string[] files)
        {
            if (busy || gmod == null) return;
            var list = new List<Pack>();
            var unknown = new List<string>();
            foreach (var f in files.Where(x => x.EndsWith(".gma", StringComparison.OrdinalIgnoreCase) && File.Exists(x)))
            {
                var id = Core.IdFromGmaName(f);
                var p = id == null ? null : packs.FirstOrDefault(x => x.Id == id);
                if (p == null) { var len = new FileInfo(f).Length; p = packs.FirstOrDefault(x => x.Size == len); }
                if (p == null) { unknown.Add(Path.GetFileName(f)); continue; }
                imported[p.Id] = f;
                if (!list.Contains(p)) list.Add(p);
            }
            if (unknown.Count > 0) MessageBox.Show(this, string.Format(L.T("Not one of the server's packs (skipped):\n{0}"), string.Join("\n", unknown.Take(8))), L.T("Import .gma"));
            if (list.Count == 0) return;
            // a file that turns out not to match the manifest is not used: that pack is downloaded instead
            Run(list);
        }

        void InstallOne(Pack p, string label, Action<long> dl, CancellationToken ct)
        {
            // a .gma the user downloaded by hand (imported, dropped in addons, or in Downloads) is used when it is the right file
            string src = null;
            var cands = new List<string>();
            string imp; if (imported.TryGetValue(p.Id, out imp)) cands.Add(imp);
            cands.AddRange(Core.LooseGmas(gmod, p));
            foreach (var c in cands.Distinct(StringComparer.OrdinalIgnoreCase))
                if (Core.GmaMatches(c, p, n => Progress(label, L.T("Checking") + " " + Path.GetFileName(c), n, p.Size, 0, 0))) { src = c; break; }
            if (src != null)
            {
                var d0 = Core.PackDir(gmod, p);
                var f0 = d0 + ".new";
                Core.DeleteDir(f0);
                Core.Extract(src, f0, p, n => Progress(label, L.T("Unpacking"), n, p.Size, 0, 0), ct);
                Core.DeleteDir(d0);
                Directory.Move(f0, d0);
                // the loose copy in addons is never loaded by the game: remove it (a copy elsewhere is the user's, keep it)
                if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(src)).TrimEnd('\\'), Path.Combine(gmod, "addons").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) File.Delete(src);
                imported.Remove(p.Id);
                Core.ForgetInGameCopy(gmod, p);
                return;
            }
            var tmp = Path.Combine(Core.TempDir(gmod), p.Id + "_" + (p.Sha256.Length >= 8 ? p.Sha256.Substring(0, 8) : "x") + ".gma.part");
            Core.Download(p, tmp, dl, ct);
            if (p.Chunks.Count == 0 && !string.IsNullOrEmpty(p.Sha256))
            {
                var h = Core.FileSha(tmp, n => Progress(label, L.T("Checking"), n, p.Size, 0, 0));
                if (h != p.Sha256) { File.Delete(tmp); throw new Exception(L.T("the download is damaged, try again")); }
            }
            var dir = Core.PackDir(gmod, p);
            var fresh = dir + ".new";
            Core.DeleteDir(fresh);
            Core.Extract(tmp, fresh, p, n => Progress(label, L.T("Unpacking"), n, p.Size, 0, 0), ct);
            Core.DeleteDir(dir);
            Directory.Move(fresh, dir);
            File.Delete(tmp);
            var old = Core.OldGma(gmod, p);
            if (File.Exists(old)) File.Delete(old);
            foreach (var x in new[] { old + ".part", old + ".dl" }) if (File.Exists(x)) File.Delete(x);
            Core.ForgetInGameCopy(gmod, p);
        }
    }
}
