using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RADYJKO;

public static class LyricsService
{
    private static readonly HttpClient _http = SecurityManager.CreateSecureHttpClient(8, false);

    public static async Task<(string Title, string Lyrics, bool Found)> FetchLyricsAsync(string rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery) || rawQuery == "Ładowanie...")
            return (string.Empty, "Włącz stację z utworem lub wpisz wykonawcę i tytuł powyżej.", false);

        try
        {
            string cleaned = Regex.Replace(rawQuery, @"\([^\)]*\)|\[[^\]]*\]", " ");
            cleaned = Regex.Replace(cleaned, @"(?i)\b(feat\.?|ft\.?|official|radio edit|remaster(ed)?|live|hd|hq)\b.*", " ");
            cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();

            string url = $"https://lrclib.net/api/search?q={Uri.EscapeDataString(cleaned)}";
            var json = await _http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
            {
                for (int i = 0; i < doc.RootElement.GetArrayLength(); i++)
                {
                    var item = doc.RootElement[i];
                    string artist = item.TryGetProperty("artistName", out var a) ? a.GetString() ?? "" : "";
                    string track = item.TryGetProperty("trackName", out var t) ? t.GetString() ?? "" : "";
                    string plain = item.TryGetProperty("plainLyrics", out var pl) ? pl.GetString() ?? "" : "";
                    string synced = item.TryGetProperty("syncedLyrics", out var sl) ? sl.GetString() ?? "" : "";

                    string text = !string.IsNullOrWhiteSpace(plain)
                        ? plain
                        : Regex.Replace(synced, @"\[\d{2}:\d{2}(\.\d{2,3})?\]\s*", "");

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        string displayTitle = !string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(track)
                            ? $"{artist} – {track}"
                            : cleaned;
                        return (displayTitle, text.Trim(), true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            return (rawQuery, $"Nie udało się połączyć z bazą tekstów LRCLIB ({ex.Message}).", false);
        }

        return (rawQuery, $"Nie znaleziono tekstu piosenki dla: {rawQuery}\n\nWskazówka: Spróbuj wpisać prostszy format: Wykonawca Tytuł.", false);
    }
}
