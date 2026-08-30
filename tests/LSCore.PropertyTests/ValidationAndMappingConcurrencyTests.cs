using System.Collections.Concurrent;
using FluentValidation;
using LSCore.DependencyInjection;
using LSCore.Exceptions;
using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using LSCore.TestKit.GlobalState;
using LSCore.Validation.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// <c>Validate()</c> and <c>ToMapped()</c> hammered together through the one static
/// <c>Container.ServiceProvider</c>.
///
/// <para>
/// The scanner registers validators and mappers as singletons, so one instance of each serves the
/// whole process; the extension methods reach them through a static provider. The module suites
/// each cover their own extension in isolation -- this one runs both at once against a container
/// they share, which is the arrangement a real request pipeline puts them in.
/// </para>
/// </summary>
public class ValidationAndMappingConcurrencyTests : GlobalStateTestBase
{
	private const int Callers = 500;

	[Fact]
	public void Validate_and_ToMapped_running_together_never_answer_for_the_wrong_caller()
	{
		using var host = BuildHost();
		var mapped = new ConcurrentBag<string>();
		var rejected = new ConcurrentBag<string>();

		Parallel.For(
			0,
			Callers,
			i =>
			{
				mapped.Add(
					new Source { Name = $"n{i}" }
						.ToMapped<Source, Destination>()
						.Name
				);

				// Odd callers send a request the validator rejects. The message names the caller,
				// so a validator that kept per-call state on itself would show up as one caller
				// being told about another's failure.
				var request = new Request { Name = i % 2 == 0 ? $"n{i}" : string.Empty };
				if (i % 2 == 0)
					request.Validate();
				else
					rejected.Add(
						Should.Throw<LSCoreBadRequestException>(() => request.Validate()).Message
					);
			}
		);

		mapped.Order().ShouldBe(Enumerable.Range(0, Callers).Select(i => $"n{i}").Order());
		rejected.Count.ShouldBe(Callers / 2);
		rejected.ShouldAllBe(x => x.Contains("Name is required"));
	}

	/// <summary>
	/// One validator instance and one mapper instance serve every caller. That is the whole safety
	/// story for both: nothing enforces that a validator or a mapper is stateless, so an instance
	/// field on either is shared by every concurrent request in the process.
	/// </summary>
	[Fact]
	public void One_validator_and_one_mapper_instance_serve_every_concurrent_caller()
	{
		using var host = BuildHost();
		var mapperInstances = new ConcurrentBag<Guid>();
		var validatorInstances = new ConcurrentBag<Guid>();

		Parallel.For(
			0,
			Callers,
			_ =>
			{
				mapperInstances.Add(
					new Source { Name = "n" }
						.ToMapped<Source, Destination>()
						.MapperInstanceId
				);
				validatorInstances.Add(
					Container
						.ServiceProvider!.GetRequiredService<LSCoreValidatorBase<Request>>()
						.ShouldBeOfType<RequestValidator>()
						.InstanceId
				);
			}
		);

		mapperInstances.Distinct().ShouldHaveSingleItem();
		validatorInstances.Distinct().ShouldHaveSingleItem();
	}

	/// <summary>
	/// Runs the real convention scanner over this assembly and publishes the provider through
	/// <see cref="Container"/>, exactly as an application's startup would.
	/// </summary>
	private static IHost BuildHost()
	{
		var builder = Host.CreateApplicationBuilder();
		builder.AddLSCoreDependencyInjection("LSCore.PropertyTests");

		var host = builder.Build();
		host.UseLSCoreDependencyInjection();
		return host;
	}

	public class Source
	{
		public string Name { get; set; } = string.Empty;
	}

	public class Destination
	{
		public string Name { get; set; } = string.Empty;
		public Guid MapperInstanceId { get; set; }
	}

	public class ConcurrencyMapper : ILSCoreMapper<Source, Destination>
	{
		private readonly Guid _instanceId = Guid.NewGuid();

		public Destination ToMapped(Source source) =>
			new() { Name = source.Name, MapperInstanceId = _instanceId };
	}

	public class Request
	{
		public string Name { get; set; } = string.Empty;
	}

	public class RequestValidator : LSCoreValidatorBase<Request>
	{
		public Guid InstanceId { get; } = Guid.NewGuid();

		public RequestValidator() =>
			RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required");
	}
}
