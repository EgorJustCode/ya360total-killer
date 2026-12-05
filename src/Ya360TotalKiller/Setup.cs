using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Ya360TotalKiller;

internal static class Setup
{
    public static async Task InstallAsync(IReadOnlyList<InstallOption> options, CancellationToken cancellationToken)
    {
        foreach (var option in options)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (option.Zapret)
                    await Zapret.InstallAsync(cancellationToken);
                else
                    await InstallWingetAsync(option, cancellationToken);
            }
            catch (Exception ex)
            {
                Log.Write(option.Name + ": " + ex.Message);
                Net.Open(option.Url);
            }
        }
    }

    public static async Task EnableDefenderAsync(CancellationToken cancellationToken)
    {
        await Proc.RunAsync("sc.exe", "config WinDefend start= auto", 20_000, false, cancellationToken);
        await Proc.RunAsync("sc.exe", "start WinDefend", 30_000, false, cancellationToken);
        await Proc.RunAsync("sc.exe", "config SecurityHealthService start= auto", 20_000, false, cancellationToken);
        await Proc.RunAsync("sc.exe", "start SecurityHealthService", 30_000, false, cancellationToken);
        await Proc.RunAsync(
            "powershell.exe",
            "-NoProfile -Command \"Set-MpPreference -DisableRealtimeMonitoring $false\"",
            60_000,
            false,
            cancellationToken);
        Log.Write(UiText.S(
            "Команда включения Защитника отправлена. Если защита не поднялась, Windows мог её заблокировать.",
            "The Defender enable command was sent. Windows may refuse it."));
    }

    private static async Task InstallWingetAsync(InstallOption option, CancellationToken cancellationToken)
    {
        var winget = await FindWingetAsync(cancellationToken);
        if (winget is null)
        {
            Log.Write(UiText.S("winget не найден, открываю страницу: ", "winget was not found, opening: ") + option.Name);
            Net.Open(option.Url);
            return;
        }

        var args = $"install --id {option.WingetId} -e --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity";
        var result = await Proc.RunAsync(winget, args, 20 * 60 * 1000, false, cancellationToken);
        if (result.ExitCode is 0 or -1978335189)
            Log.Write(option.Name + ": OK");
        else
        {
            Log.Write(option.Name + ": " + result.ExitCode);
            Net.Open(option.Url);
        }
    }

    private static async Task<string?> FindWingetAsync(CancellationToken cancellationToken)
    {
        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WindowsApps",
            "winget.exe");
        if (File.Exists(local))
            return local;

        var result = await Proc.RunAsync("where.exe", "winget", 10_000, false, cancellationToken);
        var line = result.Output.Split('\n').Select(item => item.Trim()).FirstOrDefault(item => item.EndsWith("winget.exe", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(line) ? null : line;
    }
}

internal static class Zapret
{
    private const string Root = @"C:\ProgramData\ya360total-killer\zapret";

    public static async Task InstallAsync(CancellationToken cancellationToken)
    {
        var zipUrl = await LatestZipAsync(cancellationToken);
        var zipPath = Path.Combine(Path.GetTempPath(), "zapret-discord-youtube.zip");
        await Net.DownloadAsync(zipUrl, zipPath, cancellationToken);
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
        Directory.CreateDirectory(Root);
        ZipFile.ExtractToDirectory(zipPath, Root, overwriteFiles: true);
        var home = LocateHome(Root);
        var strategy = FindGeneral(home);
        var exe = FindWinws(home);
        if (strategy is null || exe is null)
        {
            Log.Write(UiText.S(
                "В сборке нет general.bat или winws. Открываю штатное меню service.bat.",
                "general.bat or winws is missing. Opening the bundled service.bat menu."));
            OpenMenu(home);
            return;
        }

        var args = ReadStrategyArgs(strategy);
        if (string.IsNullOrWhiteSpace(args))
        {
            OpenMenu(home);
            return;
        }

        await Proc.RunAsync("netsh.exe", "interface tcp set global timestamps=enabled", 20_000, false, cancellationToken);
        await Proc.RunAsync("sc.exe", "stop zapret", 20_000, false, cancellationToken);
        await Proc.RunAsync("sc.exe", "delete zapret", 20_000, false, cancellationToken);
        var bin = "\\\"" + exe + "\\\" " + args.Replace("\"", "\\\"", StringComparison.Ordinal);
        var create = $"create zapret binPath= \"{bin}\" start= auto DisplayName= \"zapret\"";
        var created = await Proc.RunAsync("sc.exe", create, 20_000, false, cancellationToken);
        if (created.ExitCode != 0)
        {
            OpenMenu(home);
            return;
        }

        await Proc.RunAsync("sc.exe", "description zapret \"Zapret DPI bypass software\"", 20_000, false, cancellationToken);
        using (var key = Registry.LocalMachine.CreateSubKey(@"System\CurrentControlSet\Services\zapret"))
            key.SetValue("zapret-discord-youtube", Path.GetFileNameWithoutExtension(strategy));
        await Proc.RunAsync("sc.exe", "start zapret", 30_000, false, cancellationToken);
        Log.Write(UiText.S("Служба zapret установлена из ", "zapret service installed from ") + Path.GetFileName(strategy));
    }

    private static async Task<string> LatestZipAsync(CancellationToken cancellationToken)
    {
        using var response = await Net.Http.GetAsync(
            "https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest",
            cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        foreach (var asset in json.RootElement.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("zapret-discord-youtube", StringComparison.OrdinalIgnoreCase))
                return asset.GetProperty("browser_download_url").GetString() ?? "";
        }

        throw new InvalidOperationException("zip");
    }

    private static string LocateHome(string root)
    {
        if (File.Exists(Path.Combine(root, "service.bat")))
            return root;
        return Directory.EnumerateDirectories(root).FirstOrDefault(dir => File.Exists(Path.Combine(dir, "service.bat"))) ?? root;
    }

    private static string? FindGeneral(string home)
    {
        var files = Directory.EnumerateFiles(home, "general*.bat", SearchOption.TopDirectoryOnly).ToList();
        return files.FirstOrDefault(file => Path.GetFileName(file).Equals("general.bat", StringComparison.OrdinalIgnoreCase))
               ?? files.FirstOrDefault();
    }

    private static string? FindWinws(string home)
    {
        var bin = Path.Combine(home, "bin");
        foreach (var name in new[] { "winws2.exe", "winws.exe" })
        {
            var path = Path.Combine(bin, name);
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private static string ReadStrategyArgs(string strategy)
    {
        var parts = new List<string> { "--chdir" };
        var capture = false;
        foreach (var raw in File.ReadLines(strategy))
        {
            var line = raw.Trim();
            if (!capture)
            {
                var marker = line.IndexOf("winws", StringComparison.OrdinalIgnoreCase);
                if (!line.StartsWith("start ", StringComparison.OrdinalIgnoreCase) || marker < 0)
                    continue;
                var tail = line[(marker + "winws".Length)..];
                var exeEnd = tail.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                line = exeEnd >= 0 ? tail[(exeEnd + 4)..] : tail;
                capture = true;
            }

            var more = line.EndsWith('^');
            if (more)
                line = line[..^1];
            line = line.Trim().Trim('"').Trim();
            line = ApplyVars(line);
            if (line.Length > 0)
                parts.Add(line);
            if (!more)
                break;
        }

        return parts.Count == 1 ? "" : string.Join(' ', parts);
    }

    private static string ApplyVars(string line) =>
        line.Replace("%BIN%", ".\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%LISTS%", "..\\lists\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%LUA%", "..\\lua\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterTCP%", "12", StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterUDP%", "12", StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilter%", "12", StringComparison.OrdinalIgnoreCase);

    private static void OpenMenu(string home)
    {
        var menu = Path.Combine(home, "service.bat");
        if (!File.Exists(menu))
            return;
        Process.Start(new ProcessStartInfo(menu) { UseShellExecute = true, WorkingDirectory = home });
    }
}

internal static class Sdio
{
    public static async Task OpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            var url = await FindZipAsync(cancellationToken);
            var folder = Path.Combine(Path.GetTempPath(), "ya360total-killer-sdio-" + Guid.NewGuid().ToString("N"));
            var zip = Path.Combine(folder, "sdio.zip");
            await Net.DownloadAsync(url, zip, cancellationToken);
            ZipFile.ExtractToDirectory(zip, folder);
            var exe = FindExe(folder);
            if (exe is null)
                throw new FileNotFoundException("SDIO.exe");
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
            Log.Write(UiText.S("Открыт портативный SDIO: ", "Portable SDIO opened: ") + exe);
        }
        catch (Exception ex)
        {
            Log.Write("SDIO: " + ex.Message);
            Net.Open("https://www.glenn.delahoy.com/snappy-driver-installer-origin/");
        }
    }

    private static async Task<string> FindZipAsync(CancellationToken cancellationToken)
    {
        const string fallback = "https://www.glenn.delahoy.com/downloads/sdio/SDIO_2.0.8.891.zip";
        try
        {
            var html = await Net.Http.GetStringAsync("https://www.glenn.delahoy.com/snappy-driver-installer-origin/", cancellationToken);
            var match = Regex.Match(html, @"https://www\.glenn\.delahoy\.com/downloads/sdio/SDIO_[0-9.]+\.zip", RegexOptions.IgnoreCase);
            if (match.Success)
                return match.Value;
        }
        catch (Exception ex)
        {
            Log.Write("SDIO page: " + ex.Message);
        }

        return fallback;
    }

    private static string? FindExe(string folder)
    {
        var exes = Directory.EnumerateFiles(folder, "SDIO*.exe", SearchOption.AllDirectories)
            .Where(path => path.Contains("backup", StringComparison.OrdinalIgnoreCase) == false)
            .ToList();
        if (Environment.Is64BitOperatingSystem)
        {
            var x64 = exes.FirstOrDefault(path => path.Contains("x64", StringComparison.OrdinalIgnoreCase));
            if (x64 is not null)
                return x64;
        }

        return exes.FirstOrDefault();
    }
}

internal static class CureIt
{
    public static async Task RunAsync(Func<bool> askReboot, CancellationToken cancellationToken)
    {
        Net.Open("https://free.drweb.ru/cureit/");
        var file = await WaitAsync(cancellationToken);
        if (file is null)
        {
            Log.Write(UiText.S(
                "Файл CureIt в загрузках не появился.",
                "The CureIt file did not appear in Downloads."));
            return;
        }

        var shortcut = CreateShortcut(file);
        Log.Write(UiText.S("Ярлык: ", "Shortcut: ") + shortcut);
        if (!askReboot())
        {
            Log.Write(UiText.S("Перезагрузка отменена.", "Reboot cancelled."));
            return;
        }

        var bcdedit = Path.Combine(Environment.SystemDirectory, "bcdedit.exe");
        var set = await Proc.RunAsync(bcdedit, "/set {current} safeboot minimal", 20_000, false, cancellationToken);
        if (set.ExitCode != 0)
        {
            Log.Write(UiText.S("Безопасный режим не включён, перезагрузки нет.", "Safe mode was not set, so the PC was not rebooted."));
            return;
        }

        var clear = "\"" + bcdedit + "\" /deletevalue {current} safeboot";
        using (var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"))
            key.SetValue("Ya360ClearSafeBoot", clear);
        using (var key = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"))
            key.SetValue("Ya360ClearSafeBoot", clear);
        Log.Write(UiText.S("Перезагрузка в безопасный режим.", "Rebooting into safe mode."));
        await Proc.RunAsync("shutdown.exe", "/r /t 0", 15_000, false, cancellationToken);
    }

    private static async Task<string?> WaitAsync(CancellationToken cancellationToken)
    {
        string? pending = null;
        long lastLength = -1;
        var stable = 0;
        for (var i = 0; i < 1800 && !cancellationToken.IsCancellationRequested; i++)
        {
            var found = Newest();
            if (found is null)
            {
                pending = null;
                lastLength = -1;
                stable = 0;
            }
            else
            {
                var length = new FileInfo(found).Length;
                if (length >= 1_000_000 && found == pending && length == lastLength)
                    stable++;
                else
                    stable = 0;
                pending = found;
                lastLength = length;
                if (stable >= 1)
                    return found;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }

        return null;
    }

    private static string? Newest()
    {
        var folders = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        };
        return folders
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.exe"))
            .Where(IsCureIt)
            .OrderByDescending(path => File.GetLastWriteTimeUtc(path))
            .FirstOrDefault();
    }

    private static bool IsCureIt(string path)
    {
        var name = Path.GetFileName(path);
        return name.Contains("cureit", StringComparison.OrdinalIgnoreCase) ||
               (name.Contains("drweb", StringComparison.OrdinalIgnoreCase) && name.Contains("cure", StringComparison.OrdinalIgnoreCase));
    }

    private static string CreateShortcut(string exe)
    {
        var name = UiText.S("Запустить проверку", "Run scan");
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        var linkPath = Path.Combine(desktop, name + ".lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(linkPath);
        link.TargetPath = exe;
        link.WorkingDirectory = Path.GetDirectoryName(exe)!;
        link.Description = name;
        link.Save();
        return linkPath;
    }
}
