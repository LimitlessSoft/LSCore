using FluentValidation;
using LSCore.DependencyInjection;
using LSCore.Validation.Contracts;
using LSCore.Validation.Domain;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace LSCore.Validation.Tests;

/// <summary>
/// The base type consumers derive from, and how the DI scanner finds it.
/// </summary>
public class LSCoreValidatorBaseTests : ValidationTestBase
{
	[Fact]
	public void LSCoreValidatorBase_derives_from_AbstractValidator_and_implements_the_marker()
	{
		typeof(LSCoreValidatorBase<SimpleRequest>)
			.IsAssignableTo(typeof(AbstractValidator<SimpleRequest>))
			.ShouldBeTrue();
		typeof(LSCoreValidatorBase<SimpleRequest>)
			.IsAssignableTo(typeof(ILSCoreValidator<SimpleRequest>))
			.ShouldBeTrue();
	}

	[Fact]
	public void LSCoreValidatorBase_keeps_FluentValidation_behaviour()
	{
		var result = new SimpleRequestValidator().Validate(new SimpleRequest());

		result.IsValid.ShouldBeFalse();
		result.Errors.Count.ShouldBe(2);
	}

	[Fact]
	public void ILSCoreValidator_is_a_marker_interface_with_no_members()
	{
		// Nothing can be done with an ILSCoreValidator<T> reference, which is why Validate()
		// resolves the concrete base class instead.
		typeof(ILSCoreValidator<>).GetMembers().ShouldBeEmpty();
	}

	[Fact]
	public void Scanner_registers_the_base_class_and_not_the_marker_interface()
	{
		BuildScannedHost();

		var provider = Container.ServiceProvider.ShouldNotBeNull();

		provider
			.GetService(typeof(LSCoreValidatorBase<ScannedRequest>))
			.ShouldBeOfType<ScannedRequestValidator>();
		provider.GetService(typeof(ILSCoreValidator<ScannedRequest>)).ShouldBeNull();
	}

	[Fact]
	public void Scanner_registers_validators_as_singletons()
	{
		BuildScannedHost();

		var provider = Container.ServiceProvider!;

		provider
			.GetService(typeof(LSCoreValidatorBase<ScannedRequest>))
			.ShouldBeSameAs(provider.GetService(typeof(LSCoreValidatorBase<ScannedRequest>)));
	}

	[Fact]
	public void Scanner_walks_past_intermediate_base_types()
	{
		BuildScannedHost();

		// The registration key is the closed LSCoreValidatorBase<T>, however many abstract layers
		// sit between it and the concrete validator.
		Container
			.ServiceProvider!.GetService(typeof(LSCoreValidatorBase<IndirectlyScannedRequest>))
			.ShouldBeOfType<IndirectlyScannedRequestValidator>();

		Should.NotThrow(() => new IndirectlyScannedRequest { Value = "ok" }.Validate());
	}

	/// <summary>
	/// Runs the real scanner over this test assembly. <c>AddLSCoreDependencyInjection</c> picks up
	/// the calling assembly by default, which is what puts the validators above in scope.
	/// </summary>
	private static void BuildScannedHost()
	{
		var builder = Host.CreateApplicationBuilder();
		builder.AddLSCoreDependencyInjection(
			typeof(LSCoreValidatorBaseTests).Assembly.GetName().Name!
		);
		builder.Build().UseLSCoreDependencyInjection();
	}
}
