using Hi3Helper.Plugin.Core.Utility;
using Hi3Helper.Plugin.Limbus.Management;
using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Hi3Helper.Plugin.Limbus;

/// <summary>
/// Game launch implementation (Plugin API v0.1-update1 exports).
/// The game itself is owned by Steam. Launching starts
/// <c>LimbusCompany.exe</c> directly when the Steam client is running and no
/// update is pending (so the process exists immediately for Collapse's
/// running-state/playtime watcher, while the session still registers with
/// Steam); otherwise it falls back to opening <c>steam://rungameid/1973530</c>.
/// Either way the real game process is tracked so Collapse can show the
/// running state, wait for exit and kill the game like with any other plugin.
/// </summary>
public partial class LimbusCompany
{
    private const string SteamRunUri = "steam://rungameid/1973530"; // 1973530 = SteamLibrary.LimbusAppId
    private const string GameProcessName = "LimbusCompany";

    /// <inheritdoc/>
    protected override (bool IsSupported, Task<bool> Task) LaunchGameFromGameManagerCoreAsync(GameManagerExtension.RunGameFromGameManagerContext context, string? startArgument, bool isRunBoosted, ProcessPriorityClass processPriority, CancellationToken token)
    {
        return (true, Impl());

        async Task<bool> Impl()
        {
            string? gamePath = GetGamePathFromContext(context);

            // Preferred path: start the game executable directly (the way the
            // launcher expects plugin games to be launched). Collapse starts its
            // playtime/running-state watcher immediately after the Play request
            // and only tracks the session if the game process already exists at
            // that moment; a steam:// launch spawns the process seconds later,
            // which the watcher misses, so playtime was never recorded.
            // Starting the exe of an installed Steam game still registers the
            // session with the running Steam client, so Steam-side playtime
            // tracking keeps working. The steam:// URI below remains as the
            // fallback for cases where a direct start is not safe (Steam not
            // running, or an update pending / in progress in the appmanifest).
            if (TryStartGameExecutableDirectly(gamePath, startArgument, isRunBoosted, processPriority, out Process? directProcess))
            {
                using (directProcess)
                {
                    await directProcess!.WaitForExitAsync(token);
                }

                return true;
            }

            // Additional launch arguments are passed through Steam's rungameid format:
            // steam://rungameid/<AppID>//<arguments>
            string launchUri = string.IsNullOrWhiteSpace(startArgument)
                ? SteamRunUri
                : $"{SteamRunUri}//{startArgument}";

            using Process? steamProcess = Process.Start(new ProcessStartInfo(launchUri) { UseShellExecute = true });
            if (steamProcess == null)
            {
                InstanceLogger.LogError("[LimbusCompany::LaunchGame] Failed to open Steam URI: {Uri}", launchUri);
                return false;
            }

            // Steam may need a while to start, update the game and spawn the process.
            // Wait up to 3 minutes for LimbusCompany.exe to appear, then until it exits.
            DateTime deadline = DateTime.UtcNow.AddMinutes(3);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), token);

                using Process? gameProcess = FindGameProcess(gamePath);
                if (gameProcess == null)
                {
                    continue;
                }

                await gameProcess.WaitForExitAsync(token);
                return true;
            }

            // The launch request was accepted by Steam even if the process did not
            // appear in time (e.g. Steam is waiting on a login or an update prompt).
            InstanceLogger.LogInformation("[LimbusCompany::LaunchGame] Steam accepted the launch request, but the game process did not appear within 3 minutes.");
            return true;
        }
    }

    /// <inheritdoc/>
    protected override bool IsGameRunningCore(GameManagerExtension.RunGameFromGameManagerContext context, out bool isGameRunning, out DateTime gameStartTime)
    {
        isGameRunning = false;
        gameStartTime = default;

        using Process? process = FindGameProcess(GetGamePathFromContext(context));
        if (process == null)
        {
            return true;
        }

        isGameRunning = true;
        try
        {
            gameStartTime = process.StartTime;
        }
        catch
        {
            gameStartTime = default;
        }

        return true;
    }

    /// <inheritdoc/>
    protected override (bool IsSupported, Task<bool> Task) WaitRunningGameCoreAsync(GameManagerExtension.RunGameFromGameManagerContext context, CancellationToken token)
    {
        return (true, Impl());

        async Task<bool> Impl()
        {
            using Process? process = FindGameProcess(GetGamePathFromContext(context));
            if (process == null)
            {
                return true;
            }

            await process.WaitForExitAsync(token);
            return true;
        }
    }

    /// <inheritdoc/>
    protected override bool KillRunningGameCore(GameManagerExtension.RunGameFromGameManagerContext context, out bool wasGameRunning, out DateTime gameStartTime)
    {
        wasGameRunning = false;
        gameStartTime = default;

        using Process? process = FindGameProcess(GetGamePathFromContext(context));
        if (process == null)
        {
            return true;
        }

        wasGameRunning = true;
        try
        {
            gameStartTime = process.StartTime;
        }
        catch
        {
            gameStartTime = default;
        }

        process.Kill();
        return true;
    }

    /// <summary>
    /// Starts <c>LimbusCompany.exe</c> directly when that is safe: the executable
    /// exists, the Steam client is running (so the session still registers with
    /// Steam) and the appmanifest shows the game fully installed with no update
    /// pending or in progress. Returns false (and the caller falls back to the
    /// steam:// URI) when any condition is not met.
    /// </summary>
    private bool TryStartGameExecutableDirectly(string? gamePath, string? startArgument, bool isRunBoosted, ProcessPriorityClass processPriority, out Process? process)
    {
        process = null;

        if (string.IsNullOrEmpty(gamePath))
        {
            return false;
        }

        string exePath = Path.Combine(gamePath, SteamLibrary.LimbusExecutableName);
        if (!File.Exists(exePath))
        {
            return false;
        }

        if (!IsSteamClientRunning())
        {
            InstanceLogger.LogInformation("[LimbusCompany::LaunchGame] Steam client is not running; falling back to the steam:// launch URI.");
            return false;
        }

        if (!SteamLibrary.TryGetStateFlagsFromGamePath(gamePath, out int stateFlags) ||
            !IsDirectLaunchSafe(stateFlags))
        {
            InstanceLogger.LogInformation("[LimbusCompany::LaunchGame] An update is pending or in progress (StateFlags={StateFlags}); falling back to the steam:// launch URI so Steam can update first.", stateFlags);
            return false;
        }

        ProcessStartInfo startInfo = new(exePath)
        {
            WorkingDirectory = gamePath,
            UseShellExecute = false
        };
        if (!string.IsNullOrWhiteSpace(startArgument))
        {
            startInfo.Arguments = startArgument;
        }

        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            InstanceLogger.LogError(ex, "[LimbusCompany::LaunchGame] Failed to start the game executable directly; falling back to the steam:// launch URI.");
            return false;
        }

        if (process == null)
        {
            return false;
        }

        try
        {
            process.PriorityBoostEnabled = isRunBoosted;
            process.PriorityClass = processPriority;
        }
        catch (Exception ex)
        {
            InstanceLogger.LogError(ex, "[LimbusCompany::LaunchGame] Failed to set the game process priority; ignoring.");
        }

        InstanceLogger.LogInformation("[LimbusCompany::LaunchGame] Started the game executable directly: {ExePath}", exePath);
        return true;
    }

    private static bool IsSteamClientRunning()
    {
        Process[] steamProcesses = Process.GetProcessesByName("steam");
        try
        {
            return steamProcesses.Length > 0;
        }
        finally
        {
            foreach (Process steamProcess in steamProcesses)
            {
                steamProcess.Dispose();
            }
        }
    }

    /// <summary>
    /// Steam appmanifest StateFlags check for a direct launch: the game must be
    /// fully installed (4) with no update required (2) and no update/download
    /// activity in progress (256 | 512 | 1024 | 1048576 | 4194304 | 8388608).
    /// </summary>
    private static bool IsDirectLaunchSafe(int stateFlags)
    {
        const int fullyInstalled = 4;
        const int updateRequired = 2;
        const int updateInProgressMask = 256 | 512 | 1024 | 1048576 | 4194304 | 8388608;

        return (stateFlags & fullyInstalled) != 0 &&
               (stateFlags & updateRequired) == 0 &&
               (stateFlags & updateInProgressMask) == 0;
    }

    private static string? GetGamePathFromContext(GameManagerExtension.RunGameFromGameManagerContext context)
    {
        context.GameManager.GetGamePath(out string? gamePath);
        return string.IsNullOrEmpty(gamePath) ? null : gamePath;
    }

    /// <summary>
    /// Finds a running LimbusCompany process. When the install path is known, the process
    /// must live under it (so a same-named process from elsewhere is never matched);
    /// otherwise any process with the game's name is accepted.
    /// </summary>
    private static Process? FindGameProcess(string? gamePath)
    {
        Process[] processes = Process.GetProcessesByName(GameProcessName);
        Process? returnProcess = null;

        try
        {
            foreach (Process process in processes)
            {
                if (gamePath == null)
                {
                    returnProcess = process;
                    break;
                }

                try
                {
                    string? fileName = process.MainModule?.FileName;
                    if (fileName != null &&
                        fileName.StartsWith(gamePath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Path.GetFileName(fileName), SteamLibrary.LimbusExecutableName, StringComparison.OrdinalIgnoreCase))
                    {
                        returnProcess = process;
                        break;
                    }
                }
                catch
                {
                    // MainModule is not always accessible (e.g. the process is exiting); keep looking.
                }
            }

            // No path-matching process found: if exactly one candidate is running, trust it.
            if (returnProcess == null && processes.Length == 1)
            {
                returnProcess = processes[0];
            }

            return returnProcess;
        }
        finally
        {
            foreach (Process process in processes)
            {
                if (process != returnProcess)
                {
                    process.Dispose();
                }
            }
        }
    }
}
