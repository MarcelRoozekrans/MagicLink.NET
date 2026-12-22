using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace MagicLink.Tests.SignIn;

/// <summary>
/// Wraps MagicLink.NET's token manager so a test can make another write land between a read and the write that follows
/// it: when a race is armed, the next update of a token entry first runs the race, which changes the same entry in a
/// scope of its own, so the update meets a real concurrency conflict.
/// </summary>
#pragma warning disable CA1852 // DispatchProxy.Create derives a type from the proxy class, so it must not be sealed.
internal class RacingTokenManager : DispatchProxy
#pragma warning restore CA1852
{
    // The race's own write goes through a manager like this one too; it must not start the next race.
    private static readonly AsyncLocal<bool> InRace = new();

    private IOpenIddictTokenManager _inner = null!;
    private SignInHosts _hosts = null!;

    /// <summary>Replaces the registered token manager with one that wraps it.</summary>
    public static void Register(IServiceCollection services, SignInHosts hosts)
    {
        var registered = services.Last(static service => service.ServiceType == typeof(IOpenIddictTokenManager));
        services.Remove(registered);
        services.Add(ServiceDescriptor.Describe(typeof(IOpenIddictTokenManager), provider =>
        {
            var inner = (IOpenIddictTokenManager)(registered.ImplementationFactory?.Invoke(provider)
                ?? registered.ImplementationInstance
                ?? ActivatorUtilities.CreateInstance(provider, registered.ImplementationType!));
            var proxy = Create<IOpenIddictTokenManager, RacingTokenManager>();
            var racing = (RacingTokenManager)(object)proxy;
            racing._inner = inner;
            racing._hosts = hosts;
            return proxy;
        }, registered.Lifetime));
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (string.Equals(targetMethod.Name, nameof(IOpenIddictTokenManager.UpdateAsync), StringComparison.Ordinal)
            && args is [{ } token, OpenIddictTokenDescriptor descriptor, CancellationToken cancellationToken])
        {
            Interlocked.Increment(ref _hosts.TokenUpdates);
            if (!InRace.Value && _hosts.TakeRace() is { } race)
            {
                return new ValueTask(RaceAsync(race, token, descriptor, cancellationToken));
            }
        }

        try
        {
            return targetMethod.Invoke(_inner, args);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    private async Task RaceAsync(Func<string, Task> race, object token, OpenIddictTokenDescriptor descriptor, CancellationToken cancellationToken)
    {
        var id = await _inner.GetIdAsync(token, cancellationToken) ?? throw new InvalidOperationException("A token entry has no id.");
        InRace.Value = true;
        try
        {
            await race(id);
        }
        finally
        {
            InRace.Value = false;
        }

        try
        {
            await _inner.UpdateAsync(token, descriptor, cancellationToken);
        }
        catch (OpenIddictExceptions.ConcurrencyException)
        {
            Interlocked.Increment(ref _hosts.RaceConflicts);
            throw;
        }
    }
}
