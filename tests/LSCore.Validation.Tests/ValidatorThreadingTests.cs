using System.Collections.Concurrent;
using LSCore.DependencyInjection;
using LSCore.Exceptions;
using LSCore.Validation.Domain;
using Shouldly;
using Xunit;

namespace LSCore.Validation.Tests;

/// <summary>
/// The scanner registers validators as singletons, so one <c>AbstractValidator</c> instance
/// serves every concurrent request. <c>validationResult</c> is a local, but that is only obvious
/// from reading the source -- these tests pin it.
/// </summary>
public class ValidatorThreadingTests : ValidationTestBase
{
	private const int Iterations = 400;

	[Fact]
	public void Validate_from_many_threads_on_one_singleton_validator_does_not_throw_unexpectedly()
	{
		Register(new NoRulesRequestValidator());

		var failures = new ConcurrentBag<Exception>();

		Parallel.For(
			0,
			Iterations,
			new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount * 4 },
			_ =>
			{
				try
				{
					new NoRulesRequest { Anything = Guid.NewGuid().ToString() }.Validate();
				}
				catch (Exception exception)
				{
					failures.Add(exception);
				}
			}
		);

		failures.ShouldBeEmpty();
	}

	[Fact]
	public void Validate_from_many_threads_keeps_results_per_call()
	{
		Register(new ConcurrentRequestValidator());

		var results = new ConcurrentDictionary<int, string?>();

		Parallel.For(
			0,
			Iterations,
			new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount * 4 },
			i =>
			{
				try
				{
					new ConcurrentRequest { Value = i }.Validate();
					results[i] = null;
				}
				catch (LSCoreBadRequestException exception)
				{
					results[i] = exception.Message;
				}
			}
		);

		results.Count.ShouldBe(Iterations);

		// Cross-talk between concurrent calls would show up here as an even value carrying a
		// failure, or an odd value carrying someone else's number.
		for (var i = 0; i < Iterations; i++)
			if (i % 2 == 0)
				results[i].ShouldBeNull();
			else
				results[i].ShouldNotBeNull().ShouldContain($"{i} is odd");
	}

	[Fact]
	public void Validate_resolves_the_same_singleton_instance_on_every_call()
	{
		var validator = new ConcurrentRequestValidator();
		Register(validator);

		var resolved = new ConcurrentBag<object?>();

		Parallel.For(
			0,
			Iterations,
			_ =>
				resolved.Add(
					Container.ServiceProvider!.GetService(
						typeof(LSCoreValidatorBase<ConcurrentRequest>)
					)
				)
		);

		resolved.ShouldAllBe(x => ReferenceEquals(x, validator));
	}
}
