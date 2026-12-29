using Microsoft.Win32;
using System.Security;

namespace DjiMic;

internal static class SignInRegistration
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "DJI Mic Tools";
    private const string LegacyName = "DjiMicTools";

    // A null result means the value is inaccessible or belongs to another command.
    public static bool? Read() => Access(null);
    public static bool? Set(bool enabled) => Access(enabled);

    private static bool? Access(bool? requested)
    {
        if (Environment.ProcessPath is not { } executable) return null;
        string command = StartupPreference.Command(executable);
        try
        {
            using var key = requested == true ? Registry.CurrentUser.CreateSubKey(Key)
                : Registry.CurrentUser.OpenSubKey(Key, writable: requested.HasValue);
            if (key == null) return false;
            object? ReadValue(string name) => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            bool Matches(string name) => command.Equals(ReadValue(name) as string, StringComparison.OrdinalIgnoreCase);
            var value = ReadValue(Name);
            if (value != null && !command.Equals(value as string, StringComparison.OrdinalIgnoreCase))
                return null;

            // Recognize older registrations without renaming them on launch.
            if (requested == true && value == null && !Matches(LegacyName))
            {
                if (command.Length > 260) return false;
                key.SetValue(Name, command, RegistryValueKind.String);
            }
            else if (requested == false)
            {
                if (value != null) key.DeleteValue(Name, throwOnMissingValue: false);
                if (Matches(LegacyName)) key.DeleteValue(LegacyName, throwOnMissingValue: false);
            }

            return Matches(Name) || Matches(LegacyName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }
}
