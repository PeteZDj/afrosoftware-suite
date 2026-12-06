using Microsoft.Win32;
namespace AfroSoftware.Desktop;

internal sealed record Installation(string Version,string Directory,string? Executable, bool IsWorkspace = false)
{
    public void Open()
    {
        if (Executable is null) return;
        var launch = new System.Diagnostics.ProcessStartInfo(Executable) { UseShellExecute = true, WorkingDirectory = Directory };
        if (IsWorkspace) launch.ArgumentList.Add(Path.Combine(Directory, "desktop.py"));
        System.Diagnostics.Process.Start(launch);
    }
}
internal static class Installations
{
    public static Installation? Find(Product item)
    {
        if (item.Id == "lifeman" && Registry.GetValue(@"HKEY_CURRENT_USER\Software\AfroSoftware\Suite\Locations", "LifeManWorkspace", null) is string workspace &&
            Path.IsPathFullyQualified(workspace) && File.Exists(Path.Combine(workspace, "desktop.py")))
        {
            var launcher = Path.Combine(workspace, ".venv", "Scripts", "pythonw.exe");
            if (File.Exists(launcher)) return new Installation("", workspace, launcher, IsWorkspace: true);
        }
        var remembered=Registry.GetValue(@"HKEY_CURRENT_USER\Software\AfroSoftware\Suite\Locations",item.Id,null) as string;
        if(remembered!=null && File.Exists(remembered) && Path.GetFileName(remembered).Equals(item.Executable,StringComparison.OrdinalIgnoreCase))
            return FromFile(remembered);
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            using var root=RegistryKey.OpenBaseKey(hive,view);
            using var uninstall=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if(uninstall==null)continue;
            foreach(var name in uninstall.GetSubKeyNames()){
                using var key=uninstall.OpenSubKey(name);
                var display=key?.GetValue("DisplayName") as string;
                if(display==null || !(display.Equals(item.Name,StringComparison.OrdinalIgnoreCase)||display.StartsWith(item.Name+" ",StringComparison.OrdinalIgnoreCase)||display.Equals(item.Id,StringComparison.OrdinalIgnoreCase)))continue;
                var dir=(key?.GetValue("InstallLocation") as string??"").Trim('"');
                var icon=(key?.GetValue("DisplayIcon") as string??"").Split(",")[0].Trim('"');
                var exe=Resolve(item,dir,icon);
                return new(key?.GetValue("DisplayVersion") as string??"",dir,exe);
            }
        }
        foreach(var dir in new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"AfroSoftware",item.Name),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),item.Id),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",item.Name)}){
            var exe=Resolve(item,dir,"");
            if(exe!=null)return new(System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductVersion?.Split('+')[0]??"",dir,exe);
        }
        return null;
    }
    internal static Installation FromFile(string file) => new(System.Diagnostics.FileVersionInfo.GetVersionInfo(file).ProductVersion?.Split('+')[0]??"",Path.GetDirectoryName(file)!,file);
    internal static void Remember(Product item,string file) {
        if(!File.Exists(file) || !Path.GetFileName(file).Equals(item.Executable,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose "+item.Executable+" from the installed application folder.");
        Registry.SetValue(@"HKEY_CURRENT_USER\Software\AfroSoftware\Suite\Locations",item.Id,Path.GetFullPath(file));
    }
    static string? Resolve(Product app,string dir,string icon){
        if(Path.GetFileName(icon).Equals(app.Executable,StringComparison.OrdinalIgnoreCase)&&File.Exists(icon))return icon;
        if(!Path.IsPathFullyQualified(dir))return null;
        foreach(var relative in new[]{app.Executable,Path.Combine("current",app.Executable)}){var p=Path.Combine(dir,relative);if(File.Exists(p))return p;}
        return null;
    }
}

