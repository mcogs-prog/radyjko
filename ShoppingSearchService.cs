using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RADYJKO;

public class ProductOffer
{
    public string StoreName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string FormatBadge { get; set; } = "CD / LP";
    public string SortActionLabel { get; set; } = "Otwórz sklep ↗";
    public string Url { get; set; } = string.Empty;
    public bool IsNew { get; set; } = true;
    public int SortPriority { get; set; } = 1;
    public string ConditionLabel => IsNew ? "NOWA (od najtańszej)" : "UŻYWANA (od najtańszej)";
}

public class ResolvedDiscographyQuery
{
    public string Artist { get; set; } = string.Empty;
    public string Album { get; set; } = string.Empty;
    public string Track { get; set; } = string.Empty;
    public bool IsIgnoredBroadcastText { get; set; } = false;

    public string SearchBoxText => !string.IsNullOrWhiteSpace(Album)
        ? $"{Artist} - {Album}"
        : Artist;

    public string DisplaySummary => !string.IsNullOrWhiteSpace(Album)
        ? $"Wykonawca: {Artist} • Rozpoznany album: «{Album}»"
        : $"Wykonawca: {Artist} (pełna dyskografia CD i Winyl)";
}

public static class ShoppingSearchService
{
    private static readonly HttpClient _http = SecurityManager.CreateSecureHttpClient(7, false);

    private static readonly string[] IgnoredRadioPhrases = new[]
    {
        "radio nowy świat", "radio 357", "rmf fm", "radio zet", "polskie radio", "czwórka",
        "antyradio", "reklama", "wiadomości", "serwis", "audycja", "jingle", "patronite",
        "na żywo", "ładowanie", "brak aktywnego", "stream", "bufor"
    };

    private static readonly string[] CompilationKeywords = new[]
    {
        "greatest hits", "best of", "the very best", "składanka", "various artists",
        "now that's what i call", "hit parade", "bravo hits", "soundtrack", "ost",
        "tribute to", "karaoke", "instrumentals", "lullaby", "8-bit", "collection"
    };

    public static async Task<ResolvedDiscographyQuery> ResolveAlbumFromStreamTitleAsync(string rawStreamTitle, bool isManualUserInput = false)
    {
        var result = new ResolvedDiscographyQuery();
        if (string.IsNullOrWhiteSpace(rawStreamTitle))
        {
            result.IsIgnoredBroadcastText = true;
            return result;
        }

        string lowerRaw = rawStreamTitle.Trim().ToLowerInvariant();
        if (!isManualUserInput && IgnoredRadioPhrases.Any(p => lowerRaw == p || lowerRaw.StartsWith(p + " -") || lowerRaw.EndsWith("- " + p)))
        {
            result.IsIgnoredBroadcastText = true;
            return result;
        }

        // 1. Clean radio noise: (Radio Edit), [Official], year tags, etc.
        string cleaned = Regex.Replace(rawStreamTitle, @"\([^\)]*\)|\[[^\]]*\]", " ");
        cleaned = Regex.Replace(cleaned, @"(?i)\b(feat\.?|ft\.?|prod\.?|official|radio edit|remaster(ed)?|live|hd|hq|video|version)\b.*", " ");
        cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();

        string part1 = cleaned;
        string part2 = string.Empty;

        if (cleaned.Contains(" - "))
        {
            var parts = cleaned.Split(new[] { " - " }, 2, StringSplitOptions.None);
            part1 = parts[0].Trim();
            part2 = parts[1].Trim();
        }
        else if (cleaned.Contains(" – "))
        {
            var parts = cleaned.Split(new[] { " – " }, 2, StringSplitOptions.None);
            part1 = parts[0].Trim();
            part2 = parts[1].Trim();
        }
        else if (cleaned.Contains(" / "))
        {
            var parts = cleaned.Split(new[] { " / " }, 2, StringSplitOptions.None);
            part1 = parts[0].Trim();
            part2 = parts[1].Trim();
        }

        result.Artist = part1;
        result.Track = part2;

        // 2. Query iTunes Search API with strict artist verification & anti-compilation filtering
        try
        {
            string lookupTerm = !string.IsNullOrWhiteSpace(part2) ? $"{part1} {part2}" : part1;
            string entity = !string.IsNullOrWhiteSpace(part2) ? "song" : "album";
            var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(lookupTerm)}&entity={entity}&limit=15";
            var json = await _http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("results", out var results) && results.GetArrayLength() > 0)
            {
                for (int i = 0; i < results.GetArrayLength(); i++)
                {
                    var item = results[i];
                    string apiArtist = item.TryGetProperty("artistName", out var aProp) ? aProp.GetString()?.Trim() ?? "" : "";
                    string apiAlbum = item.TryGetProperty("collectionName", out var cProp) ? cProp.GetString()?.Trim() ?? "" : "";

                    if (string.IsNullOrWhiteSpace(apiArtist) || string.IsNullOrWhiteSpace(apiAlbum))
                        continue;

                    string lowerAlbum = apiAlbum.ToLowerInvariant();
                    string lowerArtist = apiArtist.ToLowerInvariant();
                    if (lowerArtist.Contains("various") || lowerArtist.Contains("karaoke") || lowerArtist.Contains("tribute"))
                        continue;
                    if (CompilationKeywords.Any(k => lowerAlbum.Contains(k)))
                        continue;
                    if (Regex.IsMatch(apiAlbum, @"(?i)\b-\s*(single|ep)\b"))
                        continue;

                    bool matchesNormal = ArtistMatches(part1, apiArtist);
                    bool matchesReversed = !string.IsNullOrWhiteSpace(part2) && ArtistMatches(part2, apiArtist);

                    if (!matchesNormal && !matchesReversed)
                        continue;

                    if (matchesReversed && !matchesNormal)
                    {
                        result.Artist = apiArtist;
                        result.Track = part1;
                    }
                    else
                    {
                        result.Artist = apiArtist;
                    }

                    string cleanAlbum = Regex.Replace(apiAlbum, @"\([^\)]*\)|\[[^\]]*\]", "").Trim();
                    if (!string.IsNullOrWhiteSpace(cleanAlbum))
                    {
                        result.Album = cleanAlbum;
                        break;
                    }
                }
            }
        }
        catch { }

        return result;
    }

    private static bool ArtistMatches(string queryArtist, string apiArtist)
    {
        if (string.IsNullOrWhiteSpace(queryArtist) || string.IsNullOrWhiteSpace(apiArtist)) return false;
        string q = NormalizeText(queryArtist);
        string a = NormalizeText(apiArtist);
        if (string.IsNullOrWhiteSpace(q) || string.IsNullOrWhiteSpace(a)) return false;
        return a.Contains(q) || q.Contains(a);
    }

    private static string NormalizeText(string input)
    {
        return Regex.Replace(input.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
    }

    public static List<ProductOffer> BuildStoreOffers(ResolvedDiscographyQuery q)
    {
        var list = new List<ProductOffer>();
        if (string.IsNullOrWhiteSpace(q.Artist)) return list;

        string artist = q.Artist.Trim();
        bool hasAlbum = !string.IsNullOrWhiteSpace(q.Album);
        string albumTitle = hasAlbum ? q.Album.Trim() : string.Empty;
        string albumQuery = hasAlbum ? $"{artist} {albumTitle}" : artist;

        char quote = '"';
        string quotedArtist = $"{quote}{artist}{quote}";
        string quotedArtistAndAlbum = hasAlbum ? $"{quote}{artist}{quote} {quote}{albumTitle}{quote}" : quotedArtist;

        string encExactAlbum = Uri.EscapeDataString(quotedArtistAndAlbum);
        string encPlainAlbum = Uri.EscapeDataString(albumQuery);
        string encExactArtist = Uri.EscapeDataString(quotedArtist);
        string encPlainArtist = Uri.EscapeDataString(artist);

        // =========================================================================
        // 1. ALLEGRO.PL — Ścisłe kategorie płytowe (CD: 7333, Winyle: 121634)
        // =========================================================================
        if (hasAlbum)
        {
            list.Add(new ProductOffer
            {
                StoreName = "Allegro.pl",
                Title = $"Allegro: {artist} – «{albumTitle}» (Płyta CD / Winyl)",
                Subtitle = $"Konkretny album «{albumTitle}» • Stan: Nowe • Od najtańszej",
                FormatBadge = "ALBUM NOWY",
                IsNew = true,
                SortPriority = 1,
                Url = $"https://allegro.pl/kategoria/muzyka?string={encPlainAlbum}&stan=nowe&order=p"
            });
        }

        list.Add(new ProductOffer
        {
            StoreName = "Allegro.pl",
            Title = $"Allegro: {artist} – Płyty CD (Tylko ten wykonawca)",
            Subtitle = "Kategoria: Płyty kompaktowe (CD) • Stan: Nowe • Od najtańszej",
            FormatBadge = "NOWA CD",
            IsNew = true,
            SortPriority = 2,
            Url = $"https://allegro.pl/kategoria/plyty-kompaktowe-7333?string={encExactArtist}&stan=nowe&order=p"
        });

        list.Add(new ProductOffer
        {
            StoreName = "Allegro.pl",
            Title = $"Allegro: {artist} – Płyty Winylowe LP (Tylko ten wykonawca)",
            Subtitle = "Kategoria: Płyty winylowe • Stan: Nowe • Od najtańszej",
            FormatBadge = "NOWY WINYL",
            IsNew = true,
            SortPriority = 3,
            Url = $"https://allegro.pl/kategoria/plyty-winylowe-121634?string={encExactArtist}&stan=nowe&order=p"
        });

        list.Add(new ProductOffer
        {
            StoreName = "Allegro.pl",
            Title = hasAlbum
                ? $"Allegro: {artist} – «{albumTitle}» i inne (Płyty używane)"
                : $"Allegro: {artist} – Płyty CD i Winyle (Używane)",
            Subtitle = "Gdy brak nowych w tłoczeniu • Stan: Używane • Od najtańszej",
            FormatBadge = "UŻYWANA",
            IsNew = false,
            SortPriority = 8,
            Url = $"https://allegro.pl/kategoria/muzyka?string={encExactArtist}&stan=u%C5%BCywane&order=p"
        });

        // =========================================================================
        // 2. IMUSIC.PL — Katalog nowych płyt CD i Winyli w Polsce
        // =========================================================================
        if (hasAlbum)
        {
            list.Add(new ProductOffer
            {
                StoreName = "iMusic.pl",
                Title = $"iMusic.pl: {artist} – «{albumTitle}» (Wydania CD / LP)",
                Subtitle = $"Bezpośrednie wyszukiwanie płyty «{albumTitle}» w katalogu iMusic",
                FormatBadge = "ALBUM NOWY",
                IsNew = true,
                SortPriority = 4,
                Url = $"https://imusic.pl/page/search?query={encPlainAlbum}"
            });
        }

        list.Add(new ProductOffer
        {
            StoreName = "iMusic.pl",
            Title = $"iMusic.pl: {artist} – Pełna dyskografia (Wszystkie płyty CD i LP)",
            Subtitle = "Katalog wszystkich dostępnych płyt wykonawcy w iMusic Polska",
            FormatBadge = "NOWE CD/LP",
            IsNew = true,
            SortPriority = 5,
            Url = $"https://imusic.pl/page/search?query={encPlainArtist}"
        });

        // =========================================================================
        // 3. EBAY — Kategorie Muzyka (11233) ze ścisłym dopasowaniem wykonawcy
        // =========================================================================
        if (hasAlbum)
        {
            list.Add(new ProductOffer
            {
                StoreName = "eBay",
                Title = $"eBay: {artist} – «{albumTitle}» (Nowa / Folia)",
                Subtitle = $"Ścisłe dopasowanie «{artist}» + «{albumTitle}» • Od najtańszej",
                FormatBadge = "NEW ALBUM",
                IsNew = true,
                SortPriority = 6,
                Url = $"https://www.ebay.pl/sch/11233/i.html?_nkw={encExactAlbum}&LH_ItemCondition=1000&_sop=15"
            });
        }

        list.Add(new ProductOffer
        {
            StoreName = "eBay",
            Title = $"eBay: {artist} – Wszystkie nowe płyty CD i Winyle",
            Subtitle = $"Ścisłe wyszukiwanie wykonawcy «{artist}» • Stan: Nowe • Od najtańszej",
            FormatBadge = "NEW CD/LP",
            IsNew = true,
            SortPriority = 7,
            Url = $"https://www.ebay.pl/sch/11233/i.html?_nkw={encExactArtist}&LH_ItemCondition=1000&_sop=15"
        });

        list.Add(new ProductOffer
        {
            StoreName = "eBay",
            Title = $"eBay: {artist} – Wydania używane / Pierwsze tłoczenia",
            Subtitle = $"Ścisłe wyszukiwanie wykonawcy «{artist}» • Stan: Używane • Od najtańszej",
            FormatBadge = "UŻYWANA",
            IsNew = false,
            SortPriority = 9,
            Url = $"https://www.ebay.pl/sch/11233/i.html?_nkw={encExactArtist}&LH_ItemCondition=3000&_sop=15"
        });

        return list;
    }
}
