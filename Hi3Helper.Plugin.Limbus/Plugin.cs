using Hi3Helper.Plugin.Core;
using Hi3Helper.Plugin.Core.Management.PresetConfig;
using Hi3Helper.Plugin.Core.Update;
using Hi3Helper.Plugin.Core.Utility;
using Hi3Helper.Plugin.Limbus.Management.PresetConfig;
using System;
using System.Runtime.InteropServices.Marshalling;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus;

[GeneratedComClass]
public partial class LimbusPlugin : PluginBase
{
    private static readonly IPluginPresetConfig[] PresetConfigInstances = [new LimbusPresetConfig()];
    private static DateTime _pluginCreationDate = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);

    public override void GetPluginName(out string result) => result = "Limbus Company Plugin";

    // Self-update via GitHub Releases (see LimbusPluginSelfUpdate).
    // A new instance is returned on every call: the launcher may free the
    // instance (which disposes its HttpClient), so it must not be shared.
    public override void GetPluginSelfUpdater(out IPluginSelfUpdate? selfUpdate) => selfUpdate = new LimbusPluginSelfUpdate();

    public override void GetPluginDescription(out string result) => result = "A plugin for Limbus Company in Collapse Launcher";

    public override void GetPluginAuthor(out string result) => result = "Vermilion-Sinsha";

    public override unsafe void GetPluginCreationDate(out DateTime* result) => result = _pluginCreationDate.AsPointer();

    public override void GetPresetConfigCount(out int count) => count = PresetConfigInstances.Length;

    public override void GetPresetConfig(int index, out IPluginPresetConfig presetConfig)
    {
        // Avoid crash by returning null if index is out of bounds
        if (index < 0 || index >= PresetConfigInstances.Length)
        {
            presetConfig = null!;
            return;
        }

        // Return preset config at index (n)
        presetConfig = PresetConfigInstances[index];
    }

    // Steam store assets for App ID 1973530 (Limbus Company)
    public override void GetPluginAppIconUrl(out string result) => result = "https://play-lh.googleusercontent.com/mnqUeIK2w48bqiVf9w3h-6w0SuHrwx1Xh5DFhHHjgcu9x29qGIzs4EO9QeWtmZ42YzPOC29uU2Q73h25Nz9PCQ=s512";

    public override void GetNotificationPosterUrl(out string result) => result = "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1973530/hero_capsule.jpg";
}
