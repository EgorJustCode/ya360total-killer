using Microsoft.Win32;

namespace Ya360TotalKiller;

internal enum Family
{
    Avast,
    Qihoo,
    Yandex,
    PirateLauncher,
    Pup,
}

internal enum FoundKind
{
    Program,
    Shortcut,
    Startup,
}

internal sealed class FoundItem
{
    public required string Caption { get; init; }
    public required FoundKind Kind { get; init; }
    public Family? Family { get; init; }
    public bool ShortcutOnly { get; init; }
    public bool CheckedByDefault { get; init; }
    public string? UninstallCommand { get; init; }
    public string? InstallLocation { get; init; }
    public string? FileToDelete { get; init; }
    public RegistryHive Hive { get; init; }
    public RegistryView View { get; init; }
    public string? RunSubKey { get; init; }
    public string? RunValue { get; init; }
    public string MatchText { get; init; } = "";

    public override string ToString() => Caption;
}

internal sealed record InstallOption(
    string CategoryRu,
    string CategoryEn,
    string Name,
    string WingetId,
    string Url,
    bool DefaultChecked,
    bool Zapret = false);

internal static class Catalog
{
    public static IReadOnlyList<InstallOption> InstallOptions { get; } =
    [
        new("Повседневное", "Everyday", "Google Chrome", "Google.Chrome", "https://www.google.com/chrome/", true),
        new("Повседневное", "Everyday", "7-Zip", "7zip.7zip", "https://www.7-zip.org/", true),
        new("Повседневное", "Everyday", "VLC", "VideoLAN.VLC", "https://www.videolan.org/vlc/", true),
        new("Повседневное", "Everyday", "Firefox", "Mozilla.Firefox", "https://www.mozilla.org/firefox/", false),
        new("Повседневное", "Everyday", "Telegram", "Telegram.TelegramDesktop", "https://desktop.telegram.org/", false),
        new("Повседневное", "Everyday", "LibreOffice", "TheDocumentFoundation.LibreOffice", "https://www.libreoffice.org/download/", false),
        new("Повседневное", "Everyday", "SumatraPDF", "SumatraPDF.SumatraPDF", "https://www.sumatrapdfreader.org/download-free-pdf-viewer", false),
        new("Общение", "Chat", "Discord", "Discord.Discord", "https://discord.com/download", false),
        new("Общение", "Chat", "Zoom", "Zoom.Zoom", "https://zoom.us/download", false),
        new("Игры", "Games", "Steam", "Valve.Steam", "https://store.steampowered.com/about/", false),
        new("Игры", "Games", "Roblox", "Roblox.Roblox", "https://www.roblox.com/download", false),
        new("Игры", "Games", "Prism Launcher", "PrismLauncher.PrismLauncher", "https://prismlauncher.org/download/", false),
        new("Игры", "Games", "Epic Games Launcher", "EpicGames.EpicGamesLauncher", "https://store.epicgames.com/download", false),
        new("Графика", "Graphics", "Blender", "BlenderFoundation.Blender", "https://www.blender.org/download/", false),
        new("Графика", "Graphics", "GIMP", "GIMP.GIMP", "https://www.gimp.org/downloads/", false),
        new("Графика", "Graphics", "Krita", "KDE.Krita", "https://krita.org/en/download/", false),
        new("Запись экрана", "Screen recording", "OBS Studio", "OBSProject.OBSStudio", "https://obsproject.com/download", false),
        new("Система", "System", "PowerToys", "Microsoft.PowerToys", "https://github.com/microsoft/PowerToys/releases/latest", false),
        new("Интернет", "Internet", "zapret", "", "https://github.com/Flowseal/zapret-discord-youtube", false, Zapret: true),
    ];

    public static Family? MatchProgram(string? displayName, string? publisher)
    {
        var name = Norm(displayName);
        if (name.Length == 0 || IsProtectedName(name))
            return null;

        var text = name + " " + Norm(publisher);
        if (ContainsAny(text, "avast") || ContainsWord(text, "avg"))
            return Family.Avast;
        if (ContainsAny(text, "360 total", "qihoo", "360safe", "360 security", "360 extreme"))
            return Family.Qihoo;
        if (ContainsAny(text, "yandex", "яндекс"))
            return Family.Yandex;
        if (IsPirateLauncher(text))
            return Family.PirateLauncher;
        if (IsPup(text))
            return Family.Pup;
        return null;
    }

    public static bool IsProtectedName(string normalizedName)
    {
        if (normalizedName.Contains("legacy") &&
            normalizedName.Contains("launcher") &&
            !normalizedName.Contains("tlauncher") &&
            !normalizedName.Contains("klauncher"))
            return true;

        return ContainsAny(
            normalizedName,
            "prism launcher",
            "multimc",
            "atlauncher",
            "curseforge",
            "modrinth",
            "minecraft launcher",
            "kaspersky",
            "eset",
            "nod32",
            "norton",
            "mcafee",
            "windows defender",
            "microsoft defender",
            "защитник windows",
            "lesta",
            "wargaming",
            "world of tanks",
            "мир танков",
            "мир кораблей");
    }

    public static bool TextMatches(string? text, Family family)
    {
        var value = Norm(text);
        return family switch
        {
            Family.Avast => ContainsAny(value, "avast") || ContainsWord(value, "avg"),
            Family.Qihoo => ContainsAny(value, "360 total", "qihoo", "360safe", "zhudongfangyu", "qhwatch", "360rp", "360sd"),
            Family.Yandex => ContainsAny(value, "yandex", "яндекс"),
            Family.PirateLauncher => IsPirateLauncher(value),
            Family.Pup => IsPup(value),
            _ => false,
        };
    }

    public static bool ServiceMatches(string? serviceName, string? displayName, Family family)
    {
        var name = Norm(serviceName);
        if (name is "windefend" or "wscsvc" or "securityhealthservice" or "mpssvc" or "bfe" or "dhcp" or "dnscache" or "eventlog" or "rpcss" or "zapret" or "windivert")
            return false;

        var display = Norm(displayName);
        var both = name + " " + display;
        return family switch
        {
            Family.Avast => name.StartsWith("asw", StringComparison.Ordinal) ||
                            name.StartsWith("avast", StringComparison.Ordinal) ||
                            name.StartsWith("avg", StringComparison.Ordinal) ||
                            both.Contains("avast", StringComparison.Ordinal) ||
                            ContainsWord(display, "avg"),
            Family.Qihoo => ContainsAny(both, "qihoo", "zhudongfangyu", "qhwatch", "360rp", "360sd", "360fs"),
            Family.Yandex => ContainsAny(both, "yandex", "яндекс"),
            Family.PirateLauncher => ContainsAny(both, "tlauncher", "klauncher", "flauncher"),
            Family.Pup => ContainsAny(both, "amigo", "амиго", "mailru", "sputnik", "спутник"),
            _ => false,
        };
    }

    public static bool FolderMatches(string? folderName, Family family)
    {
        var name = Norm(folderName);
        return family switch
        {
            Family.Avast => name is "avast" or "avast software" or "avg",
            Family.Qihoo => name is "360" or "360safe" or "qihoo" or "qihoo 360",
            Family.Yandex => name is "yandex" or "yandexbrowser" or "яндекс",
            Family.PirateLauncher => name is "tlauncher" or "klauncher" or "flauncher",
            Family.Pup => name is "amigo" or "амиго" or "mail.ru" or "mailru" or "sputnik" or "спутник",
            _ => false,
        };
    }

    public static bool IsFakeGameShortcutName(string? name)
    {
        var value = Norm(name);
        if (value.Contains("мир танков") || value.Contains("world of tanks") || value.Contains("танки онлайн") || value.Contains("tanki online"))
            return true;
        return value is "танки" or "tanks" || value.StartsWith("танки ", StringComparison.Ordinal) || value.StartsWith("tanks ", StringComparison.Ordinal);
    }

    public static bool IsGameBinary(string? target)
    {
        var value = Norm(target);
        return ContainsAny(value, "worldoftanks", "wgc.exe", "lgc.exe", "lesta", "wargaming", "gamecenter");
    }

    public static bool IsBrowserTarget(string? target, string? arguments)
    {
        var value = Norm(target);
        var args = Norm(arguments);
        if (value.StartsWith("http://", StringComparison.Ordinal) || value.StartsWith("https://", StringComparison.Ordinal))
            return true;
        if (args.Contains("http://") || args.Contains("https://"))
            return ContainsAny(value, "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "browser.exe", "launcher.exe", "iexplore.exe");
        return false;
    }

    public static string Norm(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";
        return value.Trim().ToLowerInvariant().Replace('ё', 'е');
    }

    private static bool IsPirateLauncher(string text) =>
        ContainsAny(text, "tlauncher", "klauncher", "flauncher");

    private static bool IsPup(string text) =>
        ContainsAny(
            text,
            "amigo",
            "амиго",
            "sputnik",
            "спутник",
            "mail.ru",
            "mailru",
            "агент mail",
            "ask toolbar",
            "babylon",
            "conduit",
            "advanced systemcare",
            "driver booster");

    private static bool ContainsAny(string text, params string[] tokens) =>
        tokens.Any(token => text.Contains(token, StringComparison.Ordinal));

    private static bool ContainsWord(string text, string word)
    {
        var index = 0;
        while ((index = text.IndexOf(word, index, StringComparison.Ordinal)) >= 0)
        {
            var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var after = index + word.Length >= text.Length || !char.IsLetterOrDigit(text[index + word.Length]);
            if (before && after)
                return true;
            index += word.Length;
        }

        return false;
    }
}
