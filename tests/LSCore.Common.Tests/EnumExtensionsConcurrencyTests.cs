using System.Collections.Concurrent;
using System.ComponentModel;
using LSCore.Common.Extensions;
using Shouldly;
using Xunit;

namespace LSCore.Common.Tests;

public class EnumExtensionsConcurrencyTests
{
	private const int Calls = 8192;

	// Only this class touches these members, so the first parallel call really does hit the cold
	// lookup path rather than a value some earlier test already memoised.
	private enum Concurrent1
	{
		[Description("Alpha description")]
		Alpha,

		[Description("Beta description")]
		Beta,

		[Description("Gamma description")]
		Gamma,

		Undescribed,
	}

	private enum Concurrent2
	{
		[Description("Delta description")]
		Delta,
	}

	[Fact]
	public void GetDescriptionOrDefault_called_from_many_threads_never_crosses_wires()
	{
		// The lookup memoises into a process-wide static ConcurrentDictionary keyed by
		// (enum type, member name), so the first call for each member races with every other
		// thread asking for the same one. TryAdd makes the race benign -- the losers discard an
		// identical value -- but a key built from the wrong half of the pair would show up here.
		(Enum Value, string Expected)[] cases =
		[
			(Concurrent1.Alpha, "Alpha description"),
			(Concurrent1.Beta, "Beta description"),
			(Concurrent1.Gamma, "Gamma description"),
			(Concurrent1.Undescribed, nameof(Concurrent1.Undescribed)),
			(Concurrent2.Delta, "Delta description"),
		];

		var mismatches = new ConcurrentBag<string>();

		Parallel.For(
			0,
			Calls,
			i =>
			{
				var (value, expected) = cases[i % cases.Length];
				var actual = value.GetDescriptionOrDefault(DefaultValueType.Self);

				if (actual != expected)
					mismatches.Add($"{value.GetType().Name}.{value} -> {actual ?? "<null>"}");
			}
		);

		mismatches.ShouldBeEmpty();
	}

	[Fact]
	public void GetDescription_called_from_many_threads_returns_the_same_description()
	{
		var results = new ConcurrentBag<string>();

		Parallel.For(0, Calls, _ => results.Add(Concurrent2.Delta.GetDescription()));

		results.Count.ShouldBe(Calls);
		results.Distinct().ShouldHaveSingleItem().ShouldBe("Delta description");
	}

	[Fact]
	public void GetDescriptionOrDefault_repeated_calls_are_stable()
	{
		// Reflection runs once per (type, member) and the result is memoised for the life of the
		// process, so a hot loop pays GetField + GetCustomAttribute only on the first call. Two
		// gaps are worth knowing about: nothing evicts, and a miss is never cached, so an
		// undefined value or a flags combination reflects again on every single call.
		var first = Concurrent1.Alpha.GetDescriptionOrDefault(DefaultValueType.Null);
		var second = Concurrent1.Alpha.GetDescriptionOrDefault(DefaultValueType.Null);

		second.ShouldBe(first);
		second.ShouldBe("Alpha description");
	}

	[Fact]
	public void GetDescriptionOrDefault_repeated_calls_for_an_undefined_value_are_stable() =>
		Enumerable
			.Range(0, 100)
			.Select(_ => ((Concurrent1)999).GetDescriptionOrDefault(DefaultValueType.Self))
			.Distinct()
			.ShouldHaveSingleItem()
			.ShouldBe("999");
}
