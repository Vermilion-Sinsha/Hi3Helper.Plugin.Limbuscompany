using Hi3Helper.Plugin.Core;
using Hi3Helper.Plugin.Core.Management;
using Hi3Helper.Plugin.Core.Management.Api;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices.Marshalling;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

// ReSharper disable InconsistentNaming
namespace Hi3Helper.Plugin.Limbus.Management.Api;

/// <summary>
/// News API for the Steam version of Limbus Company.
/// The master list comes from Steam's ISteamNews/GetNewsForApp API, which
/// includes every published announcement — also "content update" events
/// that the localized RSS feeds skip while they are still scheduled.
/// Localized titles/descriptions are merged in from the store's RSS feed
/// in the launcher's current language (matched by post date), and items
/// missing there are resolved through their Steam news page (og:title /
/// og:image). The display language follows Collapse's UI language via
/// <see cref="SharedStatic.PluginLocaleCode"/>: Korean → Korean,
/// Japanese → Japanese, anything else → English.
/// The carousel shows the newest announcements with their Steam
/// thumbnail (event capsule image, or the first image of the body).
/// </summary>
[GeneratedComClass]
internal partial class LimbusLauncherApiNews : LauncherApiNewsBase
{
    private const string NewsApiUrl =
        "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=1973530&count=10&maxlength=0&format=json";

    private const string NewsRssUrlFormat =
        "https://store.steampowered.com/feeds/news/app/1973530/?l={0}";

    // The pageable partner-events list includes every recent announcement,
    // also still-scheduled ones the RSS feeds skip. (The "adjacent events"
    // endpoint only returns the single nearest event, so when two scheduled
    // announcements exist, the other one could not be resolved.)
    private const string EventsApiUrlFormat =
        "https://store.steampowered.com/events/ajaxgetpartnereventspageable/?appid=1973530&offset=0&count=10&l={0}";

    private const string ClanImageBaseUrl =
        "https://cdn.akamai.steamstatic.com/steamcommunity/public/images/clans/";

    private const int MaxDescriptionLength = 140;
    private const int MaxCarouselEntries = 5;

    protected override HttpClient ApiResponseHttpClient { get; set; } = CreateHttpClient();

    // The launcher re-initializes this API on every game switch. News does not
    // change by the minute, so parsed results are cached and re-used instead
    // of repeating the Steam requests on each switch.
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(30);
    private static List<NewsItem>? s_cachedNews;
    private static List<NewsItem>? s_cachedCarousel;
    private static DateTimeOffset s_cacheTime = DateTimeOffset.MinValue;
    private static string? s_cacheLanguage;

    /// <summary>
    /// Steam's "l" language parameter matching the launcher's UI language:
    /// Korean → "koreana", Japanese → "japanese", anything else → "english".
    /// The host keeps <see cref="SharedStatic.PluginLocaleCode"/> set to the
    /// launcher's current locale (BCP-47, e.g. "ja-JP", "ko-KR", "en-US").
    /// </summary>
    private static string SteamLanguage
    {
        get
        {
            string locale = SharedStatic.PluginLocaleCode;
            string primary = locale.Split('-', '_')[0].ToLowerInvariant();
            return primary switch
            {
                "ja" => "japanese",
                "ko" => "koreana",
                _ => "english",
            };
        }
    }

    private List<NewsItem> _newsItems = [];
    private List<NewsItem> _carouselItems = [];

    public override void GetNewsEntries(out nint handle, out int count, out bool isDisposable, out bool isAllocated)
    {
        try
        {
            if (_newsItems.Count == 0)
            {
                Empty(out handle, out count, out isDisposable, out isAllocated);
                return;
            }

            PluginDisposableMemory<LauncherNewsEntry> entries = PluginDisposableMemory<LauncherNewsEntry>.Alloc(_newsItems.Count);
            try
            {
                for (int i = 0; i < _newsItems.Count; i++)
                {
                    NewsItem item = _newsItems[i];
                    ref LauncherNewsEntry entry = ref entries[i];
                    // Collapse shows Description as the news row's tooltip, and titles are ellipsized
                    // in the list, so lead the tooltip with the full title (description alone was
                    // often empty, leaving an empty tooltip).
                    string tooltip = string.IsNullOrWhiteSpace(item.Description) || item.Description == item.Title
                        ? item.Title
                        : item.Title + "\n" + item.Description;
                    entry.Write(item.Title, tooltip, item.Url, item.PostDate, item.Type);
                }
            }
            finally
            {
                isDisposable = entries.IsDisposable == 1;
                isAllocated = true;
                handle = entries.AsSafePointer();
                count = _newsItems.Count;
            }
        }
        catch
        {
            Empty(out handle, out count, out isDisposable, out isAllocated);
        }
    }

    public override void GetCarouselEntries(out nint handle, out int count, out bool isDisposable, out bool isAllocated)
    {
        try
        {
            if (_carouselItems.Count == 0)
            {
                Empty(out handle, out count, out isDisposable, out isAllocated);
                return;
            }

            PluginDisposableMemory<LauncherCarouselEntry> entries = PluginDisposableMemory<LauncherCarouselEntry>.Alloc(_carouselItems.Count);
            try
            {
                for (int i = 0; i < _carouselItems.Count; i++)
                {
                    NewsItem item = _carouselItems[i];
                    ref LauncherCarouselEntry entry = ref entries[i];
                    entry.Write(item.Title, item.ImageUrl, item.Url);
                }
            }
            finally
            {
                isDisposable = entries.IsDisposable == 1;
                isAllocated = true;
                handle = entries.AsSafePointer();
                count = _carouselItems.Count;
            }
        }
        catch
        {
            Empty(out handle, out count, out isDisposable, out isAllocated);
        }
    }

    public override void GetSocialMediaEntries(out nint handle, out int count, out bool isDisposable, out bool isAllocated)
        => Empty(out handle, out count, out isDisposable, out isAllocated);

    protected override async Task<int> InitAsync(CancellationToken token)
    {
        string language = SteamLanguage;

        // The cache is only valid for the language it was fetched in; if the
        // user switches the launcher's language, the news is re-fetched.
        if (s_cachedNews != null && s_cacheLanguage == language && DateTimeOffset.UtcNow - s_cacheTime < CacheLifetime)
        {
            _newsItems = s_cachedNews;
            _carouselItems = s_cachedCarousel ?? [];
            return 0;
        }

        try
        {
            // The three Steam sources are independent: fetch them in parallel
            // instead of one after another.
            Task<List<NewsItem>> itemsTask = FetchApiItemsAsync(token);
            Task<Dictionary<long, RssEntry>> rssTask = FetchRssMapAsync(language, token);
            Task<List<EventInfo>> eventsTask = FetchEventsAsync(language, token);
            await Task.WhenAll(itemsTask, rssTask, eventsTask);

            List<NewsItem> items = itemsTask.Result;
            if (items.Count == 0)
                return 0;

            Dictionary<long, RssEntry> rssMap = rssTask.Result;
            List<EventInfo> events = eventsTask.Result;

            foreach (NewsItem item in items)
            {
                if (rssMap.TryGetValue(item.UnixDate, out RssEntry? rss))
                {
                    item.Title = rss.Title;
                    item.Description = rss.Description;
                    item.Url = rss.Url;
                    item.ViewUrl = rss.Url;
                    item.HasLocalizedTitle = true;
                    continue;
                }

                // Not in the RSS feed (e.g. a scheduled content-update event):
                // find its event page so the localized title/image can be read from it.
                EventInfo? ev = events.Find(e => e.PostTime == item.UnixDate || e.Name == item.Title);
                if (ev != null)
                {
                    item.Url = ev.ViewUrl;
                    item.ViewUrl = ev.ViewUrl;
                    // The event name is already localized; use it as the title
                    // right away. The view page's og:title may still refine it
                    // during enrichment, and if that fetch fails the title
                    // stays localized instead of falling back to English.
                    if (!string.IsNullOrEmpty(ev.Name))
                        item.Title = ev.Name;
                }
            }

            // Resolve thumbnails (and localized titles for RSS-missing items)
            // from the Steam news pages — also in parallel.
            List<Task> enrichTasks = [];
            for (int i = 0; i < items.Count; i++)
            {
                NewsItem item = items[i];
                bool needsTitle = !item.HasLocalizedTitle && item.ViewUrl != null;
                bool needsImage = i < MaxCarouselEntries && item.ImageUrl == null && item.ViewUrl != null;
                if (needsTitle || needsImage)
                {
                    enrichTasks.Add(TryEnrichFromViewPageAsync(item, language, token));
                }
            }
            await Task.WhenAll(enrichTasks);

            foreach (NewsItem item in items)
            {
                item.ImageUrl ??= FirstContentImage(item.Contents);
                item.Type = DetectType(item.Title);
            }

            _newsItems = items;
            List<NewsItem> withImages = items.FindAll(x => x.ImageUrl != null);
            _carouselItems = withImages.GetRange(0, Math.Min(MaxCarouselEntries, withImages.Count));

            s_cachedNews = _newsItems;
            s_cachedCarousel = _carouselItems;
            s_cacheTime = DateTimeOffset.UtcNow;
            s_cacheLanguage = language;
        }
        catch
        {
            // Offline or Steam is unavailable: the news list simply stays empty.
            _newsItems = [];
            _carouselItems = [];
        }

        return 0;
    }

    private async Task<List<NewsItem>> FetchApiItemsAsync(CancellationToken token)
    {
        List<NewsItem> items = [];

        using HttpResponseMessage message = await ApiResponseHttpClient.GetAsync(NewsApiUrl, HttpCompletionOption.ResponseHeadersRead, token);
        if (!message.IsSuccessStatusCode)
            return items;

        string json = await message.Content.ReadAsStringAsync(token);
        using JsonDocument doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("appnews", out JsonElement appNews) ||
            !appNews.TryGetProperty("newsitems", out JsonElement newsItems) ||
            newsItems.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (JsonElement element in newsItems.EnumerateArray())
        {
            string? title = GetJsonString(element, "title");
            string? url = GetJsonString(element, "url");
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(url))
                continue;

            long unixDate = 0;
            if (element.TryGetProperty("date", out JsonElement dateElement) &&
                dateElement.ValueKind == JsonValueKind.Number)
            {
                dateElement.TryGetInt64(out unixDate);
            }

            string? contents = GetJsonString(element, "contents");
            items.Add(new NewsItem
            {
                Title = title,
                Description = CleanDescription(contents),
                Url = url,
                PostDate = unixDate > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(unixDate).ToLocalTime().ToString("MM/dd", CultureInfo.InvariantCulture)
                    : string.Empty,
                UnixDate = unixDate,
                Contents = contents,
            });
        }

        return items;
    }

    private async Task<Dictionary<long, RssEntry>> FetchRssMapAsync(string language, CancellationToken token)
    {
        Dictionary<long, RssEntry> map = [];

        try
        {
            string requestUrl = string.Format(CultureInfo.InvariantCulture, NewsRssUrlFormat, language);
            using HttpResponseMessage message = await ApiResponseHttpClient.GetAsync(requestUrl, HttpCompletionOption.ResponseHeadersRead, token);
            if (!message.IsSuccessStatusCode)
                return map;

            string xml = await message.Content.ReadAsStringAsync(token);
            XDocument doc = XDocument.Parse(xml);
            foreach (XElement item in doc.Descendants("item"))
            {
                string? title = item.Element("title")?.Value.Trim();
                string? url = item.Element("link")?.Value.Trim();
                string? pubDate = item.Element("pubDate")?.Value.Trim();
                if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(url) || string.IsNullOrEmpty(pubDate))
                    continue;
                if (!DateTimeOffset.TryParse(pubDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset parsed))
                    continue;

                map[parsed.ToUnixTimeSeconds()] = new RssEntry
                {
                    Title = title,
                    Description = CleanDescription(item.Element("description")?.Value),
                    Url = url,
                };
            }
        }
        catch
        {
            // RSS is only a localization source; the API list still works without it.
        }

        return map;
    }

    private async Task<List<EventInfo>> FetchEventsAsync(string language, CancellationToken token)
    {
        List<EventInfo> events = [];

        try
        {
            string requestUrl = string.Format(CultureInfo.InvariantCulture, EventsApiUrlFormat, language);
            using HttpResponseMessage message = await ApiResponseHttpClient.GetAsync(requestUrl, HttpCompletionOption.ResponseHeadersRead, token);
            if (!message.IsSuccessStatusCode)
                return events;

            string json = await message.Content.ReadAsStringAsync(token);
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("events", out JsonElement eventArray) ||
                eventArray.ValueKind != JsonValueKind.Array)
            {
                return events;
            }

            foreach (JsonElement element in eventArray.EnumerateArray())
            {
                string? gid = GetJsonString(element, "gid");
                string? name = GetJsonString(element, "event_name");
                if (string.IsNullOrEmpty(gid))
                    continue;

                long postTime = 0;
                if (element.TryGetProperty("announcement_body", out JsonElement body) &&
                    body.TryGetProperty("posttime", out JsonElement postTimeElement) &&
                    postTimeElement.ValueKind == JsonValueKind.Number)
                {
                    postTimeElement.TryGetInt64(out postTime);
                }

                events.Add(new EventInfo
                {
                    Name = name ?? string.Empty,
                    PostTime = postTime,
                    ViewUrl = $"https://store.steampowered.com/news/app/1973530/view/{gid}",
                });
            }
        }
        catch
        {
            // Events are only a supplement for RSS-missing items.
        }

        return events;
    }

    private async Task TryEnrichFromViewPageAsync(NewsItem item, string language, CancellationToken token)
    {
        try
        {
            string separator = item.ViewUrl!.Contains('?') ? "&" : "?";
            using HttpResponseMessage message = await ApiResponseHttpClient.GetAsync(item.ViewUrl + separator + "l=" + language, HttpCompletionOption.ResponseHeadersRead, token);
            if (!message.IsSuccessStatusCode)
                return;

            string html = await message.Content.ReadAsStringAsync(token);

            if (!item.HasLocalizedTitle)
            {
                string? ogTitle = GetOgContent(html, "og:title");
                string? title = ExtractNewsTitle(ogTitle);
                if (!string.IsNullOrEmpty(title))
                {
                    item.Title = title;
                    item.HasLocalizedTitle = true;
                }
            }

            item.ImageUrl ??= GetOgContent(html, "og:image");
        }
        catch
        {
            // Best effort only; fallbacks apply.
        }
    }

    private static string? GetOgContent(string html, string property)
    {
        Match match = Regex.Match(html, $@"property=""{Regex.Escape(property)}"" content=""([^""]+)""");
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }

    /// <summary>
    /// og:title looks like "Limbus Company－&lt;title&gt;－Steamニュース"; the
    /// separator and the "Steam News" suffix wording depend on the language
    /// (Steamニュース / Steam 뉴스 / Steam News).
    /// </summary>
    private static string? ExtractNewsTitle(string? ogTitle)
    {
        if (string.IsNullOrEmpty(ogTitle))
            return null;

        string title = ogTitle;
        title = Regex.Replace(title, @"^Limbus Company\s*[－\-–—]\s*", string.Empty);
        title = Regex.Replace(title, @"\s*[－\-–—]\s*(Steamニュース|Steam 뉴스|Steam News)\s*$", string.Empty);
        return title.Trim();
    }

    private static string? FirstContentImage(string? contents)
    {
        if (string.IsNullOrEmpty(contents))
            return null;

        Match match = Regex.Match(contents, @"\[img\](.*?)\[/img\]", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!match.Success)
            return null;

        string path = match.Groups[1].Value.Trim();
        if (path.StartsWith("{STEAM_CLAN_IMAGE}", StringComparison.Ordinal))
            path = ClanImageBaseUrl + path["{STEAM_CLAN_IMAGE}".Length..].TrimStart('/');
        return path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    private static LauncherNewsEntryType DetectType(string title)
        => title.Contains("お知らせ") || title.Contains("ご案内") || title.Contains("案内") ||
           title.Contains("공지") || title.Contains("안내") ||
           title.Contains("Notice", StringComparison.OrdinalIgnoreCase) ||
           title.Contains("Announcement", StringComparison.OrdinalIgnoreCase)
            ? LauncherNewsEntryType.Notice
            : LauncherNewsEntryType.Event;

    private static string? GetJsonString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Steam announcement bodies are BBCode/HTML with embedded images.
    /// Strip the markup down to a one-line plain-text snippet.
    /// </summary>
    private static string CleanDescription(string? contents)
    {
        if (string.IsNullOrEmpty(contents))
            return string.Empty;

        string text = contents;
        text = Regex.Replace(text, @"\[img\].*?\[/img\]", string.Empty, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\{STEAM_CLAN_IMAGE\}[^\s\]]*", string.Empty);
        text = Regex.Replace(text, @"\[/?[a-zA-Z][^\]]*\]", string.Empty);
        text = Regex.Replace(text, @"<[^>]+>", " ");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"\s+", " ").Trim();

        return text.Length > MaxDescriptionLength
            ? text[..MaxDescriptionLength] + "…"
            : text;
    }

    private static HttpClient CreateHttpClient()
    {
        HttpClient client = new()
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        // The Steam store endpoints reject some default HttpClient user agents.
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        return client;
    }

    private static void Empty(out nint handle, out int count, out bool isDisposable, out bool isAllocated)
    {
        handle = nint.Zero;
        count = 0;
        isDisposable = false;
        isAllocated = false;
    }

    private sealed class NewsItem
    {
        public required string Title { get; set; }
        public required string Description { get; set; }
        public required string Url { get; set; }
        public required string PostDate { get; init; }
        public required long UnixDate { get; init; }
        public LauncherNewsEntryType Type { get; set; } = LauncherNewsEntryType.Event;
        public string? Contents { get; init; }
        public string? ViewUrl { get; set; }
        public string? ImageUrl { get; set; }
        public bool HasLocalizedTitle { get; set; }
    }

    private sealed class RssEntry
    {
        public required string Title { get; init; }
        public required string Description { get; init; }
        public required string Url { get; init; }
    }

    private sealed class EventInfo
    {
        public required string Name { get; init; }
        public required long PostTime { get; init; }
        public required string ViewUrl { get; init; }
    }
}
