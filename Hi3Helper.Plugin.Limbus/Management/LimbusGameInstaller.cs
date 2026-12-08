using Hi3Helper.Plugin.Core.Management;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus.Management;

/// <summary>
/// Installer for the Steam version of Limbus Company.
/// Steam owns the actual download, so every operation is delegated to a
/// <c>steam://</c> protocol URL and then waits until Steam's own state
/// (the appmanifest) reflects the result:
/// <list type="bullet">
/// <item>Install   -> <c>steam://install/1973530</c></item>
/// <item>Update    -> <c>steam://rungameid/1973530</c> (Steam updates before launching; close the game to finish)</item>
/// <item>Preload   -> not supported by Steam for this title</item>
/// <item>Uninstall -> <c>steam://uninstall/1973530</c></item>
/// </list>
/// </summary>
[GeneratedComClass]
internal partial class LimbusGameInstaller(IGameManager? gameManager) : GameInstallerBase(gameManager)
{
    private const string SteamRunUri = "steam://rungameid/1973530"; // 1973530 = SteamLibrary.LimbusAppId

    protected override Task<long> GetGameSizeAsyncInner(GameInstallerKind gameInstallerKind, CancellationToken token)
        => Task.FromResult(GetSizeOnDisk());

    protected override Task<long> GetGameDownloadedSizeAsyncInner(GameInstallerKind gameInstallerKind, CancellationToken token)
        => Task.FromResult(GetSizeOnDisk());

    protected override async Task StartInstallAsyncInner(InstallProgressDelegate? progressDelegate, InstallProgressStateDelegate? progressStateDelegate, CancellationToken token)
    {
        progressStateDelegate?.Invoke(InstallProgressState.Preparing);
        OpenSteamUri($"steam://install/{SteamLibrary.LimbusAppId}");

        // Wait until Steam finishes installing (the executable appears on disk).
        progressStateDelegate?.Invoke(InstallProgressState.Download);
        await WaitUntilAsync(() => FindInstalledPath() != null, token);

        progressStateDelegate?.Invoke(InstallProgressState.Completed);
    }

    protected override async Task StartUpdateAsyncInner(InstallProgressDelegate? progressDelegate, InstallProgressStateDelegate? progressStateDelegate, CancellationToken token)
    {
        // Opening the game makes Steam apply any pending update first.
        // If the game is already running, Steam queues the update for the next launch instead.
        progressStateDelegate?.Invoke(InstallProgressState.Updating);
        OpenSteamUri(SteamRunUri);
        await Task.Delay(TimeSpan.FromSeconds(5), token);
        progressStateDelegate?.Invoke(InstallProgressState.Completed);
    }

    protected override Task StartPreloadAsyncInner(InstallProgressDelegate? progressDelegate, InstallProgressStateDelegate? progressStateDelegate, CancellationToken token)
    {
        // Steam does not offer preloading for this title through the plugin API.
        return Task.CompletedTask;
    }

    protected override async Task UninstallAsyncInner(CancellationToken token)
    {
        OpenSteamUri($"steam://uninstall/{SteamLibrary.LimbusAppId}");

        // Steam asks the user for confirmation; wait until the files are gone (or the wait is cancelled).
        await WaitUntilAsync(() => FindInstalledPath() == null, token);
    }

    public override void Dispose()
    {
        // Nothing to dispose: this installer holds no unmanaged or network resources.
    }

    private static long GetSizeOnDisk()
    {
        SteamLibrary.FindGameInstallPath(out Dictionary<string, string> manifest);
        return manifest.TryGetValue("SizeOnDisk", out string? sizeText) &&
               long.TryParse(sizeText, out long size)
            ? size
            : 0L;
    }

    private static string? FindInstalledPath()
        => SteamLibrary.FindGameInstallPath(out _);

    private static void OpenSteamUri(string uri)
    {
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken token)
    {
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token);
        }
    }
}
