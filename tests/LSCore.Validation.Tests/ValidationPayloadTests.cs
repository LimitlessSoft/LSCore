using FluentValidation;
using LSCore.Exceptions;
using LSCore.Validation.Domain;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;
using static VerifyXunit.Verifier;

namespace LSCore.Validation.Tests;

/// <summary>
/// <c>Validate()</c> puts <c>JsonConvert.SerializeObject(validationResult.Errors)</c> into the
/// exception message, and the exception middleware writes that straight into the HTTP response
/// body. FluentValidation's <c>ValidationFailure</c> shape is therefore public API of this
/// library even though nothing here declares it -- so it gets snapshotted.
/// </summary>
public class ValidationPayloadTests : ValidationTestBase
{
	[Fact]
	public Task Validate_payload_shape_is_stable()
	{
		Register(new PayloadRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new PayloadRequest { Name = "ab" }.Validate()
		);

		// The regression guard for any future FluentValidation major bump: the serialised failure
		// is what consumers parse, and nothing in this repo would otherwise notice it changing.
		return Verify(exception.Message);
	}

	[Fact]
	public void Validate_payload_exposes_the_documented_failure_members()
	{
		Register(new PayloadRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new PayloadRequest { Name = "ab" }.Validate()
		);

		var failure = (JObject)JArray.Parse(exception.Message).Single();

		failure
			.Properties()
			.Select(x => x.Name)
			.ShouldBe(
				[
					"PropertyName",
					"ErrorMessage",
					"AttemptedValue",
					"CustomState",
					"Severity",
					"ErrorCode",
					"FormattedMessagePlaceholderValues",
				],
				ignoreOrder: true
			);
	}

	[Fact]
	public void Validate_payload_serialises_severity_as_an_integer()
	{
		Register(new SimpleRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new SimpleRequest().Validate()
		);

		// Newtonsoft has no StringEnumConverter configured here, so Severity.Error is 0, not
		// "Error". A client switching on the string would never match.
		var severity = JArray.Parse(exception.Message).Select(x => x["Severity"]!).ToArray();
		severity.ShouldAllBe(x => x.Type == JTokenType.Integer);
		severity.ShouldAllBe(x => (int)x == (int)Severity.Error);
	}

	[Fact]
	public void Validate_payload_echoes_the_rejected_secret_in_the_clear()
	{
		Register(new CredentialsRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new CredentialsRequest { Password = "hunter2" }.Validate()
		);

		// Documenting a wart, not endorsing it: AttemptedValue is serialised unconditionally, so a
		// validation rule on a secret field puts that secret into the HTTP response body -- and,
		// via any logging of the exception message, into the logs.
		var failure = (JObject)JArray.Parse(exception.Message).Single();
		failure["AttemptedValue"]!.Value<string>().ShouldBe("hunter2");
		failure["FormattedMessagePlaceholderValues"]!["PropertyValue"]!
			.Value<string>()
			.ShouldBe("hunter2");
	}

	[Fact]
	public void Validate_payload_throws_on_a_self_referencing_attempted_value()
	{
		Register(new CyclicRequestValidator());

		var node = new CyclicNode();
		node.Next = node;

		// Documenting a wart: AttemptedValue holds the rejected object graph, and Newtonsoft's
		// default ReferenceLoopHandling is Error. Validating an entity with a back-reference
		// therefore replaces the 400 with a 500 from inside the serialiser.
		Should.Throw<JsonSerializationException>(() =>
			new CyclicRequest { Node = node }.Validate()
		);
	}
}

public class PayloadRequest
{
	public string? Name { get; set; }
}

/// <summary>Populates every member of <c>ValidationFailure</c> so the snapshot covers them all.</summary>
public class PayloadRequestValidator : LSCoreValidatorBase<PayloadRequest>
{
	public PayloadRequestValidator() =>
		RuleFor(x => x.Name)
			.MinimumLength(5)
			.WithMessage("'{PropertyName}' must be at least {MinLength} characters.")
			.WithErrorCode("NAME_TOO_SHORT")
			.WithSeverity(Severity.Warning)
			.WithState(_ => new { Field = "name", Retryable = true });
}
