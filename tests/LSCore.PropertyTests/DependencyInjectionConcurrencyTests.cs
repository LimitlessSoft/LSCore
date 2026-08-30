using System.Reflection;
using LSCore.DependencyInjection;
using LSCore.TestKit.GlobalState;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// What happens when two hosts in one process call <c>AddLSCoreDependencyInjection</c> at the same
/// time. <c>Constants.Configuration.AssembliesToBeScanned</c> is a plain <see cref="List{T}"/>
/// with no synchronisation, appended to by whatever thread calls the method.
///
/// <para>
/// A data race cannot be asserted: whether a concurrent burst loses an entry, tears the backing
/// array or gets away with it depends on the interleaving. So the concurrent test asserts the
/// envelope the race lives inside -- entries can be lost or left as holes, but never invented --
/// and the serial test next to it shows what the same calls produce when nothing races.
/// </para>
/// </summary>
public class DependencyInjectionConcurrencyTests : GlobalStateTestBase
{
	private const int Callers = 8;

	/// <summary>
	/// A project root name no assembly in the output directory starts with, so the scan reduces to
	/// the calling assembly. Every dll in the base directory still goes through
	/// <c>Assembly.LoadFrom</c>; the prefix only filters what survives.
	/// </summary>
	private const string NoMatchingRoot = "ZzzNoAssemblyStartsWithThisPrefix";

	[Fact]
	public void Serialised_calls_each_append_exactly_one_assembly()
	{
		for (var i = 0; i < Callers; i++)
			Scan();

		LSCoreGlobalState.AssembliesToBeScanned.Count.ShouldBe(Callers);
		LSCoreGlobalState.AssembliesToBeScanned.ShouldAllBe(x => x == Self);
	}

	[Fact]
	public async Task Concurrent_calls_all_append_to_the_one_static_list()
	{
		var failures = await RunConcurrentlyAsync();

		// The list is shared, so the only thing every caller can agree on afterwards is that it
		// holds their assembly and nothing else. A lost update drops an entry; a torn resize
		// leaves a null hole. Both have been observed; neither is guaranteed on a given run.
		var scanned = LSCoreGlobalState.AssembliesToBeScanned;
		scanned.Count.ShouldBeLessThanOrEqualTo(Callers);
		scanned.ShouldAllBe(x => x == null || x == Self);

		// Whatever did go wrong went wrong inside the unsynchronised list -- a torn Add, or an
		// enumeration of the list while another caller was appending to it. Loading the
		// assemblies is thread-safe, so a failure from there would be a different defect wearing
		// this one's clothes and is not swallowed by the envelope above.
		foreach (var failure in failures)
		{
			failure.ShouldNotBeOfType<FileNotFoundException>();
			failure.ShouldNotBeOfType<BadImageFormatException>();
		}
	}

	/// <summary>
	/// The list is never cleared, so the assemblies one host queued are still queued when the next
	/// host scans -- concurrently or not. A second host in the same process registers services for
	/// assemblies it never asked about.
	/// </summary>
	[Fact]
	public async Task A_hosts_assemblies_stay_queued_for_every_host_that_starts_after_it()
	{
		await RunConcurrentlyAsync();
		var afterTheBurst = LSCoreGlobalState.AssembliesToBeScanned.Count;

		Scan();

		LSCoreGlobalState.AssembliesToBeScanned.Count.ShouldBe(afterTheBurst + 1);
	}

	private static async Task<List<Exception>> RunConcurrentlyAsync()
	{
		using var start = new Barrier(Callers);
		var failures = new List<Exception>();
		var guard = new Lock();

		await Task.WhenAll(
			Enumerable
				.Range(0, Callers)
				.Select(_ =>
					Task.Run(() =>
					{
						start.SignalAndWait();
						try
						{
							Scan();
						}
						catch (Exception exception)
						{
							lock (guard)
								failures.Add(exception);
						}
					})
				)
		);

		return failures;
	}

	private static void Scan() =>
		Host.CreateEmptyApplicationBuilder(null).AddLSCoreDependencyInjection(NoMatchingRoot);

	private static Assembly Self => typeof(DependencyInjectionConcurrencyTests).Assembly;
}
