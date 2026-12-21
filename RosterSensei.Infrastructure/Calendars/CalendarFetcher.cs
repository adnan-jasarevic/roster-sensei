using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Infrastructure.Calendars;

// Downloads a calendar from a link a team pasted. The link comes from outside, so the request is fenced in:
// https on port 443 only, every address the name resolves to is checked when connecting (so a name can't
// point at the server's own network, even by changing its DNS answer between checks), at most a few
// redirects that follow the same rules, a short timeout and a size cap.
public sealed class CalendarFetcher : ICalendarFetcher
{
    public const string HttpClientName = "calendar-links";
    // Kept small because the whole calendar, and its parsed copy, sit in memory while it's read. A synced
    // calendar of upcoming matches is a few KB; a bigger calendar can still be imported once as a file.
    public const int MaxBytes = 1024 * 1024;
    private const string TooBigMessage = "That calendar is bigger than 1 MB. To copy it in once, download it and import the file instead.";
    private const int MaxRedirects = 3;

    private readonly IHttpClientFactory _httpClientFactory;

    public CalendarFetcher(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    // The handler for the named client: no proxy (it would connect for us and skip the address check),
    // no automatic redirects, and our own connect step.
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = ConnectToPublicAddressAsync
    };

    public async Task<string> FetchAsync(Uri url, CancellationToken cancellationToken = default)
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);
        var current = url;
        for (var redirects = 0; ; redirects++)
        {
            if (current.Scheme != Uri.UriSchemeHttps || !current.IsDefaultPort)
                throw new CalendarReadException("That link sends the calendar somewhere that isn't allowed.");

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/calendar"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*", 0.5));

            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (HttpRequestException ex) when (ex.InnerException is BlockedAddressException)
            {
                throw new CalendarReadException("That link points to an address that isn't allowed.");
            }
            catch (HttpRequestException)
            {
                throw new CalendarReadException("The calendar couldn't be reached. Check the link, or try again later.");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new CalendarReadException("The calendar took too long to answer. Try again later.");
            }

            using (response)
            {
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    if (redirects >= MaxRedirects)
                        throw new CalendarReadException("That link redirects too many times.");
                    current = location.IsAbsoluteUri ? location : new Uri(current, location);
                    continue;
                }

                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new CalendarReadException("The calendar wasn't found. The link may have been changed or turned off.");
                if (!response.IsSuccessStatusCode)
                    throw new CalendarReadException("The calendar couldn't be reached. Try again later.");
                if (response.Content.Headers.ContentLength > MaxBytes)
                    throw new CalendarReadException(TooBigMessage);

                return await ReadCappedAsync(response.Content, cancellationToken);
            }
        }
    }

    private static async Task<string> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        try
        {
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxBytes)
                    throw new CalendarReadException(TooBigMessage);
                buffer.Write(chunk, 0, read);
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            throw new CalendarReadException("The calendar download broke off. Try again later.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CalendarReadException("The calendar took too long to answer. Try again later.");
        }

        var text = System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        if (!text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            throw new CalendarReadException("That link didn't give a calendar. Use the calendar's .ics (iCal) link.");
        return text;
    }

    private static async ValueTask<Stream> ConnectToPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        // Every answer must be public: a name with one private answer is refused outright.
        if (addresses.Length == 0 || addresses.Any(a => !IsPublic(a)))
            throw new BlockedAddressException();

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    // Public internet addresses only: no loopback, private ranges, link-local (cloud metadata lives there),
    // carrier-grade NAT, multicast, documentation or reserved ranges.
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0
                || b[0] == 10
                || b[0] == 127
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 192 && b[1] == 0 && b[2] == 2)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
                || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                || (b[0] == 203 && b[1] == 0 && b[2] == 113)
                || b[0] >= 224);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.IPv6None) || address.Equals(IPAddress.IPv6Any)
                || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || address.IsIPv6UniqueLocal
                || address.IsIPv4MappedToIPv6)
                return false;
            var b = address.GetAddressBytes();
            // 2000::/3 is the only range handed out on the internet; also skip 2001:db8::/32 (documentation)
            // and 64:ff9b::/96 style NAT64 (outside 2000::/3 anyway).
            if ((b[0] & 0xE0) != 0x20)
                return false;
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8)
                return false;
            return true;
        }

        return false;
    }

    private sealed class BlockedAddressException : Exception;
}
