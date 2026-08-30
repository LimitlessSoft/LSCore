using LSCore.Exceptions;
using LSCore.Validation.Domain;
using Shouldly;
using Xunit;

namespace LSCore.Validation.Tests;

/// <summary>
/// <c>Validate&lt;T&gt;(this T sender)</c> infers T from the <b>static</b> type of the expression
/// and looks up <c>LSCoreValidatorBase&lt;T&gt;</c>. The runtime type of the object is never
/// consulted, which is the single sharpest edge in this module: the call compiles, runs and
/// reports success while validating nothing.
/// </summary>
public class GenericInferenceTests : ValidationTestBase
{
	[Fact]
	public void Validate_on_a_derived_typed_variable_resolves_the_derived_validator()
	{
		Register(new DerivedRequestValidator());

		var request = new DerivedRequest { Value = null };

		Should
			.Throw<LSCoreBadRequestException>(() => request.Validate())
			.Message.ShouldContain("derived validator ran");
	}

	[Fact]
	public void Validate_on_a_base_typed_variable_never_runs_the_derived_validator()
	{
		Register(new BaseRequestValidator(), new DerivedRequestValidator());

		BaseRequest request = new DerivedRequest { Value = null };

		// Silent under-validation. The object *is* a DerivedRequest and DerivedRequestValidator
		// would have rejected it, but T is inferred as BaseRequest, so the rule-less
		// BaseRequestValidator is what runs and the call succeeds.
		Should.NotThrow(() => request.Validate());
	}

	[Fact]
	public void Validate_on_a_base_typed_variable_throws_when_only_the_derived_validator_exists()
	{
		Register(new DerivedRequestValidator());

		BaseRequest request = new DerivedRequest { Value = "fine" };

		// Same trap, louder failure mode: the lookup asks for LSCoreValidatorBase<BaseRequest>,
		// which nobody registered, even though a validator for the actual runtime type exists.
		Should
			.Throw<InvalidOperationException>(() => request.Validate())
			.Message.ShouldContain(typeof(BaseRequest).FullName!);
	}

	[Fact]
	public void Validate_on_an_object_typed_variable_looks_up_a_validator_for_object()
	{
		Register(new DerivedRequestValidator());

		object request = new DerivedRequest { Value = null };

		Should
			.Throw<InvalidOperationException>(() => request.Validate())
			.Message.ShouldContain(typeof(object).FullName!);
	}

	[Fact]
	public void Validate_on_an_interface_typed_variable_resolves_the_interface_validator()
	{
		Register(new ShapedRequestValidator());

		IShapedRequest request = new ShapedRequest { Value = null };

		// The `where T : class` constraint is satisfied by interfaces, so a validator can be
		// written against the interface -- and only an interface-typed call site will find it.
		Should
			.Throw<LSCoreBadRequestException>(() => request.Validate())
			.Message.ShouldContain("interface validator ran");
	}

	[Fact]
	public void Validate_on_a_concrete_variable_does_not_find_the_interface_validator()
	{
		Register(new ShapedRequestValidator());

		var request = new ShapedRequest { Value = null };

		Should
			.Throw<InvalidOperationException>(() => request.Validate())
			.Message.ShouldContain(typeof(ShapedRequest).FullName!);
	}

	[Fact]
	public void Validate_with_an_explicit_type_argument_resolves_that_validator()
	{
		Register(new BaseRequestValidator(), new DerivedRequestValidator());

		BaseRequest request = new DerivedRequest { Value = null };

		// The fix for the trap above: name the type argument (or cast) at the call site.
		Should
			.Throw<LSCoreBadRequestException>(() => ((DerivedRequest)request).Validate())
			.Message.ShouldContain("derived validator ran");

		var derived = new DerivedRequest { Value = null };
		Should
			.Throw<LSCoreBadRequestException>(() => derived.Validate<DerivedRequest>())
			.Message.ShouldContain("derived validator ran");
	}
}
