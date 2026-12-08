using Hi3Helper.Plugin.Core.Management;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus.Management;

/// <summary>
/// Game manager for the Steam version of Limbus Company.
/// Installation, updates and file verification are all handled by Steam itself,
/// so this manager only detects the Steam installation and reports its state.
/// Launching is implemented separately in <c>Exports.Ext1Update1.cs</c>
/// via <c>steam://rungameid/1973530</c>.
/// </summary>
[GeneratedComClass]
internal partial class LimbusGameManager : GameManagerBase
{
    protected override HttpClient ApiResponseHttpClient { get; set; } = new();

    // Steam keeps the game up to date by itself, so the plugin never reports
    // a preload or an update; ApiGameVersion mirrors the installed build.
    protected override bool HasPreload => false;
    protected override bool HasUpdate => false;

    protected override bool IsInstalled =>
        !string.IsNullOrEmpty(CurrentGameInstallPath) &&
        File.Exists(Path.Combine(CurrentGameInstallPath, SteamLibrary.LimbusExecutableName));

    protected override void SetCurrentGameVersionInner(in GameVersion gameVersion) => CurrentGameVersion = gameVersion;

    protected override void SetGamePathInner(string gamePath)
    {
        CurrentGameInstallPath = gamePath;
        RefreshVersionFromGamePath();
    }

    public override void LoadConfig() => DetectSteamInstall();

    public override void SaveConfig()
    {
        // Nothing to persist: the install location and version always come from Steam.
    }

    protected override Task<int> InitAsync(CancellationToken token)
    {
        DetectSteamInstall();
        return Task.FromResult(0);
    }

    protected override Task<string?> FindExistingInstallPathAsyncInner(CancellationToken token)
    {
        DetectSteamInstall();
        return Task.FromResult(CurrentGameInstallPath);
    }

    /// <summary>Detects the game in the local Steam libraries and refreshes path + version.</summary>
    internal void DetectSteamInstall()
    {
        string? gamePath = SteamLibrary.FindGameInstallPath(out Dictionary<string, string> manifest);
        if (gamePath == null)
        {
            return;
        }

        CurrentGameInstallPath = gamePath;

        // Expose the Steam buildid as the game version (e.g. build 19876543 -> version "19876543").
        if (manifest.TryGetValue("buildid", out string? buildIdText) &&
            int.TryParse(buildIdText, out int buildId) && buildId > 0)
        {
            CurrentGameVersion = new GameVersion(buildId);
            ApiGameVersion = CurrentGameVersion;
        }
    }

    private void RefreshVersionFromGamePath()
    {
        if (!string.IsNullOrEmpty(CurrentGameInstallPath) &&
            SteamLibrary.TryGetBuildIdFromGamePath(CurrentGameInstallPath, out int buildId))
        {
            CurrentGameVersion = new GameVersion(buildId);
            ApiGameVersion = CurrentGameVersion;
        }
    }
}
