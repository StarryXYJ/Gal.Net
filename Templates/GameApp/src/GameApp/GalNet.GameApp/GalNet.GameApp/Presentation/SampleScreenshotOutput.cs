namespace GalNet.GameApp.Presentation;

public static class SampleScreenshotOutput
{
    public static string GetHostDirectory(string gameTitle)
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(pictures) || !Path.IsPathFullyQualified(pictures))
            throw new InvalidOperationException("The host could not resolve its Pictures directory.");
        var title = new string(gameTitle.Select(character => char.IsControl(character) || "<>:\"/\\|?*".Contains(character) ? '_' : character).ToArray()).Trim(' ', '.');
        return Path.Combine(pictures, string.IsNullOrWhiteSpace(title) ? "GalNet" : title);
    }
}
