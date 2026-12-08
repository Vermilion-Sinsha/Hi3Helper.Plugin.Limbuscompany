using Hi3Helper.Plugin.Core.Update;
using System;
using System.Net.Http;
using System.Runtime.InteropServices.Marshalling;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus;

/// <summary>
/// Self-update via GitHub Releases.
/// The actual work is done by the Core's <see cref="PluginSelfUpdateBase"/>:
/// it fetches manifest.json from the CDN base URL, compares the manifest's
/// PluginVersion with the running plugin's version, and — when a newer
/// version exists — downloads the manifest's assets (MD5-verified) into the
/// folder the launcher provides. This class only supplies the base URL and
/// an HttpClient.
///
/// GitHub's "releases/latest/download/" URL always resolves to the newest
/// release's assets by file name, so the base URL stays the same across
/// versions. Each release must therefore carry manifest.json and
/// LimbusCompany.dll as individual assets with those exact names (in
/// addition to the install ZIP) — see .github/workflows/release.yml.
/// </summary>
[GeneratedComClass]
internal partial class LimbusPluginSelfUpdate : PluginSelfUpdateBase
{
    // TODO: GitHub リポジトリを作成したら、owner/repo を実際のものに合わせること。
    private const string ReleaseBaseUrl =
        "https://github.com/Vermilion-Shinsha/collapse-plugin-limbus/releases/latest/download/";

    private static readonly string[] ReleaseBaseUrls = [ReleaseBaseUrl];

    protected override ReadOnlySpan<string> BaseCdnUrlSpan => ReleaseBaseUrls;

    protected override HttpClient UpdateHttpClient { get; } = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        HttpClient client = new();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Collapse-LimbusCompany-Plugin");
        return client;
    }
}
