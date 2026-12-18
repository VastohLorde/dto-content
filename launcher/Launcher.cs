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
[assembly: System.Reflection.AssemblyVersion("3.0.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.0.1.0")]

namespace DtoInstaller
{
    class Pack
    {
        public string Id, Ws, Title, File, Url, Sha256;
        public long Size, Chunk;
        public double Order;
        public List<string> Chunks = new List<string>();
        public List<string> Mirrors = new List<string>();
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

    class ServerEntry { public string Id, Name, Addr, Count; public override string ToString() { return Count == null ? Name : Name + "   (" + Count + ")"; } }

    class LauncherInfo
    {
        public Version Version;
        public string Url, Sha256, Notes, StatusUrl, Page;
        public long Size;
        public List<ServerEntry> Servers = new List<ServerEntry>();
    }

    static class Core
    {
        public static readonly Version Version = new Version(3, 0, 1);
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
        public static HashSet<string> WorkshopIds()
        {
            var ids = new HashSet<string>();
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
                        if (Directory.Exists(dir) && Directory.GetFiles(dir, "*.gma").Length > 0) ids.Add(m.Groups[1].Value);
                    }
                }
                catch { }
            }
            return ids;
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
                    var req = (HttpWebRequest)WebRequest.Create(src + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute);
                    req.UserAgent = UA; req.Timeout = 20000;
                    req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    string body;
                    using (var resp = req.GetResponse())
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
        // So: one quick IPv6 connect to GitHub; if it fails, this process stops using IPv6 (same as <ipv6 enabled="false"/>
        // in an app.config). Only this program is affected.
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
            try
            {
                var st = typeof(System.Net.Sockets.Socket);
                foreach (var n in new[] { "s_OSSupportsIPv6", "s_SupportsIPv6" })
                {
                    var f = st.GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    if (f != null) f.SetValue(null, false);
                }
            }
            catch { }
        }

        // ------------------------------------------------------------ launcher.json (version, servers)
        public static string GetText(string url, int timeout)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UA; req.Timeout = timeout;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var resp = req.GetResponse())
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
                        Notes = Str(d, "notes"), StatusUrl = Str(d, "status_url"), Page = Str(d, "page") ?? Repo + "/releases/tag/installer",
                    };
                    Version v; info.Version = Version.TryParse(Str(d, "version") ?? "", out v) ? v : new Version(0, 0);
                    object sv;
                    if (d.TryGetValue("servers", out sv) && sv is object[])
                        foreach (Dictionary<string, object> e in (object[])sv)
                            if (!string.IsNullOrEmpty(Str(e, "addr"))) info.Servers.Add(new ServerEntry { Id = Str(e, "id"), Name = Str(e, "name") ?? Str(e, "addr"), Addr = Str(e, "addr") });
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
                    o[kv.Key] = Str(e, "online") == "True" ? Str(e, "players") + "/" + Str(e, "max") + " players" : "offline";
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
            if (string.IsNullOrEmpty(info.Sha256) || FileSha(fresh, n => { }) != info.Sha256) { System.IO.File.Delete(fresh); throw new Exception("the downloaded launcher is damaged"); }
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
                                    var req = (HttpWebRequest)WebRequest.Create(urls[Math.Min(mySrc + (attempt - 1) / 4, urls.Count - 1)]);
                                    req.UserAgent = UA; req.Timeout = 30000; req.ReadWriteTimeout = 60000;
                                    req.AddRange(from, from + want - 1);
                                    var buf = new byte[want];
                                    int have = 0, r;
                                    using (var resp = (HttpWebResponse)req.GetResponse())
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
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UA; req.Timeout = 30000; req.ReadWriteTimeout = 60000; req.AllowAutoRedirect = true;
            if (have > 0) req.AddRange(have);
            using (var resp = (HttpWebResponse)req.GetResponse())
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

        public static void Extract(string gma, string outDir, Pack p, Action<long> progress, CancellationToken ct)
        {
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
            }
            var js = new JavaScriptSerializer();
            System.IO.File.WriteAllText(Path.Combine(outDir, "addon.json"),
                js.Serialize(new Dictionary<string, object> { { "title", p.Title }, { "type", "servercontent" }, { "tags", new string[0] }, { "ignore", new string[0] } }));
            System.IO.File.WriteAllText(Path.Combine(outDir, Marker),
                js.Serialize(new Dictionary<string, object> { { "id", p.Id }, { "ws", p.Ws }, { "sha256", p.Sha256 }, { "size", p.Size }, { "at", DateTime.UtcNow.ToString("s") } }));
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

        public static long FreeBytes(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace; } catch { return long.MaxValue; }
        }
    }

    class MainForm : Form
    {
        string gmod;
        List<Pack> packs = new List<Pack>();
        HashSet<string> workshop = new HashSet<string>();
        readonly ListView lv = new ListView();
        readonly Button bInstall = new Button(), bAll = new Button(), bRemove = new Button(), bRefresh = new Button(), bFolder = new Button(), bGame = new Button(), bCancel = new Button();
        readonly Button bPlay = new Button(), bImport = new Button(), bSelf = new Button();
        readonly ComboBox cbServer = new ComboBox();
        readonly LinkLabel foot = new LinkLabel();
        LauncherInfo info;
        readonly Dictionary<string, string> imported = new Dictionary<string, string>(); // pack id -> a .gma the user gave us
        readonly ProgressBar bar = new ProgressBar(), barAll = new ProgressBar();
        readonly Label msg = new Label(), head = new Label();
        CancellationTokenSource cts;
        bool busy;

        static readonly Color Pink = Color.FromArgb(255, 100, 178), Bg = Color.FromArgb(28, 22, 30), Panel = Color.FromArgb(40, 32, 44);

        public MainForm()
        {
            Text = "Distrust Online launcher " + Core.Version.ToString(3);
            ClientSize = new Size(900, 640); MinimumSize = new Size(760, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f); BackColor = Bg; ForeColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // play bar: server picker + Play (joins through Steam)
            cbServer.SetBounds(14, 14, 520, 30); cbServer.DropDownStyle = ComboBoxStyle.DropDownList; cbServer.FlatStyle = FlatStyle.Flat;
            cbServer.BackColor = Panel; cbServer.ForeColor = Color.White; cbServer.Font = new Font("Segoe UI", 11f);
            cbServer.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(cbServer);
            bPlay.Text = "PLAY"; bPlay.SetBounds(546, 10, 340, 40); bPlay.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bPlay.FlatStyle = FlatStyle.Flat; bPlay.FlatAppearance.BorderColor = Pink; bPlay.BackColor = Pink; bPlay.ForeColor = Color.Black;
            bPlay.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            Controls.Add(bPlay);
            bSelf.SetBounds(14, 58, 872, 30); bSelf.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bSelf.FlatStyle = FlatStyle.Flat; bSelf.FlatAppearance.BorderColor = Pink; bSelf.BackColor = Panel; bSelf.ForeColor = Pink; bSelf.Visible = false;
            Controls.Add(bSelf);

            head.Text = "Content packs: downloaded into Garry's Mod so you do not need the Steam Workshop. Packs you already get from the Workshop are skipped.\nDownloaded a .gma by hand? Drop it on this window (or press \"Import .gma...\"): a loose .gma in addons is not loaded by the game.";
            head.SetBounds(14, 96, 872, 40); head.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(head);

            lv.SetBounds(14, 140, 700, 396); lv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = true; lv.CheckBoxes = false; lv.HideSelection = false;
            lv.BackColor = Panel; lv.ForeColor = Color.White; lv.BorderStyle = BorderStyle.None;
            lv.Columns.Add("Pack", 380); lv.Columns.Add("Size", 90, HorizontalAlignment.Right); lv.Columns.Add("Status", 200);
            lv.SelectedIndexChanged += (s, e) => UpdateButtons();
            Controls.Add(lv);

            int y = 140;
            foreach (var t in new[] { Tuple.Create(bAll, "Install / update all"), Tuple.Create(bInstall, "Install selected"), Tuple.Create(bRemove, "Remove selected"), Tuple.Create(bImport, "Import .gma..."), Tuple.Create(bRefresh, "Check for updates"), Tuple.Create(bFolder, "Open addons folder"), Tuple.Create(bGame, "Game folder..."), Tuple.Create(bCancel, "Stop") })
            {
                var b = t.Item1; b.Text = t.Item2; b.SetBounds(726, y, 160, 36); b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Pink; b.BackColor = Panel; b.ForeColor = Color.White;
                Controls.Add(b); y += t.Item1 == bAll ? 54 : 44;
            }
            bAll.BackColor = Pink; bAll.ForeColor = Color.Black;
            bCancel.Visible = false;

            bar.SetBounds(14, 544, 872, 14); bar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(bar);
            barAll.SetBounds(14, 562, 872, 8); barAll.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(barAll);
            msg.SetBounds(14, 574, 872, 40); msg.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(msg);
            foot.Text = "Unofficial community launcher, not affiliated with Facepunch Studios or Valve. It starts the game through Steam and only writes to garrysmod\\addons. Open source (MIT): " + Core.Repo;
            foot.LinkArea = new LinkArea(foot.Text.Length - Core.Repo.Length, Core.Repo.Length);
            foot.LinkColor = Pink; foot.ActiveLinkColor = Color.White; foot.ForeColor = Color.Gray; foot.Font = new Font("Segoe UI", 8f);
            foot.SetBounds(14, 616, 872, 18); foot.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(foot);
            foot.LinkClicked += (s, e) => OpenUrl(Core.Repo);

            bPlay.Click += (s, e) => Play();
            bImport.Click += (s, e) => PickImport();
            bSelf.Click += (s, e) => UpdateSelf();
            AllowDrop = true; lv.AllowDrop = true;
            DragEventHandler enter = (s, e) => { e.Effect = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            DragEventHandler drop = (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) Import(f); };
            DragEnter += enter; DragDrop += drop; lv.DragEnter += enter; lv.DragDrop += drop;

            bInstall.Click += (s, e) => Run(lv.SelectedItems.Cast<ListViewItem>().Select(i => (Pack)i.Tag).ToList());
            bAll.Click += (s, e) => InstallAll();
            bRemove.Click += (s, e) => RemoveSelected();
            bRefresh.Click += (s, e) => { LoadList(); CheckLauncher(false); };
            bFolder.Click += (s, e) => { if (gmod != null) Process.Start("explorer.exe", "\"" + Path.Combine(gmod, "addons") + "\""); };
            bGame.Click += (s, e) => PickGame();
            bCancel.Click += (s, e) => { if (cts != null) cts.Cancel(); Say("Stopping... (what is downloaded is kept, it continues next time)"); };
            FormClosing += (s, e) => { if (busy && MessageBox.Show(this, "A download is running. Stop it and close? It continues next time.", "Close", MessageBoxButtons.YesNo) != DialogResult.Yes) e.Cancel = true; else if (cts != null) cts.Cancel(); };
            Shown += (s, e) =>
            {
                Core.CleanOldExe();
                gmod = LoadSavedGame() ?? Core.FindGmod();
                LoadList();
                CheckLauncher(true);
                if (gmod == null && MessageBox.Show(this, "Garry's Mod was not found automatically.\nPick its \"garrysmod\" folder now?\n(...\\steamapps\\common\\GarrysMod\\garrysmod)", "Find Garry's Mod", MessageBoxButtons.YesNo) == DialogResult.Yes) PickGame();
            };
        }

        static string CfgPath { get { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DTO-Installer"); Directory.CreateDirectory(d); return Path.Combine(d, "game.txt"); } }
        static string LoadSavedGame() { try { var g = File.ReadAllText(CfgPath).Trim(); return Directory.Exists(g) ? g : null; } catch { return null; } }

        void Say(string t) { if (InvokeRequired) { BeginInvoke(new Action(() => Say(t))); return; } msg.Text = t; }
        static string MB(long n) { return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.00") + " GB" : (n / (double)(1 << 20)).ToString("0.0") + " MB"; }

        string Status(Pack p)
        {
            var sha = Core.InstalledSha(gmod, p);
            if (sha != null) return sha == p.Sha256 ? "Installed" : "Update available";
            if (workshop.Contains(p.Ws)) return "From Workshop";
            if (Core.LooseInAddons(gmod, p)) return "Not loaded (loose .gma)";
            if (imported.ContainsKey(p.Id)) return "Not installed (imported .gma)";
            return "Not installed";
        }
        static bool Needs(string st) { return st.StartsWith("Not installed") || st == "Update available" || st.StartsWith("Not loaded"); }

        void LoadList()
        {
            if (gmod == null) { Say("Garry's Mod was not found. Press \"Game folder...\" and pick the garrysmod folder (...\\steamapps\\common\\GarrysMod\\garrysmod)."); UpdateButtons(); return; }
            Say("Loading the pack list ...");
            Task.Run(() =>
            {
                string err;
                var list = Core.FetchPacks(out err);
                var ws = Core.WorkshopIds();
                BeginInvoke(new Action(() =>
                {
                    workshop = ws;
                    if (list == null) { Say("Could not load the pack list: " + err + "\nCheck your internet connection and press Refresh."); return; }
                    packs = list; Fill();
                    int need = packs.Count(p => Needs(Status(p)));
                    int upd = packs.Count(p => Status(p) == "Update available");
                    bAll.Text = need > 0 ? "Install / update " + need : "Everything up to date";
                    Say("Game folder: " + gmod + "\n" + packs.Count + " packs: " + (need == 0 ? "everything is installed and up to date." :
                        need + " to install" + (upd > 0 ? " (" + upd + " updated)" : "") + ", " + MB(packs.Where(p => Needs(Status(p))).Sum(p => p.Size)) + "."));
                }));
            });
        }

        void Fill()
        {
            var keep = new HashSet<string>(lv.SelectedItems.Cast<ListViewItem>().Select(i => ((Pack)i.Tag).Id));
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (var p in packs)
            {
                var st = Status(p);
                var it = new ListViewItem(new[] { p.Title, MB(p.Size), st }) { Tag = p, UseItemStyleForSubItems = false };
                it.BackColor = Panel; it.ForeColor = Color.White;
                it.SubItems[1].BackColor = Panel; it.SubItems[1].ForeColor = Color.Gainsboro;
                it.SubItems[2].BackColor = Panel;
                it.SubItems[2].ForeColor = st == "Installed" || st == "From Workshop" ? Color.FromArgb(120, 220, 140) : Needs(st) ? Pink : Color.Gainsboro;
                it.Selected = keep.Contains(p.Id);
                lv.Items.Add(it);
            }
            lv.EndUpdate(); UpdateButtons();
        }

        void UpdateButtons()
        {
            bool ok = !busy && gmod != null;
            bInstall.Enabled = ok && lv.SelectedItems.Count > 0;
            bRemove.Enabled = ok && lv.SelectedItems.Cast<ListViewItem>().Any(i => Directory.Exists(Core.PackDir(gmod, (Pack)i.Tag)) || Core.LooseInAddons(gmod, (Pack)i.Tag));
            bAll.Enabled = ok && packs.Count > 0; bRefresh.Enabled = !busy; bGame.Enabled = !busy; bFolder.Enabled = gmod != null;
            bImport.Enabled = ok; bPlay.Enabled = !busy; bSelf.Enabled = !busy;
            bCancel.Visible = busy;
        }

        void PickGame()
        {
            using (var d = new FolderBrowserDialog { Description = "Pick the \"garrysmod\" folder (...\\steamapps\\common\\GarrysMod\\garrysmod)" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var g = d.SelectedPath;
                if (Directory.Exists(Path.Combine(g, "garrysmod"))) g = Path.Combine(g, "garrysmod");
                if (!File.Exists(Path.Combine(g, "..", "hl2.exe")) && !Directory.Exists(Path.Combine(g, "addons"))) { MessageBox.Show(this, "That is not the garrysmod folder."); return; }
                Directory.CreateDirectory(Path.Combine(g, "addons"));
                gmod = g; try { File.WriteAllText(CfgPath, g); } catch { }
                LoadList();
            }
        }

        void InstallAll()
        {
            var todo = packs.Where(p => Needs(Status(p))).ToList();
            if (todo.Count == 0) { Say("Everything is installed and up to date (or comes from the Workshop)."); return; }
            if (MessageBox.Show(this, "Download " + todo.Count + " pack(s), " + MB(todo.Sum(p => p.Size)) + " in total?", "Install everything missing", MessageBoxButtons.YesNo) == DialogResult.Yes) Run(todo);
        }

        void RemoveSelected()
        {
            var sel = lv.SelectedItems.Cast<ListViewItem>().Select(i => (Pack)i.Tag).ToList();
            if (MessageBox.Show(this, "Remove " + sel.Count + " pack(s) from Garry's Mod?", "Remove", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                foreach (var p in sel)
                {
                    Core.DeleteDir(Core.PackDir(gmod, p));
                    foreach (var g in Core.LooseGmas(gmod, p).Take(2)) if (File.Exists(g)) File.Delete(g);
                }
                Say("Removed " + sel.Count + " pack(s).");
            }
            catch (Exception e) { Say("Could not remove: " + e.Message + (GameRunning() ? "\nClose Garry's Mod first." : "")); }
            Fill();
        }

        static bool GameRunning() { return Process.GetProcessesByName("gmod").Length + Process.GetProcessesByName("hl2").Length > 0; }

        void Run(List<Pack> list, Action then = null)
        {
            if (list.Count == 0) { if (then != null) then(); return; }
            if (GameRunning() && MessageBox.Show(this, "Garry's Mod is running. New packs load the next time it starts, and updating a pack it has open can fail.\nContinue anyway?", "Garry's Mod is running", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            long need = list.Max(p => p.Size) * 2 + (256L << 20);
            if (Core.FreeBytes(gmod) < need) { MessageBox.Show(this, "Not enough free disk space: each pack needs about twice its size while it installs (" + MB(need) + " free needed)."); return; }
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
                    try { InstallOne(p, label, n => Progress(label, "Downloading", n, p.Size, b0 + n, total), ct); }
                    catch (OperationCanceledException) { break; }
                    catch (UnauthorizedAccessException) { failed.Add(p.Title + ": no permission to write to the game folder (run the installer as administrator)"); }
                    catch (Exception e) { failed.Add(p.Title + ": " + e.Message); }
                    before += p.Size;
                }
                BeginInvoke(new Action(() =>
                {
                    busy = false; Fill(); bar.Value = 0; barAll.Value = 0;
                    if (ct.IsCancellationRequested) Say("Stopped. Press Install again to continue where it stopped.");
                    else if (failed.Count > 0) Say("Some packs failed:\n" + string.Join("\n", failed.Take(3)) + (failed.Count > 3 ? "\n..." : ""));
                    else
                    {
                        Say("Done." + (then == null ? " Press PLAY (restart Garry's Mod first if it is open)." : ""));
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
                msg.Text = what + " " + label + "\n" + MB(done) + " / " + MB(size) + "   (all: " + MB(all) + " / " + MB(total) + ")";
            }));
        }
        int lastTick;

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
                        bSelf.Text = "Launcher " + i.Version.ToString(3) + " is available (you have " + Core.Version.ToString(3) + ")" + (string.IsNullOrEmpty(i.Notes) ? "" : ": " + i.Notes) + "  -  click to update";
                        bSelf.Visible = true;
                        if (startup && !busy && MessageBox.Show(this, "A new version of the launcher is available (" + i.Version.ToString(3) + ").\n" + (i.Notes ?? "") + "\n\nUpdate now?", "Launcher update", MessageBoxButtons.YesNo) == DialogResult.Yes) UpdateSelf();
                    }
                    else bSelf.Visible = false;
                }));
            });
        }

        void UpdateSelf()
        {
            if (info == null || busy) return;
            busy = true; cts = new CancellationTokenSource(); UpdateButtons();
            var ct = cts.Token;
            Task.Run(() =>
            {
                string err = null;
                try { Core.SelfUpdate(info, n => Progress("launcher " + info.Version.ToString(3), "Downloading", n, info.Size, n, info.Size), ct); }
                catch (UnauthorizedAccessException) { err = "no permission to replace the launcher here (move it out of Program Files, or download it again)"; }
                catch (Exception e) { err = e.Message; }
                BeginInvoke(new Action(() =>
                {
                    busy = false; UpdateButtons(); bar.Value = 0; barAll.Value = 0;
                    if (err != null)
                    {
                        Say("Launcher update failed: " + err);
                        if (MessageBox.Show(this, "The launcher could not update itself:\n" + err + "\n\nOpen the download page?", "Launcher update", MessageBoxButtons.YesNo) == DialogResult.Yes) OpenUrl(info.Page);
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
            if (sv == null) { Say("The server list could not be loaded yet. Press \"Check for updates\" and try again."); CheckLauncher(false); return; }
            SaveSetting("server", sv.Addr);
            Action go = () =>
            {
                if (GameRunning()) Say("Garry's Mod is already running: Steam asks it to join " + sv.Name + ".");
                else Say("Starting Garry's Mod through Steam and joining " + sv.Name + " ...");
                OpenUrl("steam://connect/" + sv.Addr);
            };
            var todo = gmod == null ? new List<Pack>() : packs.Where(p => Needs(Status(p))).ToList();
            if (todo.Count == 0) { go(); return; }
            var r = MessageBox.Show(this, todo.Count + " content pack(s) are missing or out of date (" + MB(todo.Sum(p => p.Size)) + ").\nWithout them some things show as errors or missing textures.\n\nYes = install them first, then play\nNo = play now", "Play", MessageBoxButtons.YesNoCancel);
            if (r == DialogResult.Yes) Run(todo, go);
            else if (r == DialogResult.No) go();
        }

        // ------------------------------------------------------------ manual .gma files
        void PickImport()
        {
            using (var d = new OpenFileDialog { Filter = "Garry's Mod addon (*.gma)|*.gma", Multiselect = true, Title = "Pick the .gma files you downloaded" })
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
            if (unknown.Count > 0) MessageBox.Show(this, "Not one of the server's packs (skipped):\n" + string.Join("\n", unknown.Take(8)), "Import .gma");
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
                if (Core.GmaMatches(c, p, n => Progress(label, "Checking " + Path.GetFileName(c), n, p.Size, 0, 0))) { src = c; break; }
            if (src != null)
            {
                var d0 = Core.PackDir(gmod, p);
                var f0 = d0 + ".new";
                Core.DeleteDir(f0);
                Core.Extract(src, f0, p, n => Progress(label, "Unpacking", n, p.Size, 0, 0), ct);
                Core.DeleteDir(d0);
                Directory.Move(f0, d0);
                // the loose copy in addons is never loaded by the game: remove it (a copy elsewhere is the user's, keep it)
                if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(src)).TrimEnd('\\'), Path.Combine(gmod, "addons").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) File.Delete(src);
                imported.Remove(p.Id);
                return;
            }
            var tmp = Path.Combine(Core.TempDir(gmod), p.Id + "_" + (p.Sha256.Length >= 8 ? p.Sha256.Substring(0, 8) : "x") + ".gma.part");
            Core.Download(p, tmp, dl, ct);
            if (p.Chunks.Count == 0 && !string.IsNullOrEmpty(p.Sha256))
            {
                var h = Core.FileSha(tmp, n => Progress(label, "Checking", n, p.Size, 0, 0));
                if (h != p.Sha256) { File.Delete(tmp); throw new Exception("the download is damaged, try again"); }
            }
            var dir = Core.PackDir(gmod, p);
            var fresh = dir + ".new";
            Core.DeleteDir(fresh);
            Core.Extract(tmp, fresh, p, n => Progress(label, "Unpacking", n, p.Size, 0, 0), ct);
            Core.DeleteDir(dir);
            Directory.Move(fresh, dir);
            File.Delete(tmp);
            var old = Core.OldGma(gmod, p);
            if (File.Exists(old)) File.Delete(old);
            foreach (var x in new[] { old + ".part", old + ".dl" }) if (File.Exists(x)) File.Delete(x);
        }
    }
}
