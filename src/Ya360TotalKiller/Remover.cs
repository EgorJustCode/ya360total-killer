using Microsoft.Win32;

namespace Ya360TotalKiller;

internal static class Remover
{
    public static async Task RemoveAsync(IReadOnlyList<FoundItem> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (item.ShortcutOnly || item.Kind == FoundKind.Shortcut)
                {
                    DeleteFile(item.FileToDelete);
                    continue;
                }

                if (item.Kind == FoundKind.Startup)
                {
                    DeleteStartup(item);
                    continue;
                }

                await UninstallAsync(item, cancellationToken);
                if (item.Family is Family family)
                    await RemoveLeftoversAsync(family, item.InstallLocation, cancellationToken);
            }
            catch (Exception ex)
            {
                Log.Write(item.Caption + ": " + ex.Message);
            }
        }
    }

    private static async Task UninstallAsync(FoundItem item, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(item.UninstallCommand))
        {
            Log.Write(UiText.S("Нет команды удаления: ", "No uninstall command: ") + item.Caption);
            return;
        }

        var (file, args) = Commands.Split(item.UninstallCommand);
        var result = await Proc.RunAsync(file, args, 15 * 60 * 1000, shell: true, cancellationToken);
        Log.Write(UiText.S("Код удаления ", "Uninstall exit ") + result.ExitCode + " — " + item.Caption);
    }

    private static async Task RemoveLeftoversAsync(Family family, string? installLocation, CancellationToken cancellationToken)
    {
        await RemoveServicesAsync(family, cancellationToken);
        await RemoveTasksAsync(family, cancellationToken);
        RemoveRunValues(family);
        RemoveStartupFiles(family);
        RemoveFolders(family, installLocation);
    }

    private static async Task RemoveServicesAsync(Family family, CancellationToken cancellationToken)
    {
        var listed = await Proc.RunAsync(
            "powershell.exe",
            "-NoProfile -Command \"Get-CimInstance Win32_Service | ForEach-Object { $_.Name + '|' + $_.DisplayName }\"",
            60_000,
            shell: false,
            cancellationToken);
        if (listed.ExitCode == -1)
            return;

        foreach (var line in listed.Output.Split('\n'))
        {
            var parts = line.Trim().Split('|', 2);
            if (parts.Length == 0 || parts[0].Length == 0 || parts[0].Contains(' '))
                continue;
            var display = parts.Length > 1 ? parts[1] : "";
            if (!Catalog.ServiceMatches(parts[0], display, family))
                continue;
            await Proc.RunAsync("sc.exe", "stop " + parts[0], 30_000, false, cancellationToken);
            await Proc.RunAsync("sc.exe", "delete " + parts[0], 20_000, false, cancellationToken);
        }
    }

    private static async Task RemoveTasksAsync(Family family, CancellationToken cancellationToken)
    {
        var listed = await Proc.RunAsync("schtasks.exe", "/Query /FO CSV /NH", 60_000, false, cancellationToken);
        foreach (var line in listed.Output.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith('"'))
                continue;
            var end = trimmed.IndexOf('"', 1);
            if (end < 2)
                continue;
            var name = trimmed[1..end];
            if (!Catalog.TextMatches(name, family))
                continue;
            await Proc.RunAsync("schtasks.exe", "/Delete /F /TN \"" + name + "\"", 20_000, false, cancellationToken);
        }
    }

    private static void RemoveRunValues(Family family)
    {
        foreach (var (hive, view) in new[]
                 {
                     (RegistryHive.LocalMachine, RegistryView.Registry64),
                     (RegistryHive.LocalMachine, RegistryView.Registry32),
                     (RegistryHive.CurrentUser, RegistryView.Registry64),
                 })
        {
            foreach (var sub in new[]
                     {
                         @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                         @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
                     })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(sub, writable: true);
                    if (key is null)
                        continue;
                    foreach (var valueName in key.GetValueNames())
                    {
                        var command = key.GetValue(valueName)?.ToString() ?? "";
                        if (Catalog.TextMatches(valueName + " " + command, family))
                        {
                            key.DeleteValue(valueName, throwOnMissingValue: false);
                            Log.Write(UiText.S("Автозагрузка снята: ", "Startup removed: ") + valueName);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write(sub + ": " + ex.Message);
                }
            }
        }
    }

    private static void RemoveStartupFiles(Family family)
    {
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
                if (Catalog.TextMatches(Path.GetFileName(file), family))
                    DeleteFile(file);
            }
        }
    }

    private static void RemoveFolders(Family family, string? installLocation)
    {
        if (SafePath.IsDeletableDirectory(installLocation) &&
            (Catalog.TextMatches(installLocation, family) || Catalog.FolderMatches(Path.GetFileName(installLocation), family)))
            DeleteDirectory(installLocation!);

        foreach (var root in SafePath.AllowedRoots())
        {
            if (!Directory.Exists(root))
                continue;
            IEnumerable<string> children;
            try
            {
                children = Directory.EnumerateDirectories(root).ToList();
            }
            catch
            {
                continue;
            }

            foreach (var child in children)
            {
                if (Catalog.FolderMatches(Path.GetFileName(child), family))
                    DeleteDirectory(child);
            }
        }
    }

    private static void DeleteStartup(FoundItem item)
    {
        DeleteFile(item.FileToDelete);
        if (string.IsNullOrWhiteSpace(item.RunSubKey) || string.IsNullOrWhiteSpace(item.RunValue))
            return;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(item.Hive, item.View);
            using var key = baseKey.OpenSubKey(item.RunSubKey, writable: true);
            key?.DeleteValue(item.RunValue, throwOnMissingValue: false);
            Log.Write(UiText.S("Автозагрузка снята: ", "Startup removed: ") + item.RunValue);
        }
        catch (Exception ex)
        {
            Log.Write(item.Caption + ": " + ex.Message);
        }
    }

    private static void DeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var commonDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        var commonStartup = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
        if (!SafePath.IsUnder(path, desktop) &&
            !SafePath.IsUnder(path, commonDesktop) &&
            !SafePath.IsUnder(path, startup) &&
            !SafePath.IsUnder(path, commonStartup))
        {
            Log.Write(UiText.S("Файл вне разрешённых папок, пропуск: ", "File is outside the allowed folders, skipped: ") + path);
            return;
        }

        File.Delete(path);
        Log.Write(UiText.S("Удалён файл: ", "Deleted file: ") + path);
    }

    private static void DeleteDirectory(string path)
    {
        if (!SafePath.IsDeletableDirectory(path))
        {
            Log.Write(UiText.S("Папка не удаляется: ", "Folder kept: ") + path);
            return;
        }

        Directory.Delete(path, recursive: true);
        Log.Write(UiText.S("Удалена папка: ", "Deleted folder: ") + path);
    }
}
