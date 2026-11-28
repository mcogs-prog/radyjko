using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace RADYJKO;

public class PodcastFeed
{
    public string Name { get; set; } = string.Empty;
    public string FeedUrl { get; set; } = string.Empty;
}

public class PodcastEpisode
{
    public string Title { get; set; } = string.Empty;
    public string AudioUrl { get; set; } = string.Empty;
    public string PubDate { get; set; } = string.Empty;
    public string Duration { get; set; } = string.Empty;
    public string FeedName { get; set; } = string.Empty;

    public string Subtitle => string.IsNullOrWhiteSpace(Duration)
        ? PubDate
        : $"{PubDate} • ⏱ {Duration}";
}

public static class PodcastService
{
    private static readonly HttpClient _http = SecurityManager.CreateSecureHttpClient(10, true);

    public static List<PodcastFeed> GetDefaultFeeds() => new()
    {
        new PodcastFeed { Name = "Polskie Radio – Raport o Stanie Świata / Nauka", FeedUrl = "https://feeds.megaphone.fm/darknetdiaries" },
        new PodcastFeed { Name = "BBC Global News Podcast", FeedUrl = "https://podcasts.files.bbci.co.uk/p02nq0gn.rss" },
        new PodcastFeed { Name = "Syntax – Web & Dev Podcast", FeedUrl = "https://feed.syntax.fm/rss" }
    };

    public static async Task<(string FeedTitle, List<PodcastEpisode> Episodes)> LoadEpisodesAsync(string feedUrl, string fallbackName = "Podcast")
    {
        var list = new List<PodcastEpisode>();
        string feedTitle = fallbackName;
        if (!SecurityManager.IsSafeStreamUrl(feedUrl))
            return (feedTitle, list);

        try
        {
            string xml = await _http.GetStringAsync(feedUrl.Trim());
            var doc = XDocument.Parse(xml);
            var channel = doc.Descendants("channel").FirstOrDefault();
            if (channel == null) return (feedTitle, list);

            var titleEl = channel.Element("title");
            if (titleEl != null && !string.IsNullOrWhiteSpace(titleEl.Value))
                feedTitle = titleEl.Value.Trim();

            XNamespace itunes = "http://www.itunes.com/dtds/podcast-1.0.dtd";

            foreach (var item in channel.Elements("item").Take(35))
            {
                var enclosure = item.Element("enclosure");
                string audioUrl = enclosure?.Attribute("url")?.Value?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(audioUrl)) continue;

                string epTitle = item.Element("title")?.Value?.Trim() ?? "Bez tytułu";
                string rawDate = item.Element("pubDate")?.Value?.Trim() ?? "";
                string pubDate = rawDate;
                if (DateTimeOffset.TryParse(rawDate, out var dto))
                    pubDate = dto.LocalDateTime.ToString("yyyy-MM-dd");

                string dur = item.Element(itunes + "duration")?.Value?.Trim() ?? "";
                if (int.TryParse(dur, out int durSec) && durSec > 0)
                {
                    var ts = TimeSpan.FromSeconds(durSec);
                    dur = ts.Hours > 0 ? $"{ts.Hours}:{ts.Minutes:D2}:{ts.Seconds:D2}" : $"{ts.Minutes}:{ts.Seconds:D2}";
                }

                list.Add(new PodcastEpisode
                {
                    Title = Regex.Replace(epTitle, @"\s+", " "),
                    AudioUrl = audioUrl,
                    PubDate = pubDate,
                    Duration = dur,
                    FeedName = feedTitle
                });
            }
        }
        catch { }

        return (feedTitle, list);
    }
}
