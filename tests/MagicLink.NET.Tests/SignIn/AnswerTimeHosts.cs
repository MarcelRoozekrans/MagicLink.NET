using System.Net;
using System.Threading.Channels;
using MagicLink.PostgreSql.Tests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace MagicLink.Tests.SignIn;

/// <summary>
/// MagicLink.NET in memory with the minimum answer time on, on a clock whose timers fire only when a test moves it, and
/// a source a test can hold up or make fail. A client IP address may start one sign-in before its limit applies.
/// </summary>
public sealed class AnswerTimeHosts : IAsyncLifetime
{
    /// <summary>The minimum answer time these hosts use, the default.</summary>
    public static readonly TimeSpan MinimumAnswerTime = TimeSpan.FromMilliseconds(500);

    /// <summary>An address the source knows.</summary>
    public const string KnownPerson = "known@example.com";

    /// <summary>An address the source does not know.</summary>
    public const string UnknownPerson = "unknown@example.com";

    /// <summary>An address the source answers for only once a test releases it with <see cref="AnswerSlowLookUp"/>.</summary>
    public const string SlowPerson = "slow@example.com";

    /// <summary>An address the source cannot answer for: it throws.</summary>
    public const string FailingPerson = "failing@example.com";

    /// <summary>
    /// An address the source knows, after whose lookup the work takes <see cref="Overrun"/> longer than the minimum answer
    /// time: the first time MagicLink.NET reads the clock after the lookup, the clock moves on by that much.
    /// </summary>
    public const string OverrunPerson = "overrun@example.com";

    /// <summary>How far past the minimum answer time the work for <see cref="OverrunPerson"/> runs.</summary>
    public static readonly TimeSpan Overrun = TimeSpan.FromSeconds(2);

    // Test hosts read no settings files, so they need no file watchers.
    private static readonly string[] HostArgs = ["--hostBuilder:reloadConfigOnChange=false"];

    private readonly PostgresDatabase _database = new();
    private readonly Channel<Exception?> _handled = Channel.CreateUnbounded<Exception?>();
    private WebApplication? _magicLink;
    private TaskCompletionSource<SignInAccess> _slowLookUp = NewSlowLookUp();
    private int _lookUps;
    private int _overrunOnNextRead;
    private int _timestampsRead;

    /// <summary>MagicLink.NET's clock: it stands still until a test moves it.</summary>
    internal FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    /// <summary>What MagicLink.NET logged.</summary>
    internal ListLoggerProvider Logs { get; } = new();

    /// <summary>How many times the source was asked about an address.</summary>
    internal int LookUps => Volatile.Read(ref _lookUps);

    /// <summary>The IP address requests come from, or null for none, which the per-client limit does not count.</summary>
    internal IPAddress? ClientAddress { get; set; }

    /// <summary>Released each time a sign-in start begins its wait for the minimum answer time.</summary>
    internal SemaphoreSlim FloorsStarted { get; } = new(0);

    /// <summary>
    /// How many times MagicLink.NET read the clock's timestamp. The sign-in page does so when a start begins and again
    /// when its work is done, which lets a test move the clock only after the work was measured.
    /// </summary>
    internal int TimestampsRead => Volatile.Read(ref _timestampsRead);

    /// <summary>The sign-in emails MagicLink.NET sent.</summary>
    internal Mailbox Mailbox { get; } = new();

    /// <summary>The email of the sign-in request <paramref name="requestId"/>, once it arrives.</summary>
    internal async Task<SignInMessage> EmailOfAsync(string requestId)
    {
        for (var index = 0; ; index++)
        {
            var message = await Mailbox.WaitForAsync(index);
            if (string.Equals(message.RequestId, requestId, StringComparison.Ordinal))
            {
                return message;
            }
        }
    }

    /// <summary>A fresh browser, without cookies.</summary>
    public Browser NewBrowser()
    {
        _ = _database.ConnectionString; // Skips, or fails in CI, without a database.
        return new Browser(new Dictionary<string, HttpMessageHandler>(StringComparer.Ordinal) { [SignInHosts.MagicLink.Host] = _magicLink!.GetTestServer().CreateHandler() });
    }

    /// <summary>Lets the source answer for <see cref="SlowPerson"/>, which it does not do until now.</summary>
    internal void AnswerSlowLookUp() => _slowLookUp.SetResult(SignInAccess.Allowed([]));

    /// <summary>
    /// Waits for the next form post MagicLink.NET handled to end, and returns the exception it ended with, or null when it
    /// ended without one.
    /// </summary>
    internal async Task<Exception?> NextHandledAsync() => await _handled.Reader.ReadAsync(TestContext.Current.CancellationToken);

    public async ValueTask InitializeAsync()
    {
        await _database.InitializeAsync();
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresDatabase.Variable)))
        {
            return;
        }

        var builder = WebApplication.CreateSlimBuilder(HostArgs);
        builder.WebHost.UseTestServer(server => server.BaseAddress = SignInHosts.MagicLink);
        builder.Services.AddOpenIddict()
            .AddCore(options => options.UsePostgreSql(store => store.ConnectionString = _database.ConnectionString))
            .AddMagicLinkServer(server => server.SetIssuer(SignInHosts.MagicLink).AddEphemeralEncryptionKey().AddEphemeralSigningKey());
        builder.Services.AddSingleton<ISignInSource>(new HeldSource(this));
        builder.Services.AddSingleton<ISignInMessageSender>(Mailbox);
        builder.Services.AddSingleton<IApprovalMessageSender>(Mailbox);
        builder.Services.AddSingleton<TimeProvider>(new WatchedClock(this));
        builder.Services.Configure<MagicLinkOptions>(static options =>
        {
            options.MinimumAnswerTime = MinimumAnswerTime;
            options.MaxSignInsPerClient = 1;
        });
        builder.Logging.AddProvider(Logs);

        _magicLink = builder.Build();

        // A host's error page, as an app would add one: a source that cannot answer gives it.
        _magicLink.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = static context =>
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                return Task.CompletedTask;
            },
        });
        _magicLink.Use(async (context, next) =>
        {
            context.Connection.RemoteIpAddress = ClientAddress;
            if (!HttpMethods.IsPost(context.Request.Method))
            {
                await next(context);
                return;
            }

            try
            {
                await next(context);
            }
            catch (Exception exception)
            {
                _handled.Writer.TryWrite(exception);
                throw;
            }

            _handled.Writer.TryWrite(null);
        });
        _magicLink.MapMagicLinkEndpoints();
        await _magicLink.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_magicLink is not null)
        {
            await _magicLink.DisposeAsync();
        }

        await _database.DisposeAsync();
        FloorsStarted.Dispose();
    }

    /// <summary>Gets the source ready to hold up <see cref="SlowPerson"/> again.</summary>
    internal void HoldSlowLookUp() => _slowLookUp = NewSlowLookUp();

    private static TaskCompletionSource<SignInAccess> NewSlowLookUp() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A source that knows <see cref="KnownPerson"/>, holds up <see cref="SlowPerson"/> and fails for <see cref="FailingPerson"/>.</summary>
    private sealed class HeldSource(AnswerTimeHosts hosts) : ISignInSource
    {
        public async ValueTask<SignInAccess> LookUpAsync(string email, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref hosts._lookUps);
            return email switch
            {
                KnownPerson => SignInAccess.Allowed([]),
                SlowPerson => await hosts._slowLookUp.Task.WaitAsync(cancellationToken),
                FailingPerson => throw new InvalidOperationException("The source cannot answer."),
                OverrunPerson => Overran(hosts),
                _ => SignInAccess.Refused,
            };
        }
    }

    private static SignInAccess Overran(AnswerTimeHosts hosts)
    {
        Volatile.Write(ref hosts._overrunOnNextRead, 1);
        return SignInAccess.Allowed([]);
    }

    /// <summary>
    /// The fake clock, which tells the test when the sign-in page starts its wait, and moves on by
    /// <see cref="Overrun"/> plus the minimum answer time right after the first read that follows a lookup of
    /// <see cref="OverrunPerson"/>.
    /// </summary>
    private sealed class WatchedClock(AnswerTimeHosts hosts) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => hosts.Time.LocalTimeZone;

        public override long TimestampFrequency => hosts.Time.TimestampFrequency;

        public override DateTimeOffset GetUtcNow()
        {
            var now = hosts.Time.GetUtcNow();
            if (Interlocked.Exchange(ref hosts._overrunOnNextRead, 0) == 1)
            {
                hosts.Time.Advance(MinimumAnswerTime + Overrun);
            }

            return now;
        }

        public override long GetTimestamp()
        {
            Interlocked.Increment(ref hosts._timestampsRead);
            return hosts.Time.GetTimestamp();
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = hosts.Time.CreateTimer(callback, state, dueTime, period);
            if (dueTime == MinimumAnswerTime && period == Timeout.InfiniteTimeSpan)
            {
                hosts.FloorsStarted.Release();
            }

            return timer;
        }
    }
}
