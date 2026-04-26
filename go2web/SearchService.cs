using System.Net;
using System.Text.RegularExpressions;

namespace Go2Web;

public sealed class SearchService
{
    private readonly RawHttpClient _client;
    private static readonly Regex AnchorRegex = new(
        "<a[^>]+href\\s*=\\s*\"(?<href>[^\"]+)\"[^>]*>(?<title>.*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    public SearchService(RawHttpClient client)
    {
        _client = client;
    }

    public IReadOnlyList<SearchResult> SearchTopResults(string query, int top)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<SearchResult>();
        }

        var encoded = Uri.EscapeDataString(query);
        var candidates = new[]
        {
            $"https://lite.duckduckgo.com/lite/?q={encoded}",
            $"https://duckduckgo.com/html/?q={encoded}"
        };

        foreach (var searchUrl in candidates)
        {
            var response = _client.Get(searchUrl, useCache: false);
            if (response.StatusCode < 200 || response.StatusCode >= 400)
            {
                continue;
            }

            var html = ContentFormatter.DecodeBodyToString(response.Body, response.Headers);
            var parsed = ParseResults(html, top);
            if (parsed.Count > 0)
            {
                return parsed;
            }
        }

        return Array.Empty<SearchResult>();
    }

    private static IReadOnlyList<SearchResult> ParseResults(string html, int top)
    {
        var results = new List<SearchResult>(top);
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in AnchorRegex.Matches(html))
        {
            var hrefRaw = match.Groups["href"].Value;
            var titleRaw = match.Groups["title"].Value;

            var title = ContentFormatter.StripHtmlFragment(titleRaw);
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            if (!TryResolveResultUrl(hrefRaw, out var resolvedUrl))
            {
                continue;
            }

            if (!seenUrls.Add(resolvedUrl))
            {
                continue;
            }

            results.Add(new SearchResult(title, resolvedUrl));
            if (results.Count == top)
            {
                break;
            }
        }

        return results;
    }

    private static bool TryResolveResultUrl(string hrefRaw, out string resolved)
    {
        resolved = string.Empty;
        var href = WebUtility.HtmlDecode(hrefRaw).Trim();

        if (string.IsNullOrWhiteSpace(href))
        {
            return false;
        }

        if (href.StartsWith("//", StringComparison.Ordinal))
        {
            href = "https:" + href;
        }

        if (href.StartsWith("/", StringComparison.Ordinal))
        {
            href = "https://duckduckgo.com" + href;
        }

        if (!Uri.TryCreate(href, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!IsHttp(uri))
        {
            return false;
        }

        if (uri.Host.Contains("duckduckgo.com", StringComparison.OrdinalIgnoreCase))
        {
            var query = ParseQuery(uri.Query);
            if (query.TryGetValue("uddg", out var actual) && Uri.TryCreate(actual, UriKind.Absolute, out var unwrapped) && IsHttp(unwrapped))
            {
                resolved = unwrapped.ToString();
                return true;
            }

            return false;
        }

        resolved = uri.ToString();
        return true;
    }

    private static bool IsHttp(Uri uri)
    {
        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var q = query.TrimStart('?');

        if (string.IsNullOrWhiteSpace(q))
        {
            return result;
        }

        var pairs = q.Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in pairs)
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = Uri.UnescapeDataString(pair[..separator].Replace('+', ' '));
            var value = Uri.UnescapeDataString(pair[(separator + 1)..].Replace('+', ' '));
            result[key] = value;
        }

        return result;
    }
}

public sealed record SearchResult(string Title, string Url);