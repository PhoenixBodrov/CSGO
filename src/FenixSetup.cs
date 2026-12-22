using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO.Compression;

[assembly: AssemblyTitle("Game and Feel CS2 Setup")]
[assembly: AssemblyProduct("Game and Feel")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

[DataContract] public class SavedFile {
    [DataMember] public string Path;
    [DataMember] public bool Existed;
    [DataMember] public string Backup;
    [DataMember] public string InstalledHash;
    [DataMember] public bool Removed;
}
[DataContract] public class Receipt {
    [DataMember] public string Cfg;
    [DataMember] public string Steam;
    [DataMember] public string State;
    [DataMember] public string BackupRoot;
    [DataMember] public string Version;
    [DataMember] public List<SavedFile> Files = new List<SavedFile>();
}

public static class Engine {
    public static readonly string[] Hooks = {"gamemode_competitive_server.cfg", "gamemode_competitive2v2_server.cfg", "gamemode_casual_server.cfg", "gamemode_custom_server.cfg", "gamemode_deathmatch_server.cfg"};
    public static string Home;
    public static string LegacyHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FENIX", "3.3");
    public static string ReceiptPath { get { return Path.Combine(Home, "install.json"); } }
    public static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    public static bool TestMode;
    public static Dictionary<string,byte[]> SelectedPayload;
    public static string SelectedVersion = "3.6";
    public static int LastChangedFiles;
    public static string Hash(byte[] bytes) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-", ""); }
    public static void SafePath(string path) {
        string p = Path.GetFullPath(path);
        while (!String.IsNullOrEmpty(p)) {
            if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("This folder contains a link or junction. Choose the actual folder instead.");
            p = Path.GetDirectoryName(p);
        }
    }
    public static string Validate(string cfg) {
        cfg = Path.GetFullPath(cfg).TrimEnd(Path.DirectorySeparatorChar);
        if (!Directory.Exists(cfg) || !String.Equals(Path.GetFileName(cfg), "cfg", StringComparison.OrdinalIgnoreCase))
            throw new IOException("The CS2 installation found through Steam is incomplete. Check the game in Steam.");
        string csgo = Path.GetDirectoryName(cfg), game = Path.GetDirectoryName(csgo);
        if (!String.Equals(Path.GetFileName(csgo), "csgo", StringComparison.OrdinalIgnoreCase) ||
            !String.Equals(Path.GetFileName(game), "game", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(Path.Combine(game, "bin", "win64", "cs2.exe")))
            throw new IOException("No Counter Strike 2 installation found here. Install CS2 in Steam first.");
        SafePath(cfg);
        return cfg;
    }
    static IEnumerable<string> Libraries(string root) {
        yield return root;
        string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) vdf = Path.Combine(root, "config", "libraryfolders.vdf");
        string text = "";
        try { if (File.Exists(vdf)) text = File.ReadAllText(vdf); } catch { }
        foreach (Match m in Regex.Matches(text, "\"(?:path|[0-9]+)\"\\s*\"([^\"]+)\"")) {
            string value = m.Groups[1].Value.Replace(@"\\", @"\");
            if (Path.IsPathRooted(value)) yield return value;
        }
    }
    public static List<string> Resolve(string selected) {
        var found = new List<string>();
        if (String.IsNullOrWhiteSpace(selected)) return found;
        string root;
        try { root = Path.GetFullPath(selected.Trim().Trim('"')); } catch { return found; }
        var candidates = new List<string> {root, Path.Combine(root, "cfg"), Path.Combine(root, "csgo", "cfg"), Path.Combine(root, "game", "csgo", "cfg")};
        if (String.Equals(Path.GetFileName(root), "steamapps", StringComparison.OrdinalIgnoreCase)) root = Path.GetDirectoryName(root);
        foreach (string lib in Libraries(root)) {
            string name = "Counter-Strike Global Offensive";
            try {
                string manifest = Path.Combine(lib, "steamapps", "appmanifest_730.acf");
                if (File.Exists(manifest)) {
                    Match m = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s*\"([^\"]+)\"");
                    if (m.Success && Path.GetFileName(m.Groups[1].Value) == m.Groups[1].Value) name = m.Groups[1].Value;
                }
            } catch { }
            candidates.Add(Path.Combine(lib, "steamapps", "common", name, "game", "csgo", "cfg"));
        }
        foreach (string candidate in candidates) {
            try { string valid = Validate(candidate); if (!found.Contains(valid, StringComparer.OrdinalIgnoreCase)) found.Add(valid); } catch { }
        }
        return found;
    }
    public static bool IsSteamFolder(string selected) {
        if (String.IsNullOrWhiteSpace(selected)) return false;
        try {
            string root = Path.GetFullPath(selected.Trim().Trim('"'));
            SafePath(root);
            return Directory.Exists(root) && File.Exists(Path.Combine(root, "steam.exe"));
        } catch { return false; }
    }
    public static List<string> GamesFromSteam(string selected) {
        return IsSteamFolder(selected) ? Resolve(selected) : new List<string>();
    }
    public static string ConsoleLogPath(string cfg) {
        string gameFolder = Path.GetDirectoryName(Validate(cfg));
        string file = Path.Combine(gameFolder, "console.log");
        SafePath(file);
        return file;
    }
    public static string LibraryFor(string cfg) {
        string path = cfg;
        for (int i = 0; i < 6; i++) path = Path.GetDirectoryName(path);
        return path;
    }
    public static List<string> DetectSteam() {
        var roots = new List<string>();
        foreach (string key in new[] {@"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"})
            foreach (string name in new[] {"SteamPath", "InstallPath"}) {
                try { var p = Registry.GetValue(key, name, null) as string; if (!String.IsNullOrWhiteSpace(p)) roots.Add(p); } catch { }
            }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        foreach (DriveInfo d in DriveInfo.GetDrives()) {
            try { if (d.IsReady && d.DriveType == DriveType.Fixed) foreach (string tail in new[] {"Steam", "SteamLibrary", @"Games\Steam"}) roots.Add(Path.Combine(d.RootDirectory.FullName, tail)); } catch { }
        }
        return roots.Where(IsSteamFolder).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    public static void SelectGame(string cfg) {
        Home = Path.Combine(Validate(cfg), "gameandfeel_backup");
    }
    public static Dictionary<string, byte[]> Payload() {
        if (SelectedPayload != null) return SelectedPayload;
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read)) {
            foreach (var e in zip.Entries) {
                string name = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                if (name.EndsWith(Path.DirectorySeparatorChar.ToString())) continue;
                if (!name.StartsWith(@"cfg\") || Path.IsPathRooted(name) || name.Split(Path.DirectorySeparatorChar).Any(v => v == ".." || v == ".") || name.Contains(":"))
                    throw new IOException("Invalid config package path.");
                using (var input = e.Open()) using (var output = new MemoryStream()) { input.CopyTo(output); files.Add(name, output.ToArray()); }
            }
        }
        if (files.Count != 14 || !files.ContainsKey(@"cfg\fenix.cfg") || !files.ContainsKey(@"cfg\fenix_8.cfg") || !files.ContainsKey(@"cfg\fenix_bot_reset.cfg") || !files.ContainsKey(@"cfg\fenix_spike.cfg"))
            throw new IOException("The config package is incomplete.");
        return files;
    }
    public static Receipt Load() {
        if (String.IsNullOrEmpty(Home) || !File.Exists(ReceiptPath)) return null;
        using (var s = File.OpenRead(ReceiptPath)) return (Receipt)new DataContractJsonSerializer(typeof(Receipt)).ReadObject(s);
    }
    static void Save(Receipt r) {
        string tmp = ReceiptPath + ".tmp";
        using (var s = File.Create(tmp)) new DataContractJsonSerializer(typeof(Receipt)).WriteObject(s, r);
        if (File.Exists(ReceiptPath)) File.Replace(tmp, ReceiptPath, null); else File.Move(tmp, ReceiptPath);
    }
    static void Put(string path, byte[] bytes) {
        SafePath(path);
        string tmp = path + ".gf_" + Guid.NewGuid().ToString("N");
        try {
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        } finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    static void Track(Receipt r, string path, byte[] bytes) {
        SafePath(path);
        var f = new SavedFile {Path = path, Existed = File.Exists(path), Backup = Path.Combine(r.BackupRoot, r.Files.Count.ToString("D3") + ".bak"), InstalledHash = bytes == null ? null : Hash(bytes), Removed = bytes == null};
        if (f.Existed) File.Copy(path, f.Backup, false);
        r.Files.Add(f); Save(r);
        if (bytes == null) { if (f.Existed) File.Delete(path); }
        else {
            Put(path, bytes);
            if (Hash(File.ReadAllBytes(path)) != f.InstalledHash) throw new IOException("Verification failed: " + Path.GetFileName(path));
        }
    }
    public static byte[] Append(byte[] original, string body) {
        return original.Concat(Utf8.GetBytes("\r\n// >>> FENIX BEGIN\r\n" + body + "\r\n// <<< FENIX END\r\n")).ToArray();
    }
    public static byte[] PatchHook(byte[] original, string body) {
        if (original.Any(b => b == 0)) throw new IOException("A config uses UTF16 encoding. Convert it to UTF8 before installing.");
        string text = Utf8.GetString(original);
        string wanted = "// >>> FENIX BEGIN\r\n" + body + "\r\n// <<< FENIX END\r\n";
        if (text.Contains(wanted) && Regex.Matches(text,@"//\s*>>>\s*FENIX BEGIN").Count == 1 && !text.Contains("FENIX BUILD")) return original;
        // Replace only managed sections. Preserve every other byte and existing player text.
        text = Regex.Replace(text, @"//\s*>>>\s*FENIX BEGIN[^\r\n]*.*?//\s*<<<\s*FENIX END[^\r\n]*(?:\r?\n)?", "", RegexOptions.Singleline);
        text = Regex.Replace(text, @"//\s*>>>\s*FENIX BUILD[^\r\n]*.*?//\s*<<<\s*FENIX BUILD\s*<<<[^\r\n]*(?:\r?\n)?", "", RegexOptions.Singleline);
        return Append(Utf8.GetBytes(text), body);
    }
    public static string Install(string cfg, Action<int,string> progress, string steamFolder = null) {
        cfg = Validate(cfg); SelectGame(cfg);
        if (!TestMode && Process.GetProcessesByName("cs2").Length > 0) throw new IOException("Close CS2 before installing.");
        SafePath(Home);
        var previous = Load();
        if (previous != null && previous.State != "installed") throw new IOException("Restore the interrupted installation before trying again.");
        var changes = new Dictionary<string,byte[]>();
        foreach (var pair in Payload()) {
            string path = Path.Combine(cfg,Path.GetFileName(pair.Key)); SafePath(path);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(pair.Value)) changes.Add(path,pair.Value);
        }
        foreach (string name in Hooks.Concat(new[] {"autoexec.cfg"})) {
            string path = Path.Combine(cfg, name);
            byte[] original = File.Exists(path) ? File.ReadAllBytes(path) : new byte[0];
            byte[] patched = PatchHook(original,"exec fenix\r\nfenix_apply");
            if (!patched.SequenceEqual(original)) changes.Add(path,patched);
        }
        // Migrate only the previous installer's own known, unchanged launcher files.
        var obsolete = new List<string>();
        string legacyReceipt = Path.Combine(LegacyHome, "install.json");
        if (File.Exists(legacyReceipt)) {
            Receipt old;
            using (var stream = File.OpenRead(legacyReceipt)) old = (Receipt)new DataContractJsonSerializer(typeof(Receipt)).ReadObject(stream);
            if (String.Equals(old.Cfg, cfg, StringComparison.OrdinalIgnoreCase)) {
                string pack = Path.Combine(LegacyHome, "pack") + Path.DirectorySeparatorChar;
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var allowed = new[] {Path.Combine(LegacyHome,"FENIX Setup.exe"), Path.Combine(desktop,"Game and Feel CS2 Pack 3.3.lnk"), Path.Combine(desktop,"FENIX 3.3.lnk")};
                foreach (var f in old.Files) {
                    string path = Path.GetFullPath(f.Path);
                    if (!path.StartsWith(pack, StringComparison.OrdinalIgnoreCase) && !allowed.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(path)) continue;
                    if (Hash(File.ReadAllBytes(path)) != f.InstalledHash) throw new IOException("A file in the old launcher was edited. It was preserved: " + path);
                    obsolete.Add(path);
                }
                obsolete.Add(legacyReceipt);
            }
        }
        foreach (string path in changes.Keys.Concat(obsolete)) SafePath(path);
        LastChangedFiles = changes.Count + obsolete.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (LastChangedFiles == 0) { progress(100,"Up to date"); return cfg; }
        Directory.CreateDirectory(Home);
        string backupRoot = Path.Combine(Home, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(backupRoot);
        if (previous != null) File.Copy(ReceiptPath, Path.Combine(backupRoot,"previous receipt.json"));
        var r = new Receipt {Cfg = cfg, Steam = steamFolder, State = "installing", BackupRoot = backupRoot, Version = SelectedVersion}; Save(r);
        try {
            int n = 0;
            foreach (var change in changes) {
                Track(r, change.Key, change.Value);
                progress(10 + (++n * 70 / changes.Count), "Installing configs");
            }
            foreach (string oldFile in obsolete.Distinct(StringComparer.OrdinalIgnoreCase)) Track(r, oldFile, null);
            r.State = "installed"; Save(r); progress(100,"Installed"); return cfg;
        } catch { try { Restore(false); } catch { } throw; }
    }
    public static void Restore(bool check) {
        if (!TestMode && Process.GetProcessesByName("cs2").Length > 0) throw new IOException("Close CS2 before restoring.");
        var r = Load(); if (r == null) throw new IOException("No saved installation for this game.");
        SafePath(Home); check = check && r.State == "installed";
        foreach (var f in r.Files) {
            SafePath(f.Path); SafePath(f.Backup);
            if (f.Existed && !File.Exists(f.Backup)) throw new IOException("A recovery file is missing. Nothing was restored.");
            if (check && File.Exists(f.Path) && (f.Removed || Hash(File.ReadAllBytes(f.Path)) != f.InstalledHash))
                throw new IOException("A newer file was preserved: " + f.Path + "\nSaved backups: " + r.BackupRoot);
        }
        foreach (var f in r.Files.AsEnumerable().Reverse()) {
            if (f.Existed) {
                byte[] original = File.ReadAllBytes(f.Backup);
                if (!File.Exists(f.Path) || !File.ReadAllBytes(f.Path).SequenceEqual(original)) Put(f.Path,original);
            } else if (File.Exists(f.Path)) File.Delete(f.Path);
        }
        File.Move(ReceiptPath, Path.Combine(r.BackupRoot,"restored receipt.json"));
        string previous = Path.Combine(r.BackupRoot,"previous receipt.json");
        if (File.Exists(previous)) File.Copy(previous,ReceiptPath);
    }
}

public class GameLocation {
    public string Cfg;
    public override string ToString() { return "CS2 library: " + Engine.LibraryFor(Cfg); }
}

public class SetupWindow : Window {
    public static string Layout {
        get {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Installer.xaml"))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }
    }
    TextBox input; TextBlock pathStatus, message, heading, gameNotice; Button install, restore, browse, openLogs; ProgressBar progress; ComboBox games;
    bool busy, refreshingLocations, checking;
    PackRelease latest;
    public SetupWindow(bool detect) {
        Title = "Game and Feel CS2 Setup";
        Width = Math.Min(880, SystemParameters.WorkArea.Width); Height = Math.Min(560, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(780, SystemParameters.WorkArea.Width); MinHeight = Math.Min(450, SystemParameters.WorkArea.Height);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Brushes.Black;
        MaxHeight = SystemParameters.WorkArea.Height; MaxWidth = SystemParameters.WorkArea.Width;
        Content = XamlReader.Parse(Layout);
        var root = (FrameworkElement)Content;
        latest = detect ? null : Updates.LocalFixture();
        input = (TextBox)root.FindName("FolderInput"); pathStatus = (TextBlock)root.FindName("PathStatus"); message = (TextBlock)root.FindName("Message"); heading = (TextBlock)root.FindName("Heading");
        install = (Button)root.FindName("InstallButton"); restore = (Button)root.FindName("RestoreButton"); browse = (Button)root.FindName("BrowseButton");
        openLogs = (Button)root.FindName("OpenLogsButton");
        progress = (ProgressBar)root.FindName("Progress"); games = (ComboBox)root.FindName("FoundGames"); gameNotice = (TextBlock)root.FindName("GameNotice");
        ((Button)root.FindName("CloseButton")).Click += delegate { if (!busy) Close(); };
        ((Button)root.FindName("MinimizeButton")).Click += delegate { WindowState = WindowState.Minimized; };
        ((FrameworkElement)root.FindName("TitleBar")).MouseLeftButtonDown += delegate { if (!busy && Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); };
        input.TextChanged += delegate { RefreshLocations(); };
        Activated += delegate { if (!busy) ValidateInput(); };
        games.SelectionChanged += delegate { if (!refreshingLocations) ValidateInput(); };
        openLogs.Click += delegate { try { SelectConsoleLog(); } catch (Exception ex) { Fail(ex.Message); } };
        browse.Click += delegate {
            // The native shell folder picker is available on both Windows 10 and 11.
            var dialog = new System.Windows.Forms.FolderBrowserDialog {Description = "Choose your Steam folder, the folder containing Steam.exe", ShowNewFolderButton = false};
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) input.Text = dialog.SelectedPath;
            dialog.Dispose();
        };
        install.Click += async delegate {
            if (latest == null) { await CheckLatest(); return; }
            string cfg = SelectedCfg();
            if (cfg == null) { Fail("Choose the Steam folder. CS2 will be found in its libraries automatically."); return; }
            string steamFolder = Path.GetFullPath(input.Text.Trim().Trim('"'));
            bool patching = Engine.Load() != null;
            SetBusy(true);
            try {
                ShowMessage("Downloading CS2 Pack " + latest.Version);
                var release = latest;
                Engine.SelectedPayload = await System.Threading.Tasks.Task.Run(() => Updates.GetPackage(release));
                Engine.SelectedVersion = release.Version;
                await System.Threading.Tasks.Task.Run(() => Engine.Install(cfg, (v,t) => Dispatcher.Invoke(new Action(() => {progress.Value = v; ShowMessage(t);})), steamFolder));
                ReportInstalled(patching);
            } catch (Exception ex) { Fail(ex.Message); } finally { SetBusy(false); }
        };
        restore.Click += async delegate {
            if (MessageBox.Show(this, "Restore the files from before installation?", "Restore previous files", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            SetBusy(true);
            try { await System.Threading.Tasks.Task.Run(() => Engine.Restore(true)); completedCfg = null; progress.Value = 0; heading.Text = "Previous files restored"; ShowMessage(""); install.Content = "Install"; }
            catch (Exception ex) { Fail(ex.Message); } finally { SetBusy(false); }
        };
        if (detect) {
            Loaded += async delegate { await CheckLatest(); };
            var roots = Engine.DetectSteam();
            string detected = roots.FirstOrDefault(rootPath => Engine.GamesFromSteam(rootPath).Count > 0) ?? roots.FirstOrDefault();
            if (detected != null) input.Text = detected;
            else pathStatus.Text = "Browse to the folder containing Steam.exe.";
            var r = Engine.Load();
            if (r != null) {
                string savedSteam = Engine.IsSteamFolder(r.Steam) ? r.Steam : roots.FirstOrDefault(rootPath => Engine.GamesFromSteam(rootPath).Contains(r.Cfg, StringComparer.OrdinalIgnoreCase));
                if (savedSteam != null) input.Text = savedSteam;
                heading.Text = r.State == "installed" ? "Installed" : "Restore previous files";
                if (r.State != "installed") ShowMessage("Installation was interrupted. Restore previous files to try again.");
                if (r.State == "installed") install.Content = "Patch configs";
            }
        }
        SetBusy(false);
    }
    string completedCfg;
    async System.Threading.Tasks.Task CheckLatest() {
        if (checking) return;
        checking = true; ValidateInput(); heading.Text = "Checking for updates";
        ShowMessage("Checking the latest CS2 Pack version");
        try { SetLatest(await System.Threading.Tasks.Task.Run(() => Updates.Check())); ShowMessage(""); }
        catch { latest = null; heading.Text = "Could not check the version"; Fail("Connect to the internet and try again. Your installed configs were not changed."); }
        finally { checking = false; ValidateInput(); }
    }
    internal void SetLatest(PackRelease release) {
        latest = release;
        ((TextBlock)((FrameworkElement)Content).FindName("VersionText")).Text = "CS2 Pack  " + release.Version;
        completedCfg = null;
        ShowMessage("");
        ValidateInput();
    }
    internal Action<string> FileSelector = file => Process.Start(new ProcessStartInfo {FileName = "explorer.exe", Arguments = "/select,\"" + file + "\"", UseShellExecute = true});
    internal void SelectConsoleLog() {
        string cfg = SelectedCfg();
        if (cfg == null) throw new IOException("Choose the Steam folder. CS2 will be found in its libraries automatically.");
        string file = Engine.ConsoleLogPath(cfg);
        if (!File.Exists(file)) {
            ShowMessage("No console.log yet. Add -condebug to CS2 launch options in Steam, then restart CS2.");
            return;
        }
        FileSelector(file);
    }
    internal void ReportInstalled(bool patched) {
        completedCfg = SelectedCfg();
        heading.Text = patched ? "Patched" : "Installed";
        install.Content = heading.Text;
        message.Foreground = new SolidColorBrush(Color.FromRgb(68,247,118));
        ShowMessage("Version " + (latest == null ? Engine.SelectedVersion : latest.Version) + " configs written and verified.");
        ValidateInput();
    }
    void ShowMessage(string text) { message.Text = text; message.Visibility = String.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible; }
    void Fail(string text) { ShowMessage(text); message.Foreground = new SolidColorBrush(Color.FromRgb(255,154,124)); }
    void SetBusy(bool value) {
        busy = value;
        bool saved = (Engine.Home != null && File.Exists(Engine.ReceiptPath));
        browse.IsEnabled = input.IsEnabled = games.IsEnabled = !value;
        restore.IsEnabled = !value && saved;
        progress.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        install.Visibility = Visibility.Visible;
        if (value) { progress.Value = 0; ShowMessage(""); message.Foreground = new SolidColorBrush(Color.FromRgb(182,168,178)); }
        ValidateInput();
    }
    string SelectedCfg() {
        var found = Engine.GamesFromSteam(input.Text);
        var selected = games.SelectedItem as GameLocation;
        if (selected != null && found.Contains(selected.Cfg, StringComparer.OrdinalIgnoreCase)) return selected.Cfg;
        return found.Count == 1 ? found[0] : null;
    }
    void RefreshLocations() {
        string previous = games.SelectedItem is GameLocation ? ((GameLocation)games.SelectedItem).Cfg : null;
        var found = Engine.GamesFromSteam(input.Text);
        if (found.Count > 0) Engine.SelectGame(found[0]); else Engine.Home = null;
        refreshingLocations = true;
        games.ItemsSource = found.Select(cfg => new GameLocation {Cfg = cfg}).ToList();
        games.Visibility = found.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (found.Count > 0) games.SelectedIndex = previous != null && found.Contains(previous) ? found.IndexOf(previous) : 0;
        refreshingLocations = false;
        ValidateInput();
    }
    void ValidateInput() {
        string cfg = SelectedCfg();
        if (cfg != null) Engine.SelectGame(cfg); else Engine.Home = null;
        pathStatus.Text = cfg != null ? "CS2 found" : Engine.IsSteamFolder(input.Text) ? "CS2 was not found in Steam's libraries." : "Select the folder containing Steam.exe.";
        pathStatus.Foreground = cfg != null ? new SolidColorBrush(Color.FromRgb(68,247,118)) : new SolidColorBrush(Color.FromRgb(182,168,178));
        gameNotice.Visibility = !Engine.TestMode && String.IsNullOrWhiteSpace(message.Text) && !(Engine.Home != null && File.Exists(Engine.ReceiptPath)) && Process.GetProcessesByName("cs2").Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var receipt = Engine.Load();
        bool completed = cfg != null && String.Equals(cfg, completedCfg, StringComparison.OrdinalIgnoreCase);
        bool current = cfg != null && latest != null && Updates.Matches(cfg,latest);
        install.IsEnabled = !busy && !checking && cfg != null && !completed && !current && (receipt == null || receipt.State == "installed");
        if (!completed) {
            install.Content = latest == null ? "Try again" : current ? "Up to date" : receipt != null ? "Download update" : "Install latest";
            if (!busy && latest != null && cfg != null) heading.Text = current ? "Up to date" : receipt != null ? "Update available" : "Version " + latest.Version + " available";
        }
        restore.IsEnabled = !busy && receipt != null;
        openLogs.IsEnabled = !busy && cfg != null;
    }
    public void Preview(string file, string folder) { Preview(file, folder, 880, 560); }
    public void Preview(string file, string folder, int width, int height) {
        input.Text = folder;
        var root = (FrameworkElement)Content;
        root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32); bitmap.Render(root);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (var s = File.Create(file)) png.Save(s);
    }
}

public static class Program {
    [STAThread] public static int Main(string[] args) {
        try {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            if (args.Length > 0 && args[0] == "--self-test") { SelfTest.Run(args[1]); return 0; }
            if (args.Length > 0 && args[0] == "--verify-release") {
                var release = Updates.Check(); var payload = Updates.GetPackage(release);
                File.WriteAllText(args[1],"{\"version\":\"" + release.Version + "\",\"files\":" + payload.Count + ",\"sha256\":\"" + release.Sha256 + "\"}");
                return 0;
            }
            if (args.Length == 2 && args[0] == "--install-local") {
                var localGames = Engine.GamesFromSteam(args[1]);
                if (localGames.Count != 1) throw new IOException("Expected one CS2 installation.");
                Engine.Install(localGames[0], (percent,status) => {}, Path.GetFullPath(args[1]));
                return 0;
            }
            if (args.Length > 0 && args[0] == "--install") {
                var games = Engine.GamesFromSteam(args[1]);
                if (games.Count != 1) throw new IOException("Choose a Steam folder with one detected CS2 installation.");
                var release = Updates.Check();
                if (Updates.Matches(games[0],release)) return 0;
                Engine.SelectedPayload = Updates.GetPackage(release); Engine.SelectedVersion = release.Version;
                Engine.Install(games[0], (percent,status) => {}, Path.GetFullPath(args[1]));
                return 0;
            }
            if (args.Length > 0 && args[0] == "--preview") { var previewApp = new Application(); var preview = new SetupWindow(false); preview.Preview(args[1],args[2]); preview.Close(); return 0; }
            var app = new Application(); app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.Run(new SetupWindow(true)); return 0;
        } catch (Exception ex) {
            if (args.Length > 0) { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "test_error.txt"), ex.ToString()); return 1; }
            MessageBox.Show(ex.Message, "Game and Feel", MessageBoxButton.OK, MessageBoxImage.Error); return 1;
        }
    }
}
