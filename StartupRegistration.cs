using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;

internal static class StartupRegistration
{
    private const string ShortcutName = "SteamLink-Discord-Tray.lnk";
    private const string StateName = "startup-registered";

    internal static bool TryRegisterForCurrentUser(string executablePath)
    {
        string startupDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (startupDirectory.Length == 0 || localAppData.Length == 0)
            return false;

        return TryRegister(executablePath, startupDirectory, Path.Combine(localAppData, "SteamLink-Discord"));
    }

    internal static bool TryRegister(string executablePath, string startupDirectory, string stateDirectory)
    {
        try
        {
            string statePath = Path.Combine(stateDirectory, StateName);
            if (File.Exists(statePath))
                return true;

            Directory.CreateDirectory(stateDirectory);
            string shortcutPath = Path.Combine(startupDirectory, ShortcutName);
            if (!File.Exists(shortcutPath))
                SaveNewShortcut(executablePath, shortcutPath, stateDirectory);

            // Remember the first registration even if the user later removes the shortcut.
            using (File.Open(statePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (SecurityException) { return false; }
        catch (COMException) { return false; }
    }

    private static void SaveNewShortcut(string executablePath, string shortcutPath, string stateDirectory)
    {
        string stagedShortcut = Path.Combine(stateDirectory, Guid.NewGuid().ToString("N") + ".lnk");
        try
        {
            CreateShortcut(executablePath, stagedShortcut);
            try
            {
                File.Move(stagedShortcut, shortcutPath);
            }
            catch (IOException)
            {
                // Keep any existing registration if another launcher created it in the meantime.
                if (!File.Exists(shortcutPath))
                    throw;
            }
        }
        finally
        {
            File.Delete(stagedShortcut);
        }
    }

    private static void CreateShortcut(string executablePath, string shortcutPath)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = Activator.CreateInstance(shellType);
        object shortcut = null;
        try
        {
            shortcut = ((dynamic)shell).CreateShortcut(shortcutPath);
            dynamic link = shortcut;
            link.TargetPath = executablePath;
            link.WorkingDirectory = Path.GetDirectoryName(executablePath);
            link.Description = DiscordTrayApplication.AppName;
            link.IconLocation = executablePath + ",0";
            link.Save();
        }
        finally
        {
            if (shortcut != null)
                Marshal.ReleaseComObject(shortcut);
            Marshal.ReleaseComObject(shell);
        }
    }
}
