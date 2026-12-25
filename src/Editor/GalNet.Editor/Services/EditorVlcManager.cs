using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using GalNet.Media.LibVlc;

namespace GalNet.Editor.Services;

/// <summary>Manages the optional full VLC payload for this released Editor version.</summary>
internal sealed class EditorVlcManager
{
    private sealed record Release(string Version, string Runtime, string Asset, string Sha256);
    private static readonly HttpClient SharedHttp = CreateHttpClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    public static event Action? StateChanged;
    private readonly Release? _release;
    private readonly string? _root;
    private readonly HttpClient _http;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GalNet-Editor/1.0");
        return client;
    }

    public EditorVlcManager() : this(Path.Combine(AppContext.BaseDirectory, "vlc-release.json"), null, null) { }

    internal EditorVlcManager(string metadataPath, string? applicationData, HttpClient? http)
    {
        _http = http ?? SharedHttp;
        try
        {
            if (!File.Exists(metadataPath)) return;
            var release = JsonSerializer.Deserialize<Release>(File.ReadAllText(metadataPath), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var rid = OperatingSystem.IsWindows() ? "win-x64" : OperatingSystem.IsLinux() ? "linux-x64" : "";
            if (release is null || release.Runtime != rid || !Regex.IsMatch(release.Version, @"^\d+\.\d+\.\d+(?:-(?:dev|preview)\.\d+)?$")
                || !Regex.IsMatch(release.Sha256, "^[a-f0-9]{64}$")
                || release.Asset != $"GalNet-VLC-Full-{release.Version}-{rid}.zip") return;
            _release = release;
            _root = Path.Combine(applicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GalNet", "vlc", release.Version, rid);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
    }

    public bool Supported => _release is not null;
    private string Native => Path.Combine(_root!, "full", "native");
    public bool Available => _root is not null && File.Exists(Path.Combine(Native, OperatingSystem.IsWindows() ? "libvlc.dll" : "libvlc.so.5"))
        && File.Exists(Path.Combine(Native, OperatingSystem.IsWindows() ? "libvlccore.dll" : "libvlccore.so.9"))
        && Directory.Exists(Path.Combine(Native, OperatingSystem.IsWindows() ? "plugins" : "vlc/plugins"));
    public bool Enabled => Available && File.Exists(Path.Combine(_root!, "enabled"));

    public void SetEnabled(bool enabled)
    {
        if (_root is null || enabled && !Available) throw new InvalidOperationException("Full VLC is not installed for this Editor version.");
        var path = Path.Combine(_root, "enabled");
        if (enabled) File.WriteAllText(path, "enabled\n");
        else if (File.Exists(path)) File.Delete(path);
        StateChanged?.Invoke();
    }

    public LibVlcFactory CreateFactory()
    {
        if (!OperatingSystem.IsWindows() || !Enabled) return LibVlcFactory.Default;
        return new LibVlcFactory(new LibVlcOptions { NativeLibraryDirectory = Native, PluginDirectory = Path.Combine(Native, "plugins") });
    }

    public async Task DownloadAsync(CancellationToken cancellationToken = default)
    {
        if (_release is null || _root is null) throw new InvalidOperationException("Full VLC is unavailable for this Editor build.");
        await Gate.WaitAsync(cancellationToken);
        string? stage = null;
        try
        {
            if (Available) return;
            Directory.CreateDirectory(_root);
            stage = Path.Combine(_root, ".download-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            var package = Path.Combine(stage, "vlc.zip");
            var uri = new Uri($"https://github.com/StarryXYJ/Gal.Net/releases/download/v{_release.Version}/{_release.Asset}");
            using (var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is > 600_000_000) throw new InvalidDataException("VLC download is too large.");
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var output = File.Create(package);
                var buffer = new byte[81920]; long count = 0; int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) != 0)
                {
                    count += read;
                    if (count > 600_000_000) throw new InvalidDataException("VLC download is too large.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }
            await using (var input = File.OpenRead(package))
                if (Convert.ToHexStringLower(await SHA256.HashDataAsync(input, cancellationToken)) != _release.Sha256)
                    throw new InvalidDataException("VLC download hash does not match this release.");
            var unpacked = Path.Combine(stage, "full");
            Directory.CreateDirectory(unpacked);
            using (var zip = ZipFile.OpenRead(package))
            {
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long total = 0;
                ZipArchiveEntry? aliases = null;
                foreach (var entry in zip.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = entry.FullName;
                    if (name.Length == 0 || name.Contains('\\') || name.Contains(':') || name.StartsWith('/') || name.Split('/').Any(part => part is "" or "." or "..")
                        || (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 || !paths.Add(name))
                        throw new InvalidDataException("Invalid VLC archive entry.");
                    total += entry.Length;
                    if (total > 1_000_000_000 || entry.Length > 500_000_000) throw new InvalidDataException("VLC archive is too large.");
                    if (name == "vlc-aliases.json")
                    {
                        if (!OperatingSystem.IsLinux() || entry.Length > 1_000_000) throw new InvalidDataException("Invalid VLC aliases.");
                        aliases = entry;
                        continue;
                    }
                    var target = Path.GetFullPath(Path.Combine(unpacked, name.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(unpacked + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException("Invalid VLC archive path.");
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    await using var source = entry.Open();
                    await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                    await source.CopyToAsync(output, cancellationToken);
                }
                if (aliases is not null)
                {
                    await using var input = aliases.Open();
                    var links = await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(input, cancellationToken: cancellationToken)
                        ?? throw new InvalidDataException("Invalid VLC aliases.");
                    foreach (var (alias, original) in links)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!IsNativeLibraryPath(alias) || !IsNativeLibraryPath(original) || !paths.Contains(original) || !paths.Add(alias))
                            throw new InvalidDataException("Invalid VLC alias path.");
                        var source = Path.Combine(unpacked, original.Replace('/', Path.DirectorySeparatorChar));
                        var target = Path.Combine(unpacked, alias.Replace('/', Path.DirectorySeparatorChar));
                        total += new FileInfo(source).Length;
                        if (total > 1_000_000_000) throw new InvalidDataException("VLC archive is too large.");
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        if (Link(source, target) != 0) File.Copy(source, target);
                    }
                }
            }
            var native = Path.Combine(unpacked, "native");
            if (!File.Exists(Path.Combine(native, OperatingSystem.IsWindows() ? "libvlc.dll" : "libvlc.so.5"))
                || !File.Exists(Path.Combine(native, OperatingSystem.IsWindows() ? "libvlccore.dll" : "libvlccore.so.9"))
                || !Directory.Exists(Path.Combine(native, OperatingSystem.IsWindows() ? "plugins" : "vlc/plugins")))
                throw new InvalidDataException("The downloaded VLC payload is incomplete.");
            Directory.Move(unpacked, Path.Combine(_root, "full"));
            StateChanged?.Invoke();
        }
        finally
        {
            if (stage is not null && Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            Gate.Release();
        }
    }

    private static bool IsNativeLibraryPath(string? path) => path is not null && path.StartsWith("native/", StringComparison.Ordinal)
        && Path.GetFileName(path).Contains(".so", StringComparison.Ordinal) && !path.Contains('\\') && !path.Contains(':')
        && path.Split('/').All(part => part is not ("" or "." or ".."));

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link(string existing, string newPath);
}
