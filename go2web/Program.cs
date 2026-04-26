using Go2Web;

namespace Go2Web;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || HasOption(args, "-h", "--help"))
            {
                PrintHelp();
                return 0;
            }

            var hasUrl = HasOption(args, "-u");
            var hasSearch = HasOption(args, "-s");

            if (hasUrl && hasSearch)
            {
                Console.Error.WriteLine("Use either -u or -s, not both in one command.");
                Console.Error.WriteLine();
                PrintHelp();
                return 1;
            }

            var cacheDirectory = Path.Combine(AppContext.BaseDirectory, ".cache");
            var client = new RawHttpClient(cacheDirectory, TimeSpan.FromMinutes(5), maxRedirects: 8);

            if (TryGetOptionValue(args, "-u", out var urlValue))
            {
                return HandleUrlCommand(client, urlValue!);
            }

            if (TryGetSearchTerm(args, out var term))
            {
                var openIndex = TryGetOpenIndex(args);
                return HandleSearchCommand(client, term!, openIndex);
            }

            Console.Error.WriteLine("Invalid arguments.");
            Console.Error.WriteLine();
            PrintHelp();
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int HandleUrlCommand(RawHttpClient client, string urlValue)
    {
        var response = client.Get(urlValue, useCache: true);
        PrintResponse(response);
        return 0;
    }

    private static int HandleSearchCommand(RawHttpClient client, string term, int? openIndex)
    {
        var searchService = new SearchService(client);
        var results = searchService.SearchTopResults(term, 10);

        if (results.Count == 0)
        {
            Console.WriteLine("No results found.");
            return 0;
        }

        Console.WriteLine($"Top {results.Count} results for: {term}");
        Console.WriteLine();

        for (var i = 0; i < results.Count; i++)
        {
            var item = results[i];
            Console.WriteLine($"{i + 1}. {item.Title}");
            Console.WriteLine($"   {item.Url}");
        }

        if (!openIndex.HasValue)
        {
            return 0;
        }

        if (openIndex.Value < 1 || openIndex.Value > results.Count)
        {
            Console.Error.WriteLine($"--open index must be between 1 and {results.Count}.");
            return 1;
        }

        var chosen = results[openIndex.Value - 1];
        Console.WriteLine();
        Console.WriteLine($"Opening result {openIndex.Value}: {chosen.Url}");
        Console.WriteLine();

        var response = client.Get(chosen.Url, useCache: true);
        PrintResponse(response);
        return 0;
    }

    private static void PrintResponse(HttpResponse response)
    {
        var cacheLabel = response.FromCache ? " (cache hit)" : string.Empty;
        Console.WriteLine($"URL: {response.FinalUrl}{cacheLabel}");
        Console.WriteLine($"Status: {response.StatusCode} {response.ReasonPhrase}");
        Console.WriteLine();

        var formatted = ContentFormatter.FormatForDisplay(response);
        if (string.IsNullOrWhiteSpace(formatted))
        {
            Console.WriteLine("[No textual response body]");
            return;
        }

        Console.WriteLine(formatted);
    }

    private static bool HasOption(string[] args, params string[] names)
    {
        return args.Any(arg => names.Any(name =>
            string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool TryGetOptionValue(string[] args, string option, out string? value)
    {
        value = null;
        var index = Array.FindIndex(args,
            arg => string.Equals(arg, option, StringComparison.OrdinalIgnoreCase));

        if (index < 0)
        {
            return false;
        }

        if (index == args.Length - 1)
        {
            throw new ArgumentException($"{option} requires a value.");
        }

        value = args[index + 1];
        return true;
    }

    private static bool TryGetSearchTerm(string[] args, out string? term)
    {
        term = null;
        var index = Array.FindIndex(args,
            arg => string.Equals(arg, "-s", StringComparison.OrdinalIgnoreCase));

        if (index < 0)
        {
            return false;
        }

        var words = new List<string>();
        for (var i = index + 1; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--open", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            words.Add(args[i]);
        }

        if (words.Count == 0)
        {
            throw new ArgumentException("-s requires a search term.");
        }

        term = string.Join(" ", words);
        return true;
    }

    private static int? TryGetOpenIndex(string[] args)
    {
        var index = Array.FindIndex(args,
            arg => string.Equals(arg, "--open", StringComparison.OrdinalIgnoreCase));

        if (index < 0)
        {
            return null;
        }

        if (index == args.Length - 1)
        {
            throw new ArgumentException("--open requires a positive number.");
        }

        if (!int.TryParse(args[index + 1], out var parsed) || parsed < 1)
        {
            throw new ArgumentException("--open requires a positive number.");
        }

        return parsed;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("go2web - simple CLI web requester/searcher");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  go2web -u <URL>                 make HTTP request and print readable response");
        Console.WriteLine("  go2web -s <search-term>         search term and print top 10 results");
        Console.WriteLine("  go2web -s <search-term> --open <n>  fetch the nth search result URL");
        Console.WriteLine("  go2web -h                       show this help");
        Console.WriteLine();
        Console.WriteLine("Notes:");
        Console.WriteLine("  - HTTP/HTTPS uses raw sockets (no HttpClient/WebRequest libraries)");
        Console.WriteLine("  - Redirects are followed automatically");
        Console.WriteLine("  - Responses are cached for 5 minutes in .cache/");
        Console.WriteLine("  - JSON and HTML responses are both handled");
    }
}
