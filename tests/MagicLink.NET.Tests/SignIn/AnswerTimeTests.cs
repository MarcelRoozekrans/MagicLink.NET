using System.Net;
using Microsoft.Extensions.Logging;

namespace MagicLink.Tests.SignIn;

// docs/specs/magiclink-net-confirm-sign-in-with-a-link-or-a-code.md, criterion 9: starting a sign-in takes at least
// MinimumAnswerTime for every address, known or not and limited or not; a slower answer is logged; a client over its
// limit is not looked up. The clock stands still until a test moves it, so no test depends on how fast the machine is.
public sealed class AnswerTimeTests(AnswerTimeHosts hosts) : IClassFixture<AnswerTimeHosts>
{
    private static readonly Uri EmailForm = new(SignInHosts.MagicLink, "/signin?ReturnUrl=%2Fdone");
    private static readonly TimeSpan JustBefore = AnswerTimeHosts.MinimumAnswerTime - TimeSpan.FromMilliseconds(1);

    // Only guards against a test that hangs; no assertion depends on it.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(AnswerTimeHosts.KnownPerson)]
    [InlineData(AnswerTimeHosts.UnknownPerson)]
    public async Task The_answer_waits_for_the_minimum_answer_time(string email)
    {
        hosts.ClientAddress = null;
        var answer = await StartAsync(hosts.NewBrowser(), email);

        hosts.Time.Advance(JustBefore);
        Assert.False(answer.IsCompleted);

        hosts.Time.Advance(TimeSpan.FromMilliseconds(1));
        using var response = await answer.WaitAsync(Patience, Cancel);
        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Null(await hosts.NextHandledAsync());
    }

    [Fact]
    public async Task A_client_over_its_limit_waits_for_the_minimum_answer_time_too_and_is_not_looked_up()
    {
        hosts.ClientAddress = IPAddress.Parse("192.0.2.30");
        await AnswerAsync(await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.KnownPerson));
        var lookUps = hosts.LookUps;

        var answer = await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.KnownPerson);
        hosts.Time.Advance(JustBefore);
        Assert.False(answer.IsCompleted);
        hosts.Time.Advance(TimeSpan.FromMilliseconds(1));
        using var limited = await answer.WaitAsync(Patience, Cancel);

        Assert.Equal(HttpStatusCode.SeeOther, limited.StatusCode);
        Assert.Equal("/signin/code", limited.Headers.Location!.OriginalString);
        Assert.Equal(lookUps, hosts.LookUps);
        Assert.Null(await hosts.NextHandledAsync());
        Assert.Contains(hosts.Logs.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains(RequestId(limited), StringComparison.Ordinal)
            && entry.Message.Contains("client IP address", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_lookup_slower_than_the_minimum_is_answered_when_it_ends_and_logged()
    {
        hosts.ClientAddress = null;
        hosts.HoldSlowLookUp();
        var answer = await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.SlowPerson);

        hosts.Time.Advance(AnswerTimeHosts.MinimumAnswerTime);
        hosts.Time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.False(answer.IsCompleted);

        // The clock does not move again: the answer comes when the lookup ends, not a minimum answer time after it.
        hosts.AnswerSlowLookUp();
        using var response = await answer.WaitAsync(Patience, Cancel);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Null(await hosts.NextHandledAsync());
        var slow = Assert.Single(hosts.Logs.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("minimum answer time", StringComparison.Ordinal)
            && entry.Message.Contains(RequestId(response), StringComparison.Ordinal));
        Assert.Contains("00:00:00.8000000", slow.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(AnswerTimeHosts.SlowPerson, slow.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Work_that_fits_within_the_minimum_is_not_logged_however_late_the_wait_ends()
    {
        hosts.ClientAddress = null;
        hosts.HoldSlowLookUp();
        var answer = await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.SlowPerson);
        var read = hosts.TimestampsRead;

        // The work takes 20 ms; only once it is measured does the clock move on, in one step to 1 ms past the minimum.
        hosts.Time.Advance(TimeSpan.FromMilliseconds(20));
        hosts.AnswerSlowLookUp();
        while (hosts.TimestampsRead == read)
        {
            await Task.Delay(10, Cancel);
        }

        hosts.Time.Advance(AnswerTimeHosts.MinimumAnswerTime - TimeSpan.FromMilliseconds(19));
        using var response = await answer.WaitAsync(Patience, Cancel);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Null(await hosts.NextHandledAsync());
        Assert.DoesNotContain(hosts.Logs.Entries, entry =>
            entry.Message.Contains("minimum answer time", StringComparison.Ordinal)
            && entry.Message.Contains(RequestId(response), StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_code_lasts_its_whole_lifetime_from_the_answer()
    {
        hosts.ClientAddress = null;
        var lifetime = new MagicLinkOptions().CodeLifetime;

        // The cookie's expiry is to the second. Starting at .600 of a second puts the answer, 500 ms later, in the next
        // second, so an expiry counted from the start shows up one second short.
        var second = TimeSpan.TicksPerSecond;
        hosts.Time.Advance(TimeSpan.FromTicks((((6 * second / 10) - (hosts.Time.GetUtcNow().Ticks % second)) + second) % second));
        var browser = hosts.NewBrowser();
        using var started = await AnswerAsync(await StartAsync(browser, AnswerTimeHosts.KnownPerson));
        var answeredAt = hosts.Time.GetUtcNow();
        var email = await hosts.EmailOfAsync(RequestId(started));

        Assert.Equal(answeredAt + lifetime, email.ExpiresAt);
        var expiresAt = answeredAt + lifetime;
        Assert.Equal(expiresAt.AddTicks(-(expiresAt.Ticks % second)), CookieExpiry(started));

        // The request was created when the start began; the person got the answer a minimum answer time later.
        hosts.Time.Advance(lifetime - TimeSpan.FromMilliseconds(1));
        using var confirmed = await SignInFlow.TypeCodeAsync(browser, email.Code);

        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);
        Assert.Equal("/done", confirmed.Headers.Location!.OriginalString);
        Assert.Null(await hosts.NextHandledAsync());
    }

    [Fact]
    public async Task A_store_that_overruns_the_minimum_answer_time_shortens_the_code_by_the_overrun_only()
    {
        hosts.ClientAddress = null;
        var lifetime = new MagicLinkOptions().CodeLifetime;
        var browser = hosts.NewBrowser();
        var startedAt = hosts.Time.GetUtcNow();

        // Storing the request runs the overrun past the minimum answer time, so the answer goes out that much later than
        // planned. The lifetime was written before, so it counts from the planned answer: the minimum answer time after
        // the start (issue #88).
        using var started = await (await StartAsync(browser, AnswerTimeHosts.OverrunPerson)).WaitAsync(Patience, Cancel);
        Assert.Null(await hosts.NextHandledAsync());
        var answeredAt = hosts.Time.GetUtcNow();
        Assert.Equal(startedAt + AnswerTimeHosts.MinimumAnswerTime + AnswerTimeHosts.Overrun, answeredAt);
        var email = await hosts.EmailOfAsync(RequestId(started));

        var expiresAt = startedAt + AnswerTimeHosts.MinimumAnswerTime + lifetime;
        Assert.Equal(expiresAt, email.ExpiresAt);
        Assert.Equal(expiresAt.AddTicks(-(expiresAt.Ticks % TimeSpan.TicksPerSecond)), CookieExpiry(started));
        Assert.Contains(hosts.Logs.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("minimum answer time", StringComparison.Ordinal)
            && entry.Message.Contains(RequestId(started), StringComparison.Ordinal));

        // The code still works until its lifetime from the planned answer.
        hosts.Time.Advance(expiresAt - answeredAt - TimeSpan.FromMilliseconds(1));
        using var confirmed = await SignInFlow.TypeCodeAsync(browser, email.Code);

        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);
        Assert.Equal("/done", confirmed.Headers.Location!.OriginalString);
        Assert.Null(await hosts.NextHandledAsync());
    }

    [Fact]
    public async Task A_source_that_cannot_answer_gives_the_error_page_after_the_minimum_answer_time()
    {
        hosts.ClientAddress = null;
        var answer = await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.FailingPerson);

        hosts.Time.Advance(JustBefore);
        Assert.False(answer.IsCompleted);
        hosts.Time.Advance(TimeSpan.FromMilliseconds(1));
        using var response = await answer.WaitAsync(Patience, Cancel);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.IsType<InvalidOperationException>(await hosts.NextHandledAsync());
    }

    [Fact]
    public async Task An_aborted_request_ends_the_wait_without_an_exception()
    {
        hosts.ClientAddress = null;
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var started = StartedCount();
        var answer = await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.KnownPerson, abort.Token);

        // Once the request is started, the page only waits; the clock never moves, so only the abort ends the wait.
        while (StartedCount() == started)
        {
            await Task.Delay(10, Cancel);
        }

        await abort.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answer.WaitAsync(Patience, Cancel));
        Assert.Null(await hosts.NextHandledAsync().WaitAsync(Patience, Cancel));
    }

    [Fact]
    public async Task Known_and_unknown_addresses_still_get_the_same_answer()
    {
        hosts.ClientAddress = null;
        using var known = await AnswerAsync(await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.KnownPerson));
        using var unknown = await AnswerAsync(await StartAsync(hosts.NewBrowser(), AnswerTimeHosts.UnknownPerson));

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(known.Headers.Location, unknown.Headers.Location);
        Assert.Equal(CookieShapes(known), CookieShapes(unknown));
        Assert.Equal(await known.Content.ReadAsStringAsync(Cancel), await unknown.Content.ReadAsStringAsync(Cancel));
    }

    /// <summary>How many sign-in requests the page started so far.</summary>
    private int StartedCount() => hosts.Logs.Entries.Count(static entry =>
        string.Equals(entry.Category, "MagicLink.SignIn", StringComparison.Ordinal) && entry.Message.EndsWith(" started.", StringComparison.Ordinal));

    /// <summary>
    /// Opens the email form, types <paramref name="email"/> and returns the answer still to come, once the page has
    /// started its wait for the minimum answer time.
    /// </summary>
    private async Task<Task<HttpResponseMessage>> StartAsync(Browser browser, string email, CancellationToken? abort = null)
    {
        HtmlForm form;
        using (var page = await browser.NavigateAsync(EmailForm))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            form = await HtmlForm.ReadAsync(page);
        }

        var answer = form.SubmitAbortableAsync(browser, abort ?? Cancel, ("email", email));
        Assert.True(await hosts.FloorsStarted.WaitAsync(Patience, Cancel), "The sign-in page did not start its wait.");
        return answer;
    }

    /// <summary>Moves the clock past the minimum answer time and returns the answer, once it comes.</summary>
    private async Task<HttpResponseMessage> AnswerAsync(Task<HttpResponseMessage> answer)
    {
        hosts.Time.Advance(AnswerTimeHosts.MinimumAnswerTime);
        var response = await answer.WaitAsync(Patience, Cancel);
        Assert.Null(await hosts.NextHandledAsync());
        return response;
    }

    /// <summary>Each cookie the answer sets, with its value replaced by its length: what an onlooker can compare.</summary>
    private static List<string> CookieShapes(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? [.. cookies.Select(static cookie =>
            {
                var equals = cookie.IndexOf('=', StringComparison.Ordinal);
                var end = cookie.IndexOf(';', StringComparison.Ordinal);
                end = end < 0 ? cookie.Length : end;

                // The expiry is to the second, and the clock moved between the two answers.
                var attributes = string.Join(';', cookie[end..].Split(';').Where(static part => !part.TrimStart().StartsWith("expires=", StringComparison.OrdinalIgnoreCase)));
                return cookie[..equals] + "=<" + (end - equals - 1) + ">" + attributes;
            }).Order(StringComparer.Ordinal)]
            : [];

    /// <summary>When the binding cookie the answer sets expires, to the second.</summary>
    private static DateTimeOffset CookieExpiry(HttpResponseMessage response)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(static cookie => cookie.StartsWith(SignInRequest.BindingCookie + "=", StringComparison.Ordinal));
        var expires = cookie.Split(';').Select(static part => part.Trim()).Single(static part => part.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
        return DateTimeOffset.Parse(expires["expires=".Length..], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
    }

    /// <summary>The sign-in request named by the binding cookie the answer sets.</summary>
    private static string RequestId(HttpResponseMessage response)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(static cookie => cookie.StartsWith(SignInRequest.BindingCookie + "=", StringComparison.Ordinal));
        var value = cookie[(SignInRequest.BindingCookie.Length + 1)..];
        return value[..value.IndexOf('.', StringComparison.Ordinal)];
    }
}
