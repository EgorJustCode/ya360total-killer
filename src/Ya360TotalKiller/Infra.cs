using System.Diagnostics;
using System.Text;

namespace Ya360TotalKiller;

internal static class Log
{
    private static readonly object Gate = new();
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ya360total-killer",
        "ya360total-killer.log");

    public static event Action<string>? LineWritten;

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}";
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // The window still shows the line if the log file is locked.
            }
        }

        LineWritten?.Invoke(line);
    }
}

internal static class Net
{
    public static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ya360total-killer/0.5");
        return http;
    }

    public static void Open(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        Log.Write(UiText.S("Открыто: ", "Opened: ") + url);
    }

    public static async Task DownloadAsync(string url, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Log.Write(UiText.S("Скачивание: ", "Downloading: ") + url);
        await using var stream = await Http.GetStreamAsync(url, cancellationToken);
        await using var file = File.Create(destination);
        await stream.CopyToAsync(file, cancellationToken);
        TryUnblock(destination);
    }

    private static void TryUnblock(string path)
    {
        try
        {
            File.Delete(path + ":Zone.Identifier");
        }
        catch
        {
            // A missing mark is fine.
        }
    }
}

internal readonly record struct ProcResult(int ExitCode, string Output);

internal static class Proc
{
    public static async Task<ProcResult> RunAsync(
        string fileName,
        string arguments,
        int timeoutMs,
        bool shell,
        CancellationToken cancellationToken)
    {
        Log.Write($"> {fileName} {arguments}");
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = shell,
            CreateNoWindow = !shell,
        };
        if (!shell)
        {
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
        }

        using var process = Process.Start(psi) ?? throw new InvalidOperationException(fileName);
        var output = "";
        if (!shell)
        {
            var stdout = Consume(process.StandardOutput);
            var stderr = Consume(process.StandardError);
            await WaitAsync(process, timeoutMs, cancellationToken);
            var outText = await stdout;
            var errText = await stderr;
            output = (outText + "\n" + errText).Trim();
            if (output.Length > 0)
                Log.Write(Trim(output));
        }
        else
        {
            await WaitAsync(process, timeoutMs, cancellationToken);
        }

        return new ProcResult(process.HasExited ? process.ExitCode : -1, output);
    }

    private static async Task WaitAsync(Process process, int timeoutMs, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(timeoutMs);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            Log.Write(UiText.S("Превышено время ожидания процесса.", "The process timed out."));
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // The process may already have exited.
            }
        }
    }

    private static Task<string> Consume(StreamReader reader) => Task.Run(reader.ReadToEnd);

    private static string Trim(string text)
    {
        text = text.Trim();
        return text.Length <= 4000 ? text : text[..4000];
    }
}

internal static class SafePath
{
    public static bool IsDeletableDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch
        {
            return false;
        }

        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
            return false;
        if (string.Equals(TrimDir(full), TrimDir(root), StringComparison.OrdinalIgnoreCase))
            return false;

        var allowed = AllowedRoots();
        if (!allowed.Any(item => IsUnder(full, item)))
            return false;
        if (allowed.Any(item => string.Equals(TrimDir(full), TrimDir(item), StringComparison.OrdinalIgnoreCase)))
            return false;

        try
        {
            if (Directory.Exists(full) && File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint))
                return false;
        }
        catch
        {
            return false;
        }

        return true;
    }

    public static IEnumerable<string> AllowedRoots()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };
        foreach (var root in roots)
        {
            if (!string.IsNullOrWhiteSpace(root))
                yield return root;
        }

        var users = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (!string.IsNullOrWhiteSpace(users) && Directory.Exists(users))
        {
            foreach (var user in Directory.EnumerateDirectories(users))
            {
                var name = Path.GetFileName(user);
                if (name.Equals("Public", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Default User", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("All Users", StringComparison.OrdinalIgnoreCase))
                    continue;

                yield return Path.Combine(user, "AppData", "Local");
                yield return Path.Combine(user, "AppData", "LocalLow");
                yield return Path.Combine(user, "AppData", "Roaming");
            }
        }
    }

    public static bool IsUnder(string path, string root)
    {
        var full = TrimDir(Path.GetFullPath(path));
        var basePath = TrimDir(Path.GetFullPath(root));
        return full.StartsWith(basePath + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static string TrimDir(string path) => path.TrimEnd('\\', '/');
}

internal static class Commands
{
    public static (string FileName, string Arguments) Split(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            if (end > 1)
                return (command[1..end], command[(end + 1)..].Trim());
        }

        var space = command.IndexOf(' ');
        return space < 0 ? (command, "") : (command[..space], command[(space + 1)..].Trim());
    }

    public static string PreferQuiet(string? quiet, string? normal)
    {
        if (!string.IsNullOrWhiteSpace(quiet))
            return quiet.Trim();
        if (string.IsNullOrWhiteSpace(normal))
            return "";

        var command = normal.Trim();
        var (file, args) = Split(command);
        var name = Path.GetFileName(file);
        if (name.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) &&
            args.IndexOf("/q", StringComparison.OrdinalIgnoreCase) < 0)
            return command + " /qn /norestart";
        if (name.StartsWith("unins", StringComparison.OrdinalIgnoreCase) && args.Length == 0)
            return command + " /VERYSILENT /NORESTART";
        return command;
    }
}
