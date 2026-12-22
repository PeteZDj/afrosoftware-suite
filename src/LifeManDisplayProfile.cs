using System.Text.Json;
using Microsoft.Win32;

namespace AfroSoftware.Desktop;

internal static class LifeManDisplayProfile
{
    public static async Task<SuiteProfile?> Read(CancellationToken stop)
    {
        var workspace = Registry.GetValue(@"HKEY_CURRENT_USER\Software\AfroSoftware\Suite\Locations", "LifeManWorkspace", null) as string;
        var profileFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AfroSoftware", "LifeMan Desktop", "Workspace");
        if (!string.IsNullOrEmpty(workspace) && Path.IsPathFullyQualified(workspace) &&
            File.Exists(Path.Combine(workspace, "desktop.py")) && File.Exists(Path.Combine(workspace, "data", "lifeman.db")))
            profileFolder = Path.Combine(workspace, "data");
        var path = Path.Combine(profileFolder, "desktop-profile.json");
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true);
            if (file.Length > 4096) return null;
            using var json = await JsonDocument.ParseAsync(file, cancellationToken: stop);
            var profile = SuiteProfile.Parse(json.RootElement);
            return profile?.Picture is null ? null : profile;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
