using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Go2Web;

public sealed class RawHttpClient
{
    private static readonly byte[] HeaderBoundary = "\r\n\r\n"u8.ToArray();
    private static readonly byte[] CrLf = "\r\n"u8.ToArray();

    private readonly string _cacheDirectory;
    private readonly TimeSpan _cacheTtl;
    private readonly int _maxRedirects;

    public RawHttpClient(string cacheDirectory, TimeSpan cacheTtl, int maxRedirects = 5)
    {
        _cacheDirectory = cacheDirectory;
        _cacheTtl = cacheTtl;
        _maxRedirects = maxRedirects;
        Directory.CreateDirectory(_cacheDirectory);
    }

    public HttpResponse Get(string url, bool useCache = true)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException($"Invalid URL: {url}");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Only HTTP/HTTPS URLs are supported.");
        }

        var cacheKey = uri.ToString();
        if (useCache && TryReadFromCache(cacheKey, out var cached))
        {
            return cached;
        }

        var response = FetchWithRedirects(uri, redirectDepth: 0);

        if (useCache && response.StatusCode >= 200 && response.StatusCode < 400)
        {
            WriteToCache(cacheKey, response);
        }

        return response;
    }

    private HttpResponse FetchWithRedirects(Uri uri, int redirectDepth)
    {
        if (redirectDepth > _maxRedirects)
        {
            throw new InvalidOperationException("Too many redirects.");
        }

        var response = FetchSingleRequest(uri);
        response.FinalUrl = uri.ToString();

        if (!IsRedirectStatusCode(response.StatusCode) ||
            !response.Headers.TryGetValue("Location", out var locationValue) ||
            string.IsNullOrWhiteSpace(locationValue))
        {
            return response;
        }

        var nextUri = BuildRedirectUri(uri, locationValue);
        return FetchWithRedirects(nextUri, redirectDepth + 1);
    }

    private static Uri BuildRedirectUri(Uri baseUri, string location)
    {
        var cleaned = location.Trim();
        if (Uri.TryCreate(cleaned, UriKind.Absolute, out var absolute))
        {
            return absolute;
        }

        return new Uri(baseUri, cleaned);
    }

    private static bool IsRedirectStatusCode(int statusCode)
    {
        return statusCode is 301 or 302 or 303 or 307 or 308;
    }

    private HttpResponse FetchSingleRequest(Uri uri)
    {
        using var tcpClient = new TcpClient();
        tcpClient.ReceiveTimeout = 30000;
        tcpClient.SendTimeout = 30000;
        tcpClient.Connect(uri.Host, uri.Port);

        using var networkStream = tcpClient.GetStream();
        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            using var sslStream = new SslStream(networkStream, leaveInnerStreamOpen: false);
            sslStream.AuthenticateAsClient(uri.Host);
            return SendAndParse(sslStream, uri);
        }

        return SendAndParse(networkStream, uri);
    }

    private static HttpResponse SendAndParse(Stream stream, Uri uri)
    {
        var requestBytes = BuildRequestBytes(uri);
        stream.Write(requestBytes, 0, requestBytes.Length);
        stream.Flush();

        var responsePayload = ReadFully(stream);
        return ParseResponse(responsePayload, uri.ToString());
    }

    private static byte[] BuildRequestBytes(Uri uri)
    {
        var hostHeader = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        var pathAndQuery = string.IsNullOrWhiteSpace(uri.PathAndQuery) ? "/" : uri.PathAndQuery;

        var request = new StringBuilder();
        request.Append($"GET {pathAndQuery} HTTP/1.1\r\n");
        request.Append($"Host: {hostHeader}\r\n");
        request.Append("User-Agent: go2web/1.0\r\n");
        request.Append("Accept: application/json, text/html;q=0.9, text/plain;q=0.8, */*;q=0.5\r\n");
        request.Append("Accept-Language: en-US,en;q=0.8\r\n");
        request.Append("Accept-Encoding: identity\r\n");
        request.Append("Connection: close\r\n");
        request.Append("\r\n");

        return Encoding.ASCII.GetBytes(request.ToString());
    }

    private static byte[] ReadFully(Stream stream)
    {
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int bytesRead;
        while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, bytesRead);
        }

        return output.ToArray();
    }

    private static HttpResponse ParseResponse(byte[] payload, string requestUrl)
    {
        var headerEndIndex = IndexOfSequence(payload, HeaderBoundary, 0);
        if (headerEndIndex < 0)
        {
            throw new InvalidOperationException("Invalid HTTP response: headers not found.");
        }

        var headerText = Encoding.ASCII.GetString(payload, 0, headerEndIndex);
        var lines = headerText.Split("\r\n", StringSplitOptions.None);
        if (lines.Length == 0)
        {
            throw new InvalidOperationException("Invalid HTTP response: empty status line.");
        }

        var statusLineParts = lines[0].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (statusLineParts.Length < 2 || !int.TryParse(statusLineParts[1], out var statusCode))
        {
            throw new InvalidOperationException("Invalid HTTP response status line.");
        }

        var reasonPhrase = statusLineParts.Length >= 3 ? statusLineParts[2] : string.Empty;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            headers[key] = value;
        }

        var bodyStart = headerEndIndex + HeaderBoundary.Length;
        var body = new byte[Math.Max(0, payload.Length - bodyStart)];
        Buffer.BlockCopy(payload, bodyStart, body, 0, body.Length);

        if (headers.TryGetValue("Transfer-Encoding", out var transferEncoding) &&
            transferEncoding.Contains("chunked", StringComparison.OrdinalIgnoreCase))
        {
            body = DecodeChunkedBody(body);
        }

        if (headers.TryGetValue("Content-Length", out var contentLengthText) &&
            int.TryParse(contentLengthText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var contentLength) &&
            contentLength >= 0 &&
            body.Length >= contentLength)
        {
            body = body[..contentLength];
        }

        return new HttpResponse
        {
            StatusCode = statusCode,
            ReasonPhrase = reasonPhrase,
            Headers = headers,
            Body = body,
            FinalUrl = requestUrl,
            FromCache = false,
        };
    }

    private static byte[] DecodeChunkedBody(byte[] chunkedBody)
    {
        using var output = new MemoryStream();
        var cursor = 0;

        while (cursor < chunkedBody.Length)
        {
            var sizeLineEnd = IndexOfSequence(chunkedBody, CrLf, cursor);
            if (sizeLineEnd < 0)
            {
                break;
            }

            var sizeLine = Encoding.ASCII.GetString(chunkedBody, cursor, sizeLineEnd - cursor);
            var semicolonIndex = sizeLine.IndexOf(';');
            if (semicolonIndex >= 0)
            {
                sizeLine = sizeLine[..semicolonIndex];
            }

            if (!int.TryParse(sizeLine.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var chunkSize))
            {
                throw new InvalidOperationException("Invalid chunk size in HTTP response.");
            }

            cursor = sizeLineEnd + CrLf.Length;

            if (chunkSize == 0)
            {
                break;
            }

            if (cursor + chunkSize > chunkedBody.Length)
            {
                throw new InvalidOperationException("Invalid chunked response length.");
            }

            output.Write(chunkedBody, cursor, chunkSize);
            cursor += chunkSize;

            if (cursor + 1 < chunkedBody.Length &&
                chunkedBody[cursor] == (byte)'\r' &&
                chunkedBody[cursor + 1] == (byte)'\n')
            {
                cursor += 2;
            }
        }

        return output.ToArray();
    }

    private static int IndexOfSequence(byte[] source, byte[] sequence, int startIndex)
    {
        for (var i = startIndex; i <= source.Length - sequence.Length; i++)
        {
            var found = true;
            for (var j = 0; j < sequence.Length; j++)
            {
                if (source[i + j] != sequence[j])
                {
                    found = false;
                    break;
                }
            }

            if (found)
            {
                return i;
            }
        }

        return -1;
    }

    private bool TryReadFromCache(string cacheKey, out HttpResponse response)
    {
        response = new HttpResponse();
        var filePath = GetCachePath(cacheKey);

        if (!File.Exists(filePath))
        {
            return false;
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var entry = JsonSerializer.Deserialize<CacheEntry>(json);
            if (entry is null)
            {
                return false;
            }

            if (DateTimeOffset.UtcNow - entry.CreatedUtc > _cacheTtl)
            {
                File.Delete(filePath);
                return false;
            }

            response = new HttpResponse
            {
                StatusCode = entry.StatusCode,
                ReasonPhrase = entry.ReasonPhrase,
                Headers = entry.Headers ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                Body = Convert.FromBase64String(entry.BodyBase64 ?? string.Empty),
                FinalUrl = string.IsNullOrWhiteSpace(entry.FinalUrl) ? cacheKey : entry.FinalUrl,
                FromCache = true,
            };

            return true;
        }
        catch
        {
            return false;
        }
    }

    private void WriteToCache(string cacheKey, HttpResponse response)
    {
        var filePath = GetCachePath(cacheKey);
        var entry = new CacheEntry
        {
            CreatedUtc = DateTimeOffset.UtcNow,
            StatusCode = response.StatusCode,
            ReasonPhrase = response.ReasonPhrase,
            Headers = response.Headers,
            BodyBase64 = Convert.ToBase64String(response.Body),
            FinalUrl = response.FinalUrl,
        };

        var json = JsonSerializer.Serialize(entry);
        File.WriteAllText(filePath, json);
    }

    private string GetCachePath(string cacheKey)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey));
        var hash = Convert.ToHexString(hashBytes);
        return Path.Combine(_cacheDirectory, $"{hash}.json");
    }

    private sealed class CacheEntry
    {
        public DateTimeOffset CreatedUtc { get; set; }

        public int StatusCode { get; set; }

        public string ReasonPhrase { get; set; } = string.Empty;

        public Dictionary<string, string>? Headers { get; set; }

        public string? BodyBase64 { get; set; }

        public string? FinalUrl { get; set; }
    }
}

public sealed class HttpResponse
{
    public int StatusCode { get; set; }

    public string ReasonPhrase { get; set; } = string.Empty;

    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public byte[] Body { get; set; } = Array.Empty<byte>();

    public string FinalUrl { get; set; } = string.Empty;

    public bool FromCache { get; set; }
}