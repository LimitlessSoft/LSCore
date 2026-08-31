using LSCore.DependencyInjection;
using LSCore.Exceptions;
using LSCore.Validation.Domain;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace LSCore.Validation.Tests;

/// <summary>
/// How <c>Validate()</c> finds its validator, and what it throws when it cannot -- plus the
/// happy and unhappy validation paths.
/// </summary>
public class ValidateResolutionTests : ValidationTestBase
{
	[Fact]
	public void Validate_without_service_provider_throws_with_setup_guidance()
	{
		Container.ServiceProvider.ShouldBeNull();

		var exception = Should.Throw<InvalidOperationException>(() =>
			new SimpleRequest { Name = "ok", Age = 1 }.Validate()
		);

		// The message is the only thing telling a consumer what they forgot, so it is API.
		exception.Message.ShouldBe(
			"To be able to use Validate method, you must call IHost.UseLSCoreDependencyInjection() as first method after you build application."
		);
	}

	[Fact]
	public void Validate_without_registered_validator_names_the_missing_type()
	{
		RegisterNothing();

		var exception = Should.Throw<InvalidOperationException>(() =>
			new UnregisteredRequest().Validate()
		);

		exception.Message.ShouldContain(typeof(UnregisteredRequest).FullName!);
		exception.Message.ShouldContain("LSCoreValidatorBase<UnregisteredRequest>");
	}

	[Fact]
	public void Validate_with_valid_object_does_not_throw()
	{
		Register(new SimpleRequestValidator());

		Should.NotThrow(() => new SimpleRequest { Name = "Aleksa", Age = 34 }.Validate());
	}

	[Fact]
	public void Validate_with_invalid_object_throws_bad_request()
	{
		Register(new SimpleRequestValidator());

		Should.Throw<LSCoreBadRequestException>(() =>
			new SimpleRequest { Name = null, Age = 0 }.Validate()
		);
	}

	[Fact]
	public void Validate_message_is_a_json_array_of_failures()
	{
		Register(new SimpleRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new SimpleRequest { Name = null, Age = 0 }.Validate()
		);

		// JsonConvert.SerializeObject(validationResult.Errors) -- an array, not an object with an
		// "errors" property. Anything parsing the response body has to expect a bare array.
		var parsed = JToken.Parse(exception.Message);
		parsed.Type.ShouldBe(JTokenType.Array);
		parsed.Children().Count().ShouldBe(2);
	}

	[Fact]
	public void Validate_reports_every_failure_on_a_single_property()
	{
		Register(new MultiFailureRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new MultiFailureRequest { Name = "" }.Validate()
		);

		var failures = Deserialize(exception.Message);
		failures.Length.ShouldBe(3);
		failures.ShouldAllBe(x => x.PropertyName == nameof(MultiFailureRequest.Name));
	}

	[Fact]
	public void Validate_reports_failures_across_properties()
	{
		Register(new SimpleRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new SimpleRequest { Name = "", Age = -1 }.Validate()
		);

		Deserialize(exception.Message)
			.Select(x => x.PropertyName)
			.ShouldBe([nameof(SimpleRequest.Name), nameof(SimpleRequest.Age)], ignoreOrder: true);
	}

	[Fact]
	public void Validate_with_ruleless_validator_always_passes()
	{
		Register(new NoRulesRequestValidator());

		Should.NotThrow(() => new NoRulesRequest().Validate());
		Should.NotThrow(() => new NoRulesRequest { Anything = "whatever" }.Validate());
	}

	[Fact]
	public void Validate_carries_custom_message_verbatim()
	{
		Register(new CustomMessageRequestValidator());

		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			new CustomMessageRequest { Value = null }.Validate()
		);

		// Verbatim: no placeholder substitution, no escaping of the braces, no re-encoding of the
		// non-ASCII characters once the JSON string is read back.
		Deserialize(exception.Message)
			.Single()
			.ErrorMessage.ShouldBe(CustomMessageRequestValidator.Message);
	}

	[Fact]
	public void Validate_resolves_a_new_validator_after_the_provider_is_replaced()
	{
		Register(new SimpleRequestValidator());
		Should.Throw<LSCoreBadRequestException>(() => new SimpleRequest().Validate());

		// Container.ServiceProvider is a settable static: the last writer wins for the whole
		// process, and Validate() re-reads it on every call rather than caching.
		RegisterNothing();
		Should.Throw<InvalidOperationException>(() => new SimpleRequest().Validate());
	}

	private static SerializedFailure[] Deserialize(string message) =>
		JsonConvert.DeserializeObject<SerializedFailure[]>(message)!;

	private sealed record SerializedFailure(string PropertyName, string ErrorMessage);
}
