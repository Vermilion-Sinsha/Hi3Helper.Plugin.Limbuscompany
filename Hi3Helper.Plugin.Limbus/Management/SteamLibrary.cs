using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;

namespace Hi3Helper.Plugin.Limbus.Management;

/// <summary>
/// Minimal read-only access to a local Steam installation:
/// finds library folders from <c>steamapps/libraryfolders.vdf</c> and reads
/// <c>steamapps/appmanifest_&lt;AppID&gt;.acf</c> files. No JSON / VDF library is used
/// so the plugin stays reflection-free and NativeAOT friendly.
/// </summary>
internal static class SteamLibrary
{
    internal const int LimbusAppId = 1973530;
    internal const string LimbusExecutableName = "LimbusCompany.exe";
    internal const string LimbusDefaultInstallDirName = "Limbus Company";

    /// <summary>Gets the Steam client install path from the registry, or a default location.</summary>
    internal static string? GetSteamPath()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Valve\Steam");
            if (key?.GetValue("SteamPath") is string steamPath && Directory.Exists(steamPath))
            {
                return steamPath.Replace('/', '\\');
            }
        }
        catch
        {
            // Registry access is best-effort only; fall through to the default path.
        }

        string defaultPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return Directory.Exists(defaultPath) ? defaultPath : null;
    }

    /// <summary>Enumerates every Steam library root (the main Steam folder plus additional libraries).</summary>
    internal static IEnumerable<string> GetLibraryPaths(string steamPath)
    {
        yield return steamPath;

        string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath))
        {
            yield break;
        }

        string content;
        try
        {
            content = File.ReadAllText(vdfPath);
        }
        catch
        {
            yield break;
        }

        foreach (string path in GetAllVdfValues(content, "path"))
        {
            string normalized = path.Replace("\\\\", "\\");
            if (!string.Equals(normalized, steamPath, StringComparison.OrdinalIgnoreCase))
            {
                yield return normalized;
            }
        }
    }

    /// <summary>
    /// Finds the Limbus Company install directory (<c>.../steamapps/common/Limbus Company</c>)
    /// and, when found, also returns the parsed appmanifest values (buildid, SizeOnDisk, ...).
    /// </summary>
    internal static string? FindGameInstallPath(out Dictionary<string, string> appManifest)
    {
        appManifest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string? steamPath = GetSteamPath();
        if (steamPath == null)
        {
            return null;
        }

        foreach (string libraryPath in GetLibraryPaths(steamPath))
        {
            string acfPath = Path.Combine(libraryPath, "steamapps", $"appmanifest_{LimbusAppId}.acf");
            if (!File.Exists(acfPath))
            {
                continue;
            }

            string content;
            try
            {
                content = File.ReadAllText(acfPath);
            }
            catch
            {
                continue;
            }

            string installDirName = GetVdfValue(content, "installdir") ?? LimbusDefaultInstallDirName;
            string gamePath = Path.Combine(libraryPath, "steamapps", "common", installDirName);
            if (!File.Exists(Path.Combine(gamePath, LimbusExecutableName)))
            {
                continue;
            }

            foreach (string key in (string[])["appid", "installdir", "buildid", "SizeOnDisk", "LastUpdated", "StateFlags"])
            {
                if (GetVdfValue(content, key) is { } value)
                {
                    appManifest[key] = value;
                }
            }

            return gamePath;
        }

        return null;
    }

    /// <summary>Reads the appmanifest next to a manually selected game folder and returns its buildid, if any.</summary>
    internal static bool TryGetBuildIdFromGamePath(string gamePath, out int buildId)
    {
        buildId = 0;

        // A game folder is <library>/steamapps/common/<installdir>,
        // so its appmanifest sits two levels up, inside steamapps/.
        string? commonDir = Path.GetDirectoryName(gamePath.TrimEnd('\\', '/'));
        string? steamAppsDir = commonDir == null ? null : Path.GetDirectoryName(commonDir);
        if (steamAppsDir == null)
        {
            return false;
        }

        string acfPath = Path.Combine(steamAppsDir, $"appmanifest_{LimbusAppId}.acf");
        if (!File.Exists(acfPath))
        {
            return false;
        }

        try
        {
            string content = File.ReadAllText(acfPath);
            return int.TryParse(GetVdfValue(content, "buildid"), out buildId) && buildId > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Reads the appmanifest next to a manually selected game folder and returns its StateFlags, if any.</summary>
    internal static bool TryGetStateFlagsFromGamePath(string gamePath, out int stateFlags)
    {
        stateFlags = 0;

        // A game folder is <library>/steamapps/common/<installdir>,
        // so its appmanifest sits two levels up, inside steamapps/.
        string? commonDir = Path.GetDirectoryName(gamePath.TrimEnd('\\', '/'));
        string? steamAppsDir = commonDir == null ? null : Path.GetDirectoryName(commonDir);
        if (steamAppsDir == null)
        {
            return false;
        }

        string acfPath = Path.Combine(steamAppsDir, $"appmanifest_{LimbusAppId}.acf");
        if (!File.Exists(acfPath))
        {
            return false;
        }

        try
        {
            string content = File.ReadAllText(acfPath);
            return int.TryParse(GetVdfValue(content, "StateFlags"), out stateFlags);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Returns the first <c>"key" "value"</c> pair value in VDF/ACF text, or null.</summary>
    internal static string? GetVdfValue(string content, string key)
    {
        foreach (string value in GetAllVdfValues(content, key))
        {
            return value;
        }

        return null;
    }

    /// <summary>Enumerates every <c>"key" "value"</c> pair value in VDF/ACF text.</summary>
    internal static IEnumerable<string> GetAllVdfValues(string content, string key)
    {
        string needle = $"\"{key}\"";
        int index = 0;
        while ((index = content.IndexOf(needle, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            index += needle.Length;

            int valueStart = content.IndexOf('"', index);
            if (valueStart < 0)
            {
                yield break;
            }

            int valueEnd = content.IndexOf('"', valueStart + 1);
            if (valueEnd < 0)
            {
                yield break;
            }

            yield return content[(valueStart + 1)..valueEnd];
            index = valueEnd + 1;
        }
    }
}
