using Microsoft.Win32;

namespace Ya360TotalKiller;

internal static class Scanner
{
    private static readonly string[] RunKeys =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
    ];

    public static (List<FoundItem> Targets, List<FoundItem> OtherStartup) Scan()
    {
        var targets = new List<FoundItem>();
        var other = new List<FoundItem>();
        ScanUninstall(RegistryHive.LocalMachine, RegistryView.Registry64, targets);
        ScanUninstall(RegistryHive.LocalMachine, RegistryView.Registry32, targets);
        ScanUninstall(RegistryHive.CurrentUser, RegistryView.Registry64, targets);
        ScanStartup(other, targets);
        ScanDesktops(targets);
        return (Dedupe(targets), Dedupe(other));
    }

    private static void ScanUninstall(RegistryHive hive, RegistryView view, List<FoundItem> targets)
    {
        ReadUninstallKey(hive, view, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", targets);
        if (hive == RegistryHive.LocalMachine && view == RegistryView.Registry64)
            ReadUninstallKey(hive, view, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", targets);
    }

    private static void ReadUninstallKey(RegistryHive hive, RegistryView view, string path, List<FoundItem> targets)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(path);
            if (key is null)
                return;
            foreach (var childName in key.GetSubKeyNames())
            {
                using var child = key.OpenSubKey(childName);
                if (child is null)
                    continue;
                var name = child.GetValue("DisplayName") as string;
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                if (child.GetValue("ParentKeyName") is string parent && parent.Length > 0)
                    continue;
                var publisher = child.GetValue("Publisher") as string;
                var family = Catalog.MatchProgram(name, publisher);
                if (family is null)
                    continue;
                var location = child.GetValue("InstallLocation") as string;
                var command = Commands.PreferQuiet(
                    child.GetValue("QuietUninstallString") as string,
                    child.GetValue("UninstallString") as string);
                targets.Add(new FoundItem
                {
                    Caption = string.IsNullOrWhiteSpace(location) ? name : $"{name}  —  {location}",
                    Kind = FoundKind.Program,
                    Family = family,
                    CheckedByDefault = true,
                    UninstallCommand = command,
                    InstallLocation = location,
                    MatchText = name + " " + publisher,
                });
            }
        }
        catch (Exception ex)
        {
            Log.Write(path + ": " + ex.Message);
        }
    }

    private static void ScanStartup(List<FoundItem> other, List<FoundItem> targets)
    {
        ReadRun(RegistryHive.LocalMachine, RegistryView.Registry64, other, targets);
        ReadRun(RegistryHive.LocalMachine, RegistryView.Registry32, other, targets);
        ReadRun(RegistryHive.CurrentUser, RegistryView.Registry64, other, targets);
        foreach (var folder in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
                 })
        {
            if (!Directory.Exists(folder))
                continue;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                    continue;
                var target = DescribeFile(file);
                ClassifyStartup(Path.GetFileName(file), target, file, null, RegistryHive.CurrentUser, RegistryView.Default, null, null, other, targets);
            }
        }
    }

    private static void ReadRun(RegistryHive hive, RegistryView view, List<FoundItem> other, List<FoundItem> targets)
    {
        foreach (var sub in RunKeys)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(sub);
                if (key is null)
                    continue;
                foreach (var valueName in key.GetValueNames())
                {
                    var command = key.GetValue(valueName)?.ToString() ?? "";
                    ClassifyStartup(valueName, command, null, command, hive, view, sub, valueName, other, targets);
                }
            }
            catch (Exception ex)
            {
                Log.Write(sub + ": " + ex.Message);
            }
        }
    }

    private static void ClassifyStartup(
        string name,
        string command,
        string? file,
        string? runCommand,
        RegistryHive hive,
        RegistryView view,
        string? subKey,
        string? valueName,
        List<FoundItem> other,
        List<FoundItem> targets)
    {
        if (command.Contains("ya360total-killer", StringComparison.OrdinalIgnoreCase))
            return;
        var family = Catalog.MatchProgram(name, command);
        var caption = string.IsNullOrWhiteSpace(command) ? name : $"{name}  —  {command}";
        if (family is not null)
        {
            targets.Add(new FoundItem
            {
                Caption = caption,
                Kind = file is null ? FoundKind.Startup : FoundKind.Shortcut,
                Family = family,
                CheckedByDefault = true,
                FileToDelete = file,
                Hive = hive,
                View = view,
                RunSubKey = subKey,
                RunValue = valueName,
                MatchText = name + " " + command,
            });
            return;
        }

        if (IsWindowsStartup(name, command))
            return;

        other.Add(new FoundItem
        {
            Caption = caption,
            Kind = FoundKind.Startup,
            CheckedByDefault = false,
            FileToDelete = file,
            Hive = hive,
            View = view,
            RunSubKey = subKey,
            RunValue = valueName,
            UninstallCommand = runCommand,
            MatchText = name + " " + command,
        });
    }

    private static void ScanDesktops(List<FoundItem> targets)
    {
        foreach (var folder in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                 })
        {
            if (!Directory.Exists(folder))
                continue;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                    continue;
                var item = DescribeShortcut(file);
                if (item is not null)
                    targets.Add(item);
            }
        }
    }

    private static FoundItem? DescribeShortcut(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var (target, args) = ReadLink(file);
        if (Catalog.IsFakeGameShortcutName(name))
        {
            if (Catalog.IsGameBinary(target) || Catalog.IsGameBinary(args))
                return null;
            if (!Catalog.IsBrowserTarget(target, args) && !extIsUrl(file))
                return null;
            return ShortcutItem(name, file, target);
        }

        if (Catalog.MatchProgram(name, target) is Family.Pup && extIsUrl(file))
            return ShortcutItem(name, file, target);
        return null;
    }

    private static FoundItem ShortcutItem(string name, string file, string target) => new()
    {
        Caption = string.IsNullOrWhiteSpace(target) ? name : $"{name}  —  {target}",
        Kind = FoundKind.Shortcut,
        ShortcutOnly = true,
        CheckedByDefault = true,
        FileToDelete = file,
        MatchText = name,
    };

    private static bool extIsUrl(string file) =>
        Path.GetExtension(file).Equals(".url", StringComparison.OrdinalIgnoreCase);

    private static (string Target, string Arguments) ReadLink(string file)
    {
        if (extIsUrl(file))
        {
            foreach (var line in File.ReadLines(file))
            {
                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    return (line[4..].Trim(), "");
            }

            return ("", "");
        }

        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                return ("", "");
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic link = shell.CreateShortcut(file);
            string target = link.TargetPath;
            string arguments = link.Arguments;
            return (target, arguments);
        }
        catch (Exception ex)
        {
            Log.Write(file + ": " + ex.Message);
            return ("", "");
        }
    }

    private static string DescribeFile(string file)
    {
        var (target, args) = ReadLink(file);
        return string.IsNullOrWhiteSpace(args) ? target : target + " " + args;
    }

    private static bool IsWindowsStartup(string name, string command)
    {
        var text = Catalog.Norm(name + " " + command);
        if (ContainsAny(text, "securityhealth", "windows defender", "microsoft defender", "onedrive"))
            return true;
        var (file, _) = Commands.Split(command.Trim().Trim('"'));
        if (file.Length == 0)
            return false;
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!file.StartsWith(windows, StringComparison.OrdinalIgnoreCase))
            return false;
        return !text.Contains("appdata", StringComparison.Ordinal) && !text.Contains(".dll", StringComparison.Ordinal);
    }

    private static bool ContainsAny(string text, params string[] tokens) =>
        tokens.Any(token => text.Contains(token, StringComparison.Ordinal));

    private static List<FoundItem> Dedupe(List<FoundItem> items)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<FoundItem>();
        foreach (var item in items)
        {
            var key = item.FileToDelete ?? item.Caption;
            if (seen.Add(key))
                result.Add(item);
        }

        return result;
    }
}
