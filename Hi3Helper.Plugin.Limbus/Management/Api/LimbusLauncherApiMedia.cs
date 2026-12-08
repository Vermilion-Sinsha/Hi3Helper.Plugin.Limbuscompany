using Hi3Helper.Plugin.Core;
using Hi3Helper.Plugin.Core.Management.Api;
using System;
using System.Net.Http;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus.Management.Api;

/// <summary>
/// Minimal media API for the Steam version of Limbus Company.
/// Collapse Launcher requires a non-null <see cref="ILauncherApiMedia"/> instance
/// (it throws <see cref="NullReferenceException"/> otherwise), so this provides the
/// Steam store artwork as the launcher background and logo overlay.
/// </summary>
[GeneratedComClass]
internal partial class LimbusLauncherApiMedia : LauncherApiMediaBase
{
    // Steam store assets for App ID 1973530 (same URLs as the preset's poster/logo)
    private const string BackgroundUrl = "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1973530/hero_capsule.jpg";
    private const string LogoUrl = "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1973530/logo.png";

    protected override HttpClient ApiResponseHttpClient { get; set; } = new();

    public override void GetBackgroundEntries(out nint handle, out int count, out bool isDisposable, out bool isAllocated)
        => WriteSingleEntry(BackgroundUrl, out handle, out count, out isDisposable, out isAllocated);

    public override void GetLogoOverlayEntries(out nint handle, out int count, out bool isDisposable, out bool isAllocated)
        => WriteSingleEntry(LogoUrl, out handle, out count, out isDisposable, out isAllocated);

    public override void GetBackgroundFlag(out LauncherBackgroundFlag result)
        => result = LauncherBackgroundFlag.IsSourceFile | LauncherBackgroundFlag.TypeIsImage;

    public override void GetLogoFlag(out LauncherBackgroundFlag result)
        => result = LauncherBackgroundFlag.IsSourceFile | LauncherBackgroundFlag.TypeIsImage;

    protected override Task<int> InitAsync(CancellationToken token) => Task.FromResult(0);

    private static void WriteSingleEntry(string url, out nint handle, out int count, out bool isDisposable, out bool isAllocated)
    {
        PluginDisposableMemory<LauncherPathEntry> entries = PluginDisposableMemory<LauncherPathEntry>.Alloc(1);
        try
        {
            ref LauncherPathEntry entry = ref entries[0];
            entry.Write(url, Span<byte>.Empty);
        }
        finally
        {
            isDisposable = entries.IsDisposable == 1;
            isAllocated = true;
            handle = entries.AsSafePointer();
            count = 1;
        }
    }
}
