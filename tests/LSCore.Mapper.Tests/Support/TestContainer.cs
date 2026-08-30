using System.Collections.Concurrent;
using LSCore.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace LSCore.Mapper.Tests.Support;

/// <summary>
/// Builds a service provider and installs it as <see cref="Container.ServiceProvider"/>, which is
/// the only thing <c>ToMapped</c> resolves through. The provider is wrapped in a
/// <see cref="CountingServiceProvider"/> so tests can assert how often a mapper was looked up.
/// </summary>
internal static class TestContainer
{
	public static CountingServiceProvider Install(Action<IServiceCollection> configure)
	{
		var services = new ServiceCollection();
		configure(services);

		var counting = new CountingServiceProvider(services.BuildServiceProvider());
		Container.ServiceProvider = counting;
		return counting;
	}

	/// <summary>Installs a provider that resolves nothing, for the "mapper missing" paths.</summary>
	public static CountingServiceProvider InstallEmpty() => Install(_ => { });
}

/// <summary>
/// Counts <see cref="IServiceProvider.GetService"/> calls per requested type. Thread safe, because
/// the concurrency tests resolve through it from many threads at once.
/// </summary>
internal sealed class CountingServiceProvider(IServiceProvider inner) : IServiceProvider
{
	private readonly ConcurrentDictionary<Type, int> _requests = new();
	private int _totalRequests;

	public int TotalRequests => Volatile.Read(ref _totalRequests);

	public int RequestsFor<TService>() =>
		_requests.TryGetValue(typeof(TService), out var count) ? count : 0;

	public object? GetService(Type serviceType)
	{
		_requests.AddOrUpdate(serviceType, 1, (_, count) => count + 1);
		Interlocked.Increment(ref _totalRequests);
		return inner.GetService(serviceType);
	}
}
