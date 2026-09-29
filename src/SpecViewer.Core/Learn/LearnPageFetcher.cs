using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SpecViewer.Core.Learn;

/// <summary>Microsoft Learn のページを取得して、更新日と本文テキストを取り出す。</summary>
public sealed class LearnPageFetcher : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public LearnPageFetcher(HttpClient? client = null, TimeSpan? timeout = null)
    {
        if (client is not null)
        {
            _http = client;
            _ownsClient = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            };
            _http = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(30) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("SpecViewer/1.0 (+local document update checker)");
            _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.8,ja;q=0.6");
            _ownsClient = true;
        }
    }

    public async Task<LearnPage> FetchAsync(string url, CancellationToken token = default)
    {
        var page = new LearnPage { Url = url, FinalUrl = url };
        if (string.IsNullOrWhiteSpace(url) ||
            !(url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            page.Error = "URL が空か、http/https ではありません。";
            return page;
        }

        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false);
            page.HttpStatus = (int)response.StatusCode;
            page.FinalUrl = response.RequestMessage?.RequestUri?.ToString() ?? url;

            if (!response.IsSuccessStatusCode)
            {
                page.Error = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
                return page;
            }

            var html = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);

            // PDF などの HTML 以外は、タグを剥がしても中身のテキストにならない
            // （Oracle の価格表はバイナリのまま、Dynamics のライセンス ガイドは
            // アクセシビリティ レポートだけが読めてしまう）。本文なしとして扱う。
            var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (!IsReadableText(mediaType, html))
            {
                page.IsBinary = true;
                page.Error = $"HTML 以外のため本文を取得していません（{(mediaType.Length > 0 ? mediaType : "形式不明")}）。";
                return page;
            }

            Populate(page, html);
            return page;
        }
        catch (TaskCanceledException) when (!token.IsCancellationRequested)
        {
            page.Error = "タイムアウトしました。";
            return page;
        }
        catch (HttpRequestException ex)
        {
            page.Error = "接続できません：" + ex.Message;
            return page;
        }
    }

    /// <summary>本文テキストとして読める形式か。PDF・画像・オフィス文書は読めない。</summary>
    public static bool IsReadableText(string mediaType, string body)
    {
        if (body.StartsWith("%PDF", StringComparison.Ordinal)) return false;
        if (mediaType.Length == 0) return true;
        return mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || mediaType.Contains("html", StringComparison.OrdinalIgnoreCase)
            || mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.Contains("json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>取得済みの HTML から各項目を埋める（テストから直接呼べるようにしてある）。</summary>
    public static void Populate(LearnPage page, string html)
    {
        var title = Regex.Match(html, @"<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        page.Title = title.Success ? WebUtility.HtmlDecode(title.Groups[1].Value).Trim() : string.Empty;
        page.Description = Meta(html, "description");
        page.Service = Meta(html, "ms.service");
        page.GitUrl = Meta(html, "original_content_git_url");
        page.MsDate = ParseDate(Meta(html, "ms.date"));
        page.UpdatedAt = ParseDate(Meta(html, "updated_at"));
        page.ContentText = ExtractMainText(html);
        page.ContentHash = Hash(page.ContentText);
    }

    public static string Meta(string html, string name)
    {
        var m = Regex.Match(html,
            @"<meta\s+[^>]*name\s*=\s*""" + Regex.Escape(name) + @"""[^>]*content\s*=\s*""([^""]*)""",
            RegexOptions.IgnoreCase);
        if (m.Success) return WebUtility.HtmlDecode(m.Groups[1].Value).Trim();

        m = Regex.Match(html,
            @"<meta\s+[^>]*content\s*=\s*""([^""]*)""[^>]*name\s*=\s*""" + Regex.Escape(name) + @"""",
            RegexOptions.IgnoreCase);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : string.Empty;
    }

    public static DateOnly? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var m = Regex.Match(value, @"(\d{4})[-/](\d{1,2})[-/](\d{1,2})");
        if (m.Success &&
            int.TryParse(m.Groups[1].Value, out int y) &&
            int.TryParse(m.Groups[2].Value, out int mo) &&
            int.TryParse(m.Groups[3].Value, out int d))
        {
            try
            {
                return new DateOnly(y, mo, d);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
        {
            return DateOnly.FromDateTime(dt);
        }
        return null;
    }

    /// <summary>&lt;main&gt; の中身をテキストにする。h1 があればそこから（ページ共通のナビを落とすため）。</summary>
    public static string ExtractMainText(string html)
    {
        int start = html.IndexOf("<main", StringComparison.OrdinalIgnoreCase);
        int end = html.LastIndexOf("</main>", StringComparison.OrdinalIgnoreCase);
        string region = start >= 0 && end > start ? html[start..end] : html;

        int h1 = region.IndexOf("<h1", StringComparison.OrdinalIgnoreCase);
        if (h1 > 0) region = region[h1..];

        region = Regex.Replace(region, @"(?s)<(script|style|svg|noscript)[^>]*>.*?</\1>", " ", RegexOptions.IgnoreCase);
        region = Regex.Replace(region, @"(?s)<!--.*?-->", " ");
        region = Regex.Replace(region, @"</(p|div|li|tr|h[1-6]|section|table|thead|tbody)\s*>", "\n", RegexOptions.IgnoreCase);
        region = Regex.Replace(region, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        region = Regex.Replace(region, @"</t[dh]\s*>", " | ", RegexOptions.IgnoreCase);
        region = Regex.Replace(region, "<[^>]+>", " ");
        region = WebUtility.HtmlDecode(region);

        var lines = region.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            var line = Regex.Replace(raw, @"[ \t ]+", " ").Trim();
            line = line.TrimEnd('|', ' ');
            if (line.Length == 0) continue;
            sb.Append(line).Append('\n');
        }
        return sb.ToString().TrimEnd('\n');
    }

    public static string Hash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes)[..16];
    }

    public void Dispose()
    {
        if (_ownsClient) _http.Dispose();
    }
}
