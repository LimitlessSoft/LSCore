using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using LSCore.Mapper.Tests.Support;
using LSCore.TestKit.GlobalState;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Mapper.Tests;

public class ToMappedListTests : GlobalStateTestBase
{
	private static Person[] People(params string[] names) =>
		[.. names.Select(name => new Person { Name = name })];

	[Fact]
	public void ToMappedList_maps_every_element_preserving_order()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);

		var result = People("Ada", "Grace", "Alan").ToMappedList<Person, PersonDto>();

		result.Select(x => x.Name).ShouldBe(["Ada", "Grace", "Alan"]);
	}

	[Fact]
	public void ToMappedList_with_a_single_element_returns_a_single_mapped_element()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);

		var result = People("Ada").ToMappedList<Person, PersonDto>();

		result.ShouldHaveSingleItem().Name.ShouldBe("Ada");
	}

	[Fact]
	public void ToMappedList_on_an_empty_source_never_resolves_the_mapper()
	{
		// Select is lazy and ToList over an empty sequence never runs the projection, so a
		// completely missing mapper is silent here. The registration bug only surfaces the first
		// time the collection is non-empty -- which in practice is in production, not in the test
		// that fed it an empty list.
		var provider = TestContainer.InstallEmpty();

		var result = Array.Empty<Person>().ToMappedList<Person, PersonDto>();

		result.ShouldBeEmpty();
		provider.TotalRequests.ShouldBe(0);
	}

	[Fact]
	public void ToMappedList_resolves_the_mapper_once_per_element()
	{
		// ToMappedList is Select(x => x.ToMapped<,>()), and ToMapped does a full GetService each
		// time, so the resolution count tracks the element count rather than the call count.
		var provider = TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);
		var people = People([.. Enumerable.Range(0, 100).Select(i => $"person-{i}")]);

		var result = people.ToMappedList<Person, PersonDto>();

		result.Count.ShouldBe(100);
		provider.RequestsFor<ILSCoreMapper<Person, PersonDto>>().ShouldBe(100);
	}

	[Fact]
	public void ToMappedList_passes_a_null_element_straight_through_to_the_mapper()
	{
		var mapper = new RecordingMapper();
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>>(mapper)
		);
		Person[] people = [new() { Name = "Ada" }, null!, new() { Name = "Alan" }];

		var result = people.ToMappedList<Person, PersonDto>();

		result.Select(x => x.Name).ShouldBe(["Ada", "<null source>", "Alan"]);
		mapper.Sources[1].ShouldBeNull();
	}

	[Fact]
	public void ToMappedList_propagates_an_exception_thrown_mid_enumeration()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);

		var exception = Should.Throw<InvalidOperationException>(() =>
			Faulty().ToMappedList<Person, PersonDto>()
		);

		exception.Message.ShouldBe("source exploded");
		return;

		static IEnumerable<Person> Faulty()
		{
			yield return new Person { Name = "Ada" };
			yield return new Person { Name = "Grace" };
			throw new InvalidOperationException("source exploded");
		}
	}

	[Fact]
	public void ToMappedList_enumerates_the_source_exactly_once()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);
		var source = new CountingEnumerable<Person>(People("Ada", "Grace", "Alan"));

		var result = source.ToMappedList<Person, PersonDto>();

		result.Count.ShouldBe(3);
		source.EnumerationCount.ShouldBe(1);
		source.ItemsYielded.ShouldBe(3);
	}

	[Fact]
	public void ToMappedList_does_not_re_run_a_lazily_generated_source()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);
		var produced = 0;

		var result = Lazy().ToMappedList<Person, PersonDto>();

		result.Count.ShouldBe(3);
		produced.ShouldBe(3);
		return;

		IEnumerable<Person> Lazy()
		{
			string[] names = ["Ada", "Grace", "Alan"];
			foreach (var name in names)
			{
				produced++;
				yield return new Person { Name = name };
			}
		}
	}

	[Fact]
	public void ToMappedList_maps_a_ten_thousand_element_source_correctly()
	{
		var provider = TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);
		var people = People([.. Enumerable.Range(0, 10_000).Select(i => $"person-{i}")]);

		var result = people.ToMappedList<Person, PersonDto>();

		result.Count.ShouldBe(10_000);
		result[0].Name.ShouldBe("person-0");
		result[9_999].Name.ShouldBe("person-9999");
		// The per-element resolution from the test above scales linearly with the source.
		provider.RequestsFor<ILSCoreMapper<Person, PersonDto>>().ShouldBe(10_000);
	}
}
