using System.Net;

namespace MagicLink.Tests.SignIn;

/// <summary>
/// A browser for in-memory hosts: it keeps cookies per site and follows redirects from one host to another, the way a
/// person's browser moves between an application and MagicLink.NET.
/// </summary>
public sealed class Browser(IReadOnlyDictionary<string, HttpMessageHandler> hosts)
{
    private readonly CookieContainer _cookies = new();
    private readonly List<Uri> _visited = [];
    private readonly Lock _lock = new();

    /// <summary>Every address this browser requested, in order.</summary>
    public IList<Uri> Visited
    {
        get
        {
            lock (_lock)
            {
                return [.. _visited];
            }
        }
    }

    /// <summary>Sends one request, with this browser's cookies, without following a redirect.</summary>
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request) => SendAbortableAsync(request, TestContext.Current.CancellationToken);

    /// <summary>Sends one request as <see cref="SendAsync"/> does; cancelling <paramref name="abort"/> aborts it, as closing the tab does.</summary>
    public async Task<HttpResponseMessage> SendAbortableAsync(HttpRequestMessage request, CancellationToken abort)
    {
        var uri = request.RequestUri!;
        lock (_lock)
        {
            _visited.Add(uri);
        }

        var cookieHeader = _cookies.GetCookieHeader(uri);
        if (cookieHeader.Length > 0)
        {
            request.Headers.Add("Cookie", cookieHeader);
        }

        using var client = new HttpClient(hosts[uri.Host], disposeHandler: false);
        var response = await client.SendAsync(request, abort);
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var setCookie in setCookies)
            {
                _cookies.SetCookies(uri, setCookie);
            }
        }

        return response;
    }

    /// <summary>
    /// Opens <paramref name="address"/> and follows redirects, until a page answers or the next address is on
    /// <paramref name="stopAtHost"/>; then that address is returned in the redirect's Location.
    /// </summary>
    public async Task<HttpResponseMessage> NavigateAsync(Uri address, string? stopAtHost = null)
    {
        for (var hop = 0; hop < 20; hop++)
        {
            var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, address));
            if ((int)response.StatusCode is < 300 or >= 400)
            {
                return response;
            }

            var next = new Uri(address, response.Headers.Location!);
            if (string.Equals(next.Host, stopAtHost, StringComparison.Ordinal))
            {
                response.Headers.Location = next;
                return response;
            }

            response.Dispose();
            address = next;
        }

        throw new InvalidOperationException("More than 20 redirects.");
    }

    /// <summary>Sets a cookie for <paramref name="site"/>, as if the site had set it.</summary>
    public void SetCookie(Uri site, string name, string value) => _cookies.SetCookies(site, name + "=" + value + "; path=/; secure");

    /// <summary>Forgets every cookie of <paramref name="site"/>, as when a person signs out of that site.</summary>
    public void ForgetCookiesOf(Uri site)
    {
        foreach (Cookie cookie in _cookies.GetCookies(site))
        {
            cookie.Expired = true;
        }
    }

    /// <summary>Forgets the cookie <paramref name="name"/> of <paramref name="site"/>, as when it expires.</summary>
    public void ForgetCookie(Uri site, string name)
    {
        foreach (Cookie cookie in _cookies.GetCookies(site))
        {
            if (string.Equals(cookie.Name, name, StringComparison.Ordinal))
            {
                cookie.Expired = true;
            }
        }
    }
}
