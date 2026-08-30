using System.Text.Json;
using LSCore.Common.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.Common.Tests;

public class LSCoreIdRequestJsonTests
{
	// The same options ASP.NET Core uses: camelCase out, case-insensitive in.
	private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(-1)]
	[InlineData(long.MinValue)]
	[InlineData(long.MaxValue)]
	public void Round_trips_through_JSON(long id)
	{
		var json = JsonSerializer.Serialize(new LSCoreIdRequest(id), Web);

		JsonSerializer.Deserialize<LSCoreIdRequest>(json, Web)!.Id.ShouldBe(id);
	}

	[Fact]
	public void Serializes_Id_as_a_camelCase_JSON_number() =>
		// A long is written unquoted, so a JavaScript client loses precision above 2^53 even
		// though the value round-trips perfectly between two .NET ends.
		JsonSerializer
			.Serialize(new LSCoreIdRequest(long.MaxValue), Web)
			.ShouldBe("""{"id":9223372036854775807}""");

	[Theory]
	[InlineData("""{"id":42}""")]
	[InlineData("""{"Id":42}""")]
	[InlineData("""{"ID":42}""")]
	public void Deserializes_from_any_casing(string json) =>
		JsonSerializer.Deserialize<LSCoreIdRequest>(json, Web)!.Id.ShouldBe(42);

	[Fact]
	public void Missing_id_deserializes_to_zero() =>
		// Nothing is required, so "absent" and "explicitly 0" are the same request. Any endpoint
		// taking an LSCoreIdRequest has to treat 0 as "not supplied" itself.
		JsonSerializer.Deserialize<LSCoreIdRequest>("{}", Web)!.Id.ShouldBe(0);

	[Fact]
	public void Explicit_null_id_is_rejected() =>
		// Id is a non-nullable long with no [JsonIgnore] or converter, so an explicit null is a
		// deserialization failure rather than a fall back to 0 -- unlike an omitted id.
		Should.Throw<JsonException>(() =>
			JsonSerializer.Deserialize<LSCoreIdRequest>("""{"id":null}""", Web)
		);
}
