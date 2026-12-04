using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GalNet.Assets;

namespace GalNet.Storage.FileSystem;

public static partial class GameDistributionComposer
{
    private static readonly IReadOnlyDictionary<string, string> VideoProfileHashes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["win-x64/basic"] = "55fbd8a26a91618e2ad72e5d4b0e28a4db5b95aa76ddf10146b2b12bc8bad181",
        ["win-x64/extended"] = "4f0d7b05c2e9334d9e645cddd1f452fb2893493ee96f036b7de030f13575332e",
        ["linux-x64/basic"] = "f835287ac207f75ebedc25b63df6c5ae698ced22a387edfacd61ec6c086a89f3",
        ["linux-x64/extended"] = "1265efb505791ee0eeba3087840c9d5b20fd9aea9f185498eb7f281d314a8a80"
    };

    private static async Task InstallVideoProfileAsync(string game, ApplicationPackageLayout layout, string profile, string target, CancellationToken ct)
    {
        var rid = layout.RuntimeIdentifier;
        if (!VideoProfileHashes.TryGetValue($"{rid}/{profile}", out var hash)) throw new InvalidDataException($"Unknown video profile '{profile}' for '{rid}'.");
        var source = FileSystemPaths.ResolveRelativeFile(game, $"{layout.ManagedDirectory}/video-profiles/{rid}/{profile}.zip");
        if (!File.Exists(source)) throw new InvalidDataException($"The runtime does not include the '{profile}' video profile; use a current template.");
        await RequireHashAsync(source, hash, ct);
        await ExtractRuntimeAsync(source, rid == "win-x64" ? Path.Combine(target, rid) : target, ct);
    }

    private static async Task RequireHashAsync(string path, string expected, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        if (Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) != expected)
            throw new InvalidDataException($"Video profile tool or payload failed verification: '{Path.GetFileName(path)}'.");
    }

    private static async Task VerifyVideoFormatAsync(byte[] bytes, string resourcePath, string profile, string stage, CancellationToken ct)
    {
        if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64 || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
            throw new InvalidDataException("Video inspection currently requires a Windows or Linux x64 compose tool.");
        var linux = OperatingSystem.IsLinux();
        var probeDirectory = Path.Combine(AppContext.BaseDirectory, "VideoProbe", linux ? "linux-x64" : "win-x64");
        var executable = Path.Combine(probeDirectory, linux ? "ffprobe" : "ffprobe.exe");
        if (!File.Exists(executable)) throw new InvalidDataException("The trusted video inspection tool is missing.");
        await RequireHashAsync(executable, linux ? "ef86d4cffefe840af4c0a7aa1a4f98ff6448747b7d70f2258192b03ac20a0c58" : "3539424aadf13bf123c5bc98bb34f3cc5fcd3f5f2f917e32298318dd27b4c327", ct);
        if (!linux)
        {
            var pthread = Path.Combine(probeDirectory, "libwinpthread-1.dll");
            if (!File.Exists(pthread)) throw new InvalidDataException("The trusted video inspection tool is missing.");
            await RequireHashAsync(pthread, "db1a0fc43ab2f0f8d9c87712567f79601b5f868b9bed514d3335f9016de692ec", ct);
        }
        var container = IdentifyVideoContainer(bytes);
        if (container is null) throw new InvalidDataException($"Cannot identify the container of video '{resourcePath}' for '{profile}'.");
        var input = Path.Combine(stage, "video-" + Guid.NewGuid().ToString("N"));
        await File.WriteAllBytesAsync(input, bytes, ct);
        var stagedProbe = linux ? Path.Combine(stage, "ffprobe-" + Guid.NewGuid().ToString("N")) : null;
        try
        {
            if (stagedProbe is not null)
            {
                File.Copy(executable, stagedProbe);
                await RequireHashAsync(stagedProbe, "ef86d4cffefe840af4c0a7aa1a4f98ff6448747b7d70f2258192b03ac20a0c58", ct);
                if (OperatingSystem.IsLinux()) File.SetUnixFileMode(stagedProbe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                executable = stagedProbe;
            }
            var json = await RunVideoProbeAsync(executable, probeDirectory, resourcePath, profile,
                ["-show_entries", "format=format_name:stream=codec_name,codec_type,profile,pix_fmt,field_order,channels", "-of", "json", input], ct);
            using var document = JsonDocument.Parse(json);
            var streams = document.RootElement.GetProperty("streams").EnumerateArray().ToArray();
            var video = streams.Where(item => item.GetProperty("codec_type").GetString() == "video").ToArray();
            var audio = streams.Where(item => item.GetProperty("codec_type").GetString() == "audio").ToArray();
            if (video.Length != 1 || streams.Length != video.Length + audio.Length || audio.Length > 1)
                throw new InvalidDataException($"Video '{resourcePath}' has unsupported or unidentified tracks for '{profile}'.");
            var v = video[0].GetProperty("codec_name").GetString();
            var a = audio.Length == 0 ? null : audio[0].GetProperty("codec_name").GetString();
            var codecProfile = video[0].TryGetProperty("profile", out var profileValue) ? profileValue.GetString() : null;
            var pixels = video[0].TryGetProperty("pix_fmt", out var pixelsValue) ? pixelsValue.GetString() : null;
            var fieldOrder = video[0].TryGetProperty("field_order", out var fieldValue) ? fieldValue.GetString() : null;
            var supportedVideoParameters = v switch
            {
                "h264" => (codecProfile is "66" or "77" or "100" or "578") && pixels == "yuv420p",
                "hevc" => codecProfile == "1" && pixels == "yuv420p",
                "vp8" or "vp9" or "mpeg4" => codecProfile == "0" && pixels == "yuv420p",
                "av1" => codecProfile == "0" && pixels == "yuv420p",
                _ => false
            };
            var supportedAudioParameters = audio.All(item => item.TryGetProperty("channels", out var channels) && channels.GetInt32() is >= 1 and <= 2
                && (a != "aac" || item.TryGetProperty("profile", out var audioProfile) && audioProfile.GetString() == "1"));
            var supported = profile == "basic"
                ? container == "mp4" && v == "h264" && (a is null or "aac")
                : container switch
                {
                    "mp4" => (v is "h264" or "hevc") && (a is null or "aac"),
                    "matroska" => v switch { "h264" => a is null or "aac" or "opus", "vp8" => a is null or "vorbis", "vp9" => a is null or "vorbis" or "opus", "av1" => a is null or "opus", _ => false },
                    "avi" => v == "mpeg4" && (a is null or "mp3" or "pcm_s16le"),
                    _ => false
                };
            if (fieldOrder is null or "unknown")
            {
                var frameJson = await RunVideoProbeAsync(executable, probeDirectory, resourcePath, profile,
                    ["-select_streams", "v:0", "-read_intervals", "%+#32", "-show_frames", "-show_entries", "frame=interlaced_frame", "-of", "json", input], ct);
                using var frames = JsonDocument.Parse(frameJson);
                var samples = frames.RootElement.GetProperty("frames").EnumerateArray().ToArray();
                if (samples.Length == 0 || samples.Any(frame => !frame.TryGetProperty("interlaced_frame", out var value) || value.GetInt32() != 0))
                    throw new InvalidDataException($"Video '{resourcePath}' has interlaced or unidentified frames for '{profile}'.");
            }
            if (!supported || !supportedVideoParameters || !supportedAudioParameters || fieldOrder is not (null or "unknown" or "progressive"))
                throw new InvalidDataException($"Video '{resourcePath}' uses {container}/{v}/{a ?? "no audio"} (profile {codecProfile ?? "unknown"}, pixels {pixels ?? "unknown"}), which is not supported by the selected '{profile}' profile.");
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        { throw new InvalidDataException($"Cannot identify the tracks of video '{resourcePath}'.", error); }
        finally { File.Delete(input); if (stagedProbe is not null) File.Delete(stagedProbe); }
    }

    private static async Task<string> RunVideoProbeAsync(string executable, string directory, string path, string profile, string[] arguments, CancellationToken ct)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = directory };
        foreach (var arg in new[] { "-v", "quiet", "-protocol_whitelist", "file" }.Concat(arguments)) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidDataException("Cannot start the video inspection tool.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            if (ct.IsCancellationRequested) throw;
            throw new InvalidDataException($"Video inspection timed out for '{path}'.");
        }
        var json = await stdout;
        _ = await stderr;
        if (process.ExitCode != 0) throw new InvalidDataException($"Cannot inspect video '{path}' for '{profile}'.");
        return json;
    }

    private static string? IdentifyVideoContainer(byte[] bytes)
    {
        if (bytes.Length >= 12 && bytes.AsSpan(4, 4).SequenceEqual("ftyp"u8) && !bytes.AsSpan(8, 4).SequenceEqual("qt  "u8)) return "mp4";
        if (bytes.Length >= 4 && bytes.AsSpan(0, 4).SequenceEqual(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 })) return "matroska";
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("AVI "u8)) return "avi";
        return null;
    }
}
