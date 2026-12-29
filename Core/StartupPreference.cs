namespace DjiMic;

public sealed class StartupPreference(string directory)
{
    private readonly string hiddenFile = Path.Combine(directory, "start-hidden");
    public bool ShowWindow => !File.Exists(hiddenFile);

    public bool Save(bool showWindow)
    {
        try
        {
            if (showWindow)
            {
                if (!ShowWindow) File.Delete(hiddenFile);
            }
            else if (ShowWindow)
            {
                Directory.CreateDirectory(directory);
                using var marker = new FileStream(hiddenFile, FileMode.CreateNew, FileAccess.Write);
            }
            return ShowWindow == showWindow;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public const string SignInArgument = "--sign-in";
    public static bool ShouldReopen(string[] arguments) => arguments is not [_, SignInArgument];
    public static string Command(string executable) => $"\"{executable}\" {SignInArgument}";
}
