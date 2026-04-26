using System.Text;
using System.Text.Json;
using System.Net;
using System.Text.RegularExpressions;

namespace Go2Web;

public static class ContentFormatter
{
    private static readonly Regex CharsetRegex = new(
        "charset\\s*=\\s*[\"']?(?<charset>[^;\\s\"']+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ScriptStyleRegex = new(
        "<(script|style)[^>]*>.*?</\\1>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex BreakRegex = new(
        "<\\s*br\\s*/?\\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BlockEndRegex = new(
        "</\\s*(p|div|section|article|main|li|tr|h1|h2|h3|h4|h5|h6)\\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AnyTagRegex = new(
        "<[^>]+>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex WhitespaceRegex = new(
        "\\s+",
        RegexOptions.Compiled);

    public static string FormatForDisplay(HttpResponse response)
    {
        var contentType = GetContentType(response.Headers);
        var rawText = DecodeBodyToString(response.Body, response.Headers);

        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        if (contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return PrettyJson(rawText);
        }

        if (contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase) || LooksLikeHtml(rawText))
        {
            return HtmlToText(rawText);
        }

        return rawText;
    }

    public static string DecodeBodyToString(byte[] body, IReadOnlyDictionary<string, string> headers)
    {
        var encoding = GetEncoding(headers);
        return encoding.GetString(body);
    }

    public static string StripHtmlFragment(string html)
    {
        var noTags = AnyTagRegex.Replace(html, " ");
        var decoded = WebUtility.HtmlDecode(noTags);
        return WhitespaceRegex.Replace(decoded, " ").Trim();
    }

    private static string PrettyJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc, new JsonSerializerOptions
            {
                WriteIndented = true,
            });
        }
        catch
        {
            return json;
        }
    }

    private static string HtmlToText(string html)
    {
        var text = ScriptStyleRegex.Replace(html, " ");
        text = BreakRegex.Replace(text, "\n");
        text = BlockEndRegex.Replace(text, "\n");
        text = AnyTagRegex.Replace(text, " ");
        text = WebUtility.HtmlDecode(text);

        var lines = text
            .Split('\n', StringSplitOptions.None)
            .Select(static line => WhitespaceRegex.Replace(line, " ").Trim())
            .ToList();

        var builder = new StringBuilder();
        var previousWasBlank = false;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (previousWasBlank)
                {
                    continue;
                }

                builder.AppendLine();
                previousWasBlank = true;
                continue;
            }

            builder.AppendLine(line);
            previousWasBlank = false;
        }

        return builder.ToString().Trim();
    }

    private static string GetContentType(IReadOnlyDictionary<string, string> headers)
    {
        return headers.TryGetValue("Content-Type", out var contentType)
            ? contentType
            : string.Empty;
    }

    private static Encoding GetEncoding(IReadOnlyDictionary<string, string> headers)
    {
        if (!headers.TryGetValue("Content-Type", out var contentType))
        {
            return Encoding.UTF8;
        }

        var match = CharsetRegex.Match(contentType);
        if (!match.Success)
        {
            return Encoding.UTF8;
        }

        var charset = match.Groups["charset"].Value;
        try
        {
            return Encoding.GetEncoding(charset);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    private static bool LooksLikeHtml(string text)
    {
        return text.Contains("<html", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<body", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("</p>", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<div", StringComparison.OrdinalIgnoreCase);
    }
}