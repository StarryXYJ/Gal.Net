using GalNet.Debugging;

namespace GalNet.Avalonia.Debugging;

/// <summary>Parses a desktop launch invitation and its editor content identity.</summary>
public static class DebugLaunchArguments
{
    public static DebugInvitation? Parse(IReadOnlyDictionary<string, string> arguments,
        string contentDirectory)
    {
        if (arguments.Count == 0) return null;
        if (!arguments.TryGetValue("--debug-port", out var portText) || !int.TryParse(portText, out var port) || port is <= 0 or > 65535 ||
            !arguments.TryGetValue("--debug-token", out var token) || !arguments.TryGetValue("--debug-session", out var session) ||
            !arguments.TryGetValue("--debug-project", out var project))
            throw new ArgumentException("Debug launch requires a content directory, port, token, session and project identity.");
        arguments.TryGetValue("--debug-contract", out var fingerprint);
        return new(port, token, session, new(project, DebugContentIdentity.Compute(contentDirectory), fingerprint));
    }
}
