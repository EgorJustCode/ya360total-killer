namespace Ya360TotalKiller;

internal static class UiText
{
    public static bool English { get; set; }

    public static string S(string ru, string en) => English ? en : ru;
}
