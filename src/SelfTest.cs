using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;
using System.IO.Compression;
using System.Windows;

public static class SelfTest {
    static List<string> results = new List<string>();
    static void Check(bool value, string name) { if (!value) throw new Exception("FAILED: " + name); results.Add("PASS " + name); }
    static void Reject(Action action, string name) { try { action(); } catch { results.Add("PASS " + name); return; } throw new Exception("FAILED: " + name); }
    static byte[] Serialize(PackRelease release) { using (var stream = new MemoryStream()) { new DataContractJsonSerializer(typeof(PackRelease)).WriteObject(stream,release); return stream.ToArray(); } }
    static byte[] Package(Dictionary<string,byte[]> files) {
        using (var stream = new MemoryStream()) {
            using (var zip = new ZipArchive(stream,ZipArchiveMode.Create,true)) foreach (var pair in files) {
                var entry = zip.CreateEntry(pair.Key.Replace('\\','/'));
                using (var output = entry.Open()) output.Write(pair.Value,0,pair.Value.Length);
            }
            return stream.ToArray();
        }
    }
    static void CheckUpdates(Dictionary<string,byte[]> payload) {
        var archive = Package(payload);
        var release = Updates.LocalFixture();
        release.PackageUrl = "https://github.com/PhoenixBodrov/CSGO/releases/download/v3.6/GameAndFeelCS2Configs.zip";
        release.Sha256 = Engine.Hash(archive);
        var manifest = Serialize(release);
        Check(Updates.Parse(manifest).Version == "3.6", "Release manifest accepts the version from GitHub");
        var fetch = Updates.Fetch;
        try {
            int calls = 0;
            Updates.Fetch = url => { calls++; if (url == Updates.ManifestUrl) return manifest; if (url == release.PackageUrl) return archive; throw new IOException("unexpected request"); };
            var checkedRelease = Updates.Check();
            Check(calls == 1, "Startup check fetches only the small manifest, not the config package");
            var loaded = Updates.GetPackage(checkedRelease);
            Check(calls == 2 && loaded.Count == payload.Count && payload.All(p=>loaded[p.Key].SequenceEqual(p.Value)), "Config package downloads on request and every payload hash is verified");
            Updates.Fetch = url => { throw new IOException("offline"); };
            Reject(()=>Updates.Check(),"Offline check reports failure instead of installing an embedded old version");
        } finally { Updates.Fetch = fetch; }
        foreach (var invalid in new[] {"version","url","hash","duplicate","path","size","schema"}) {
            var copy = Updates.Parse(manifest);
            if (invalid == "version") copy.Version = "3.6\nInjected text";
            if (invalid == "url") copy.PackageUrl = "https://example.com/GameAndFeelCS2Configs.zip";
            if (invalid == "hash") copy.Sha256 = "bad";
            if (invalid == "duplicate") copy.Files.Add(copy.Files[0]);
            if (invalid == "path") copy.Files[0].Name = "../autoexec.cfg";
            if (invalid == "size") copy.Files[0].Size = 8192;
            if (invalid == "schema") copy.Schema = 2;
            Reject(()=>Updates.Parse(Serialize(copy)),"Reject manifest with invalid " + invalid);
        }
        var tampered = (byte[])archive.Clone(); tampered[0] ^= 1;
        Reject(()=>Updates.ReadPackage(release,tampered),"Tampered archive is rejected before config writes");
        var missing = payload.Where(p=>p.Key != @"cfg\fenix_spike.cfg").ToDictionary(p=>p.Key,p=>p.Value);
        var incomplete = Package(missing); var incompleteRelease = Updates.Parse(manifest); incompleteRelease.Sha256 = Engine.Hash(incomplete);
        Reject(()=>Updates.ReadPackage(incompleteRelease,incomplete),"Incomplete archive is rejected even when its archive hash matches");
        var unexpected = new Dictionary<string,byte[]>(payload); unexpected.Add("../autoexec.cfg",new byte[0]);
        var malicious = Package(unexpected); var maliciousRelease = Updates.Parse(manifest); maliciousRelease.Sha256 = Engine.Hash(malicious);
        Reject(()=>Updates.ReadPackage(maliciousRelease,malicious),"Unexpected or traversing archive entries are rejected");
        var changed = new Dictionary<string,byte[]>(payload); changed[@"cfg\fenix_spike.cfg"] = Engine.Utf8.GetBytes("bad payload");
        var wrongFile = Package(changed); var wrongRelease = Updates.Parse(manifest); wrongRelease.Sha256 = Engine.Hash(wrongFile);
        Reject(()=>Updates.ReadPackage(wrongRelease,wrongFile),"Individual config corruption is rejected even with a matching archive hash");
    }
    public static void Run(string root) {
        root = Path.GetFullPath(root); Directory.CreateDirectory(root);
        Engine.TestMode = true;
        Engine.LegacyHome = Path.Combine(root,"legacy app data");
        string lib = Path.Combine(root,"Ð‘Ð¸Ð±Ð»Ð¸Ð¾Ñ‚ÐµÐºÐ° O'Brien Steam");
        string game = Path.Combine(lib,"steamapps","common","Counter-Strike Global Offensive","game");
        string cfg = Path.Combine(game,"csgo","cfg");
        Directory.CreateDirectory(cfg); Directory.CreateDirectory(Path.Combine(game,"bin","win64"));
        File.WriteAllBytes(Path.Combine(game,"bin","win64","cs2.exe"),new byte[0]);
        Check(Engine.Resolve(lib).Single() == cfg,"Steam library detection with spaces, apostrophe and Cyrillic");
        Check(Engine.Resolve(Path.GetDirectoryName(game)).Single() == cfg,"Game root detection");
        Check(Engine.Resolve(Path.Combine(lib,"steamapps")).Single() == cfg,"Steamapps folder detection");
        Check(Engine.Resolve(cfg).Single() == cfg,"Direct cfg detection");
        Check(Engine.Resolve(root).Count == 0,"Invalid folder rejected");
        string steam = Path.Combine(root,"Steam"); Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
        File.WriteAllBytes(Path.Combine(steam,"steam.exe"),new byte[0]);
        File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),"\"libraryfolders\" { \"1\" { \"path\" \"" + lib.Replace("\\","\\\\") + "\" } }");
        Check(Engine.Resolve(steam).Single() == cfg,"Secondary Steam library discovery");
        Check(Engine.IsSteamFolder(steam) && Engine.GamesFromSteam(steam).Single() == cfg,"Steam folder finds CS2 on a different library drive or folder");
        Check(Engine.GamesFromSteam(cfg).Count == 0 && Engine.GamesFromSteam(Path.GetDirectoryName(game)).Count == 0,"User selection rejects CS2 folders");
        Check(Engine.GamesFromSteam(lib).Count == 0,"User selection rejects a library folder without Steam.exe");
        File.WriteAllText(Path.Combine(lib,"steamapps","appmanifest_730.acf"),"\"AppState\" { \"installdir\" \"Counter-Strike Global Offensive\" }");
        Check(Engine.Resolve(steam).Single() == cfg,"App manifest discovery");
        var payload = Engine.Payload(); Check(payload.Count == 14 && payload.ContainsKey(@"cfg\fenix_spike.cfg"),"Complete embedded version 3.6 payload with spike capture");
        CheckUpdates(payload);
        string core = Encoding.UTF8.GetString(payload[@"cfg\fenix_1.cfg"]);
        Check(core.Contains("alias \"eco_zero\" \"bot_eco_limit 0;") && core.Contains("alias \"eco_20\" \"bot_eco_limit 20000;") && core.Contains("alias \"eco_status\" \"bot_eco_limit\""),"Console bot economy aliases use native variables");
        byte[] auto = new byte[] {239,187,191}.Concat(Encoding.UTF8.GetBytes("// My original config\r\nbind x +jump\r\n")).ToArray();
        string autoPath = Path.Combine(cfg,"autoexec.cfg"), hookPath = Path.Combine(cfg,Engine.Hooks[0]);
        byte[] hook = Encoding.UTF8.GetBytes("// preserve my server rules\r\nmp_freezetime 8\r\n");
        File.WriteAllBytes(autoPath,auto); File.WriteAllBytes(hookPath,hook);
        string old = Path.Combine(cfg,"fenix_cs3.2.cfg"); byte[] oldBytes = Encoding.UTF8.GetBytes("my original version"); File.WriteAllBytes(old,oldBytes);
        string unrelated = Path.Combine(cfg,"untouched.cfg"); File.WriteAllText(unrelated,"keep me");
        Engine.Install(cfg,(v,t)=>{});
        Check(payload.Where(p=>p.Key.StartsWith(@"cfg\")).All(p=>File.ReadAllBytes(Path.Combine(cfg,Path.GetFileName(p.Key))).SequenceEqual(p.Value)),"All fourteen game configs installed byte for byte");
        Check(File.ReadAllBytes(autoPath).Take(auto.Length).SequenceEqual(auto),"Existing autoexec including BOM preserved");
        Check(File.ReadAllBytes(hookPath).Take(hook.Length).SequenceEqual(hook),"Existing server rules preserved");
        Check(Engine.Hooks.All(h=>File.ReadAllText(Path.Combine(cfg,h)).Contains("fenix_apply")),"Five map activation hooks");
        Check(!Directory.Exists(Engine.LegacyHome),"Fresh install creates no AppData app or executable");
        Check(Engine.Load().Files.All(f => f.Path.StartsWith(cfg + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && f.Path.EndsWith(".cfg",StringComparison.OrdinalIgnoreCase)),"Fresh install only changes game config files");
        Check(payload.Keys.All(k=>k.EndsWith(".cfg",StringComparison.OrdinalIgnoreCase)),"Embedded package contains only native CFG files");
        File.AppendAllText(autoPath,"// user edited later");
        Reject(()=>Engine.Restore(true),"Restore preserves files edited after install");
        Check(File.ReadAllText(autoPath).Contains("user edited later"),"Conflict causes no destructive restore");
        File.WriteAllBytes(autoPath,Engine.Append(auto,"exec fenix\r\nfenix_apply"));
        Engine.Restore(true);
        Check(File.ReadAllBytes(autoPath).SequenceEqual(auto) && File.ReadAllBytes(hookPath).SequenceEqual(hook) && File.ReadAllBytes(old).SequenceEqual(oldBytes),"Byte exact restoration of all replaced originals");
        Check(!File.Exists(Path.Combine(cfg,"fenix.cfg")) && !File.Exists(Path.Combine(cfg,Engine.Hooks[1])),"New pack files removed on restore");
        Check(File.ReadAllText(unrelated) == "keep me","Unrelated files untouched");
        Engine.Install(cfg,(v,t)=>{});
        Check(Updates.Matches(cfg,Updates.LocalFixture()),"Installed file hashes and hooks match the release");
        var firstReceipt = File.ReadAllBytes(Engine.ReceiptPath);
        var firstAuto = File.ReadAllBytes(autoPath);
        var firstWrite = File.GetLastWriteTimeUtc(Path.Combine(cfg,"fenix.cfg"));
        Engine.Install(cfg,(v,t)=>{});
        Check(Engine.LastChangedFiles == 0 && File.ReadAllBytes(Engine.ReceiptPath).SequenceEqual(firstReceipt) && File.GetLastWriteTimeUtc(Path.Combine(cfg,"fenix.cfg")) == firstWrite,"Identical install skips every file and creates no new receipt or backup");
        Check(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(autoPath),"FENIX BEGIN").Count == 1,"Repeated patch retains one managed startup block");
        Engine.SelectedPayload = new Dictionary<string,byte[]>(payload);
        Engine.SelectedPayload[@"cfg\fenix_spike.cfg"] = Engine.Utf8.GetBytes("echo changed release\r\n");
        Engine.Install(cfg,(v,t)=>{});
        Check(Engine.LastChangedFiles == 1 && Engine.Load().Files.Count == 1 && Engine.Load().Files[0].Path == Path.Combine(cfg,"fenix_spike.cfg"),"A newer package writes only its changed config and leaves other files alone");
        Engine.Restore(true);
        Engine.SelectedPayload = null;
        Check(File.ReadAllBytes(autoPath).SequenceEqual(firstAuto),"Restoring a patch restores previous configs");
        Engine.Restore(true);
        Check(Engine.Load() == null && File.ReadAllBytes(autoPath).SequenceEqual(auto),"Second restore returns to original files");
        File.WriteAllText(autoPath,"// >>> FENIX BEGIN\r\nexec old\r\n// <<< FENIX END");
        Engine.Install(cfg,(v,t)=>{});
        Check(!File.ReadAllText(autoPath).Contains("exec old"),"Old managed loading block replaced without requiring any app");
        Engine.Restore(true);
        File.WriteAllBytes(autoPath,auto);
        File.WriteAllBytes(autoPath,Encoding.Unicode.GetBytes("exec myconfig"));
        Reject(()=>Engine.Install(cfg,(v,t)=>{}),"UTF16 config safely rejected");
        File.WriteAllBytes(autoPath,auto);
        using(var locked = new FileStream(hookPath,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            Reject(()=>Engine.Install(cfg,(v,t)=>{}),"Locked game file triggers automatic rollback");
        }
        // A locked original remains readable, so rollback can restore all earlier mutations.
        if (Engine.Load() != null) Engine.Restore(false);
        Check(File.ReadAllBytes(autoPath).SequenceEqual(auto) && File.ReadAllBytes(old).SequenceEqual(oldBytes),"Failure rollback preserves originals");
        // A prior installer is migrated without installing or running its app.
        Directory.CreateDirectory(Path.Combine(Engine.LegacyHome,"pack"));
        string legacyPanel = Path.Combine(Engine.LegacyHome,"pack","FenixControl.ps1");
        byte[] legacyBytes = Encoding.UTF8.GetBytes("# old panel"); File.WriteAllBytes(legacyPanel,legacyBytes);
        var legacyReceipt = new Receipt {Cfg = cfg, State = "installed"};
        legacyReceipt.Files.Add(new SavedFile {Path = legacyPanel, InstalledHash = Engine.Hash(legacyBytes)});
        string oldReceiptPath = Path.Combine(Engine.LegacyHome,"install.json");
        using (var stream = File.Create(oldReceiptPath)) new DataContractJsonSerializer(typeof(Receipt)).WriteObject(stream, legacyReceipt);
        Engine.Install(cfg,(v,t)=>{});
        Check(!File.Exists(legacyPanel) && !File.Exists(oldReceiptPath),"Old managed launcher removed after verified configs installed");
        Check(Engine.Load().Files.Where(f=>f.Removed).All(f=>File.Exists(f.Backup)),"Removed launcher files retained as recovery data");
        Engine.Restore(true);
        Check(File.ReadAllBytes(legacyPanel).SequenceEqual(legacyBytes) && File.Exists(oldReceiptPath),"Restoration recovers the previous launcher during migration rollback");
        File.AppendAllText(legacyPanel,"# user change");
        Reject(()=>Engine.Install(cfg,(v,t)=>{}),"Edited legacy launcher preserved before any config changes");
        Check(File.ReadAllBytes(autoPath).SequenceEqual(auto),"Failed migration preflight leaves game configs intact");
        File.WriteAllBytes(legacyPanel,legacyBytes);
        var app = new Application();
        var window = new SetupWindow(false); window.Preview(Path.Combine(root,"installer preview.png"),steam);
        var future = Updates.LocalFixture(); future.Version = "9.9"; window.SetLatest(future);
        Check(((System.Windows.Controls.TextBlock)((FrameworkElement)window.Content).FindName("VersionText")).Text == "CS2 Pack  9.9" && !SetupWindow.Layout.Contains("3.6"),"Universal installer displays the server version instead of a fixed pack version");
        window.SetLatest(Updates.LocalFixture());
        var logUi = (FrameworkElement)window.Content;
        var logButton = (System.Windows.Controls.Button)logUi.FindName("OpenLogsButton");
        var selectedLogs = new List<string>(); window.FileSelector = file => selectedLogs.Add(file);
        Check(logButton.IsEnabled && Engine.Load() == null,"Open logs is available before installation");
        string gameFolder = Path.GetDirectoryName(cfg), consoleLog = Path.Combine(gameFolder,"console.log");
        window.SelectConsoleLog();
        Check(selectedLogs.Count == 0 && !Directory.Exists(Path.Combine(gameFolder,"logs")),"Missing console.log does not open the game folder or create replacement logs");
        Check(((System.Windows.Controls.TextBlock)logUi.FindName("Message")).Text.Contains("-condebug"),"Missing console.log explains the required Steam launch option and restart");
        File.WriteAllText(consoleLog,"network status output");
        File.WriteAllText(Path.Combine(gameFolder,"condump00.log"),"not the requested file");
        var gameFiles = Directory.GetFiles(gameFolder);
        window.SelectConsoleLog();
        Check(selectedLogs.SequenceEqual(new[] {consoleLog}),"Open logs selects the actual console.log in the Steam resolved CS2 library");
        Check(File.ReadAllText(consoleLog) == "network status output" && Directory.GetFiles(gameFolder).SequenceEqual(gameFiles) && !Directory.Exists(Path.Combine(gameFolder,"logs")),"Selecting the log neither copies nor modifies files and creates no export folder");
        selectedLogs.Clear();
        using (var activeLog = new FileStream(consoleLog,FileMode.Open,FileAccess.Write,FileShare.None))
            window.SelectConsoleLog();
        Check(selectedLogs.SequenceEqual(new[] {consoleLog}),"Open logs can select console.log while the game holds it open without reading the file");
        var folderInput = (System.Windows.Controls.TextBox)logUi.FindName("FolderInput");
        folderInput.Text = root;
        Check(!logButton.IsEnabled,"Open logs is disabled for an invalid Steam selection");
        Reject(()=>window.SelectConsoleLog(),"Invalid log selection cannot open an unrelated folder");
        folderInput.Text = steam;
        Check(File.Exists(Path.Combine(root,"installer preview.png")),"WPF layout rendered without opening a desktop window");
        window.Preview(Path.Combine(root,"compact preview.png"),steam,780,500);
        Check(File.Exists(Path.Combine(root,"compact preview.png")),"Compact layout rendered for smaller displays");
        window.Preview(Path.Combine(root,"short preview.png"),steam,780,450);
        window.ReportInstalled(true);
        var ui = (FrameworkElement)window.Content;
        Check(((System.Windows.Controls.TextBlock)ui.FindName("Heading")).Text == "Patched" && ((System.Windows.Controls.Button)ui.FindName("InstallButton")).Content.ToString() == "Patched", "Successful patch has a distinct heading and button");
        Check(!((System.Windows.Controls.Button)ui.FindName("InstallButton")).IsEnabled && ((System.Windows.Controls.TextBlock)ui.FindName("Message")).Text == "Version 3.6 configs written and verified.", "Completed patch remains visible and prevents another accidental click");
        selectedLogs.Clear(); window.SelectConsoleLog();
        Check(logButton.IsEnabled && selectedLogs.SequenceEqual(new[] {consoleLog}) && ((System.Windows.Controls.TextBlock)ui.FindName("Heading")).Text == "Patched" && ((System.Windows.Controls.TextBlock)ui.FindName("Message")).Text == "Version 3.6 configs written and verified.", "Open logs stays available after patch completion and preserves success feedback");
        window.Preview(Path.Combine(root,"patched preview.png"),steam);
        window.ReportInstalled(false);
        Check(((System.Windows.Controls.TextBlock)ui.FindName("Heading")).Text == "Installed", "Fresh installation reports Installed");
        Engine.Install(cfg,(v,t)=>{}); window.SetLatest(Updates.LocalFixture());
        Check(!((System.Windows.Controls.Button)ui.FindName("InstallButton")).IsEnabled && ((System.Windows.Controls.TextBlock)ui.FindName("Heading")).Text == "Up to date", "Matching installed files show Up to date and disable redundant installation");
        window.Preview(Path.Combine(root,"up to date preview.png"),steam);
        byte[] beforeChange = File.ReadAllBytes(Path.Combine(cfg,"fenix_spike.cfg"));
        File.AppendAllText(Path.Combine(cfg,"fenix_spike.cfg"),"\r\necho changed file"); window.SetLatest(Updates.LocalFixture());
        Check(((System.Windows.Controls.Button)ui.FindName("InstallButton")).IsEnabled && ((System.Windows.Controls.Button)ui.FindName("InstallButton")).Content.ToString() == "Download update", "Changed config enables Download update even when the displayed pack version is unchanged");
        window.Preview(Path.Combine(root,"update available preview.png"),steam);
        File.WriteAllBytes(Path.Combine(cfg,"fenix_spike.cfg"),beforeChange); Engine.Restore(true);
        window.Close();
        File.WriteAllLines(Path.Combine(root,"test results.txt"),results);
    }
}
