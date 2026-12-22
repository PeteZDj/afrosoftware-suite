using AfroSoftware.Desktop;

var release = new Product("lifeman", "LifeMan Desktop", "2.0.0", "https://lifeman.xyz/downloads/LifeMan-Desktop-Setup-2.0.0.exe", "", 0, "LifeMan-Desktop.exe", "");
var workspace = Path.Combine(Path.GetTempPath(), "LifeMan-Suite-QA-" + Guid.NewGuid());
Directory.CreateDirectory(Path.Combine(workspace, ".venv", "Scripts"));
try
{
    File.WriteAllText(Path.Combine(workspace, "desktop.py"), "");
    File.WriteAllText(Path.Combine(workspace, ".venv", "Scripts", "pythonw.exe"), "");
    var local = Installations.SelectInstallation(release, [], workspace)!;
    Check(local.IsWorkspace && local.HasUpdate(release), "Local checkout must offer the update even without a version.");
    Check(!local.IsCurrent(release), "Local checkout must not appear current.");
    Check(!local.HasUpdate(release with { Url = "" }), "Missing installer must not offer an update.");

    var older = new Installation("1.3.1", workspace, release.Executable);
    var latest = new Installation("2.0.0.0", workspace, release.Executable);
    Check(Installations.SelectInstallation(release, [older], workspace) == older && older.HasUpdate(release),
        "An existing packaged version must supersede the workspace and offer its update.");
    Check(Installations.SelectInstallation(release, [older, latest], workspace) == latest && !latest.HasUpdate(release),
        "The installed release must supersede an old remembered executable and the local workspace.");
    Check(latest.IsCurrent(release), "Equivalent three- and four-part versions must compare equally.");
    Check(new Installation("", workspace, release.Executable).HasUpdate(release), "Unknown versions must be offered a verified installer.");
    Check(Installations.SelectInstallation(release, [new Installation("2.0.0", workspace, null)], workspace)?.IsWorkspace == true,
        "A stale registration must not hide the local workspace.");
    var anotherProduct = release with { Id = "maildesk" };
    Check(Installations.SelectInstallation(anotherProduct, [], workspace) == null, "Other apps must not use LifeMan's workspace.");
    Console.WriteLine("All nine Windows update detection checks passed.");
}
finally
{
    Directory.Delete(workspace, recursive: true);
}

static void Check(bool condition, string failure)
{
    if (!condition) throw new InvalidOperationException(failure);
}
