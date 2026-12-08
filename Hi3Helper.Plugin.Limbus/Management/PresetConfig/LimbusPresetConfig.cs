using Hi3Helper.Plugin.Core.Management;
using Hi3Helper.Plugin.Core.Management.Api;
using Hi3Helper.Plugin.Core.Management.PresetConfig;
using Hi3Helper.Plugin.Limbus.Management.Api;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus.Management.PresetConfig;

[GeneratedComClass]
public partial class LimbusPresetConfig : PluginPresetConfigBase
{
    private const string ExecutableName = "LimbusCompany.exe";
    private const string VendorName = "ProjectMoon";

    private static readonly List<string> _supportedLanguages = ["English", "Japanese", "Korean"];

    public override string? GameName => field ??= "Limbus Company";

    [field: AllowNull, MaybeNull]
    public override string GameExecutableName => field ??= ExecutableName;

    [field: AllowNull, MaybeNull]
    public override string GameAppDataPath => field ??= Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "AppData",
        "LocalLow",
        VendorName,
        "LimbusCompany");

    [field: AllowNull, MaybeNull]
    public override string GameLogFileName => field ??= "Player.log";

    [field: AllowNull, MaybeNull]
    public override string GameRegistryKeyName => field ??= Path.GetFileNameWithoutExtension(ExecutableName);

    [field: AllowNull, MaybeNull]
    public override string GameVendorName => field ??= VendorName.ToLower();

    [field: AllowNull, MaybeNull]
    public override string ProfileName => field ??= "LimbusCompanySteam";

    [field: AllowNull, MaybeNull]
    public override string ZoneDescription => field ??=
        "Limbus Company is a turn-based strategy RPG by Project Moon, set in the same world as " +
        "Lobotomy Corporation and Library of Ruina. Lead a group of twelve Sinners across a " +
        "dystopian City in search of the Golden Boughs. This preset launches the Steam version.";

    [field: AllowNull, MaybeNull]
    public override string ZoneName => field ??= "Steam";

    [field: AllowNull, MaybeNull]
    public override string ZoneFullName => field ??= "Limbus Company (Steam)";

    // Steam store assets for App ID 1973530
    [field: AllowNull, MaybeNull]
    public override string ZoneLogoUrl => field ??= "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1973530/logo.png";

    [field: AllowNull, MaybeNull]
    public override string ZonePosterUrl => field ??= "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1973530/hero_capsule.jpg";

    [field: AllowNull, MaybeNull]
    public override string ZoneHomePageUrl => field ??= "https://store.steampowered.com/app/1973530/Limbus_Company/";

    public override GameReleaseChannel ReleaseChannel => GameReleaseChannel.Public;

    [field: AllowNull, MaybeNull]
    public override string GameMainLanguage => field ??= "en";

    [field: AllowNull, MaybeNull]
    public override string LauncherGameDirectoryName => field ??= "Limbus Company";

    public override List<string> SupportedLanguages => _supportedLanguages;

    // Collapse Launcher throws NullReferenceException if these are null, so they
    // must always return an instance: media serves the Steam artwork above as the
    // background/logo, and news simply returns empty entry lists.
    public override ILauncherApiMedia? LauncherApiMedia
    {
        get => field ??= new LimbusLauncherApiMedia();
        set;
    }

    public override ILauncherApiNews? LauncherApiNews
    {
        get => field ??= new LimbusLauncherApiNews();
        set;
    }

    public override IGameManager? GameManager
    {
        get => field ??= new LimbusGameManager();
        set;
    }

    public override IGameInstaller? GameInstaller
    {
        get => field ??= new LimbusGameInstaller(GameManager);
        set;
    }

    protected override Task<int> InitAsync(CancellationToken token)
    {
        return Task.FromResult(0);
    }
}
