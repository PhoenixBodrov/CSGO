using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

[DataContract] public class ReleaseFile {
    [DataMember(Name="name")] public string Name;
    [DataMember(Name="sha256")] public string Sha256;
    [DataMember(Name="size")] public long Size;
}
[DataContract] public class PackRelease {
    [DataMember(Name="schema")] public int Schema;
    [DataMember(Name="version")] public string Version;
    [DataMember(Name="package_url")] public string PackageUrl;
    [DataMember(Name="sha256")] public string Sha256;
    [DataMember(Name="files")] public List<ReleaseFile> Files;
}

public static class Updates {
    public const string ManifestUrl = "https://github.com/PhoenixBodrov/CSGO/releases/latest/download/release.json";
    public static Func<string,byte[]> Fetch = Download;
    static bool Digest(string value) { return value != null && Regex.IsMatch(value,"\\A[0-9a-fA-F]{64}\\z"); }
    public static byte[] Download(string url) {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "GameAndFeelCS2Setup/1.0";
        request.Timeout = 15000; request.ReadWriteTimeout = 15000;
        request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        using (var response = request.GetResponse())
        using (var input = response.GetResponseStream())
        using (var output = new MemoryStream()) {
            var buffer = new byte[16384]; int read;
            while ((read = input.Read(buffer,0,buffer.Length)) > 0) {
                if (output.Length + read > 2097152) throw new IOException("The download is larger than a config package.");
                output.Write(buffer,0,read);
            }
            return output.ToArray();
        }
    }
    public static PackRelease Parse(byte[] data) {
        if (data.Length > 65536) throw new IOException("Invalid release information.");
        PackRelease release;
        using (var stream = new MemoryStream(data)) release = (PackRelease)new DataContractJsonSerializer(typeof(PackRelease)).ReadObject(stream);
        if (release == null || release.Schema != 1 || release.Version == null ||
            !Regex.IsMatch(release.Version,"\\A[0-9]+(?:\\.[0-9]+){1,3}(?:[+._-][A-Za-z0-9._-]+)?\\z") || release.Version.Length > 40 ||
            !Digest(release.Sha256) || release.Files == null || release.Files.Count == 0 || release.Files.Count > 64)
            throw new IOException("This release needs a newer installer.");
        Uri uri;
        if (!Uri.TryCreate(release.PackageUrl,UriKind.Absolute,out uri) || uri.Scheme != "https" ||
            uri.Host != "github.com" || !uri.IsDefaultPort || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" ||
            !uri.AbsolutePath.StartsWith("/PhoenixBodrov/CSGO/releases/download/",StringComparison.Ordinal) ||
            !uri.AbsolutePath.EndsWith("/GameAndFeelCS2Configs.zip",StringComparison.Ordinal))
            throw new IOException("The package must come from the Game and Feel repository.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in release.Files) {
            if (file == null || file.Name == null || !Regex.IsMatch(file.Name,"\\Afenix[A-Za-z0-9_.-]*\\.cfg\\z") ||
                file.Name.Length > 80 || !names.Add(file.Name) || !Digest(file.Sha256) || file.Size < 0 || file.Size >= 8192)
                throw new IOException("Invalid config manifest.");
        }
        if (!names.Contains("fenix.cfg")) throw new IOException("The release is missing its config loader.");
        return release;
    }
    public static PackRelease Check() { return Parse(Fetch(ManifestUrl)); }
    public static Dictionary<string,byte[]> ReadPackage(PackRelease release, byte[] bytes) {
        if (bytes.Length > 2097152 || !String.Equals(Engine.Hash(bytes),release.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new IOException("The download checksum did not match. No configs were changed.");
        var expected = release.Files.ToDictionary(file=>"cfg/"+file.Name,StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var stream = new MemoryStream(bytes))
        using (var zip = new ZipArchive(stream,ZipArchiveMode.Read)) {
            foreach (var entry in zip.Entries) {
                ReleaseFile file;
                if (!expected.TryGetValue(entry.FullName,out file) || result.ContainsKey(@"cfg\"+file.Name) || entry.Length != file.Size)
                    throw new IOException("The config package contains an unexpected file.");
                using (var input = entry.Open()) using (var output = new MemoryStream()) {
                    input.CopyTo(output); byte[] data = output.ToArray();
                    if (data.Length != file.Size || !String.Equals(Engine.Hash(data),file.Sha256,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("A config checksum did not match. No configs were changed.");
                    result.Add(@"cfg\"+file.Name,data);
                }
            }
        }
        if (result.Count != expected.Count) throw new IOException("The config package is incomplete.");
        return result;
    }
    public static Dictionary<string,byte[]> GetPackage(PackRelease release) { return ReadPackage(release,Fetch(release.PackageUrl)); }
    public static bool Matches(string cfg, PackRelease release) {
        foreach (var file in release.Files) {
            string path = Path.Combine(cfg,file.Name);
            Engine.SafePath(path);
            if (!File.Exists(path) || !String.Equals(Engine.Hash(File.ReadAllBytes(path)),file.Sha256,StringComparison.OrdinalIgnoreCase)) return false;
        }
        foreach (var name in Engine.Hooks.Concat(new[] {"autoexec.cfg"})) {
            string path = Path.Combine(cfg,name);
            Engine.SafePath(path);
            if (!File.Exists(path)) return false;
            byte[] original = File.ReadAllBytes(path);
            if (!Engine.PatchHook(original,"exec fenix\r\nfenix_apply").SequenceEqual(original)) return false;
        }
        return true;
    }
    public static PackRelease LocalFixture() {
        return new PackRelease {Schema=1,Version="3.4",Files=Engine.Payload().Select(pair=>new ReleaseFile {
            Name=Path.GetFileName(pair.Key),Sha256=Engine.Hash(pair.Value),Size=pair.Value.Length}).ToList()};
    }
}
