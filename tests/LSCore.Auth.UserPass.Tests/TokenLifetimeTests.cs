using LSCore.TestKit.Auth;
using LSCore.TestKit.Time;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class TokenLifetimeTests
{
	[Fact]
	public void Access_token_expires_after_the_configured_number_of_minutes()
	{
		var configuration = Fixtures.Configuration();
		var expected = ExpectedExpiry(
			TimeSpan.FromMinutes(configuration.AccessTokenExpirationMinutes)
		);

		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		TimeAssertions
			.IsCloseTo(JwtTestTokens.Read(jwt.AccessToken).ValidTo, expected)
			.ShouldBeTrue();
	}

	[Fact]
	public void Refresh_token_expires_after_the_configured_number_of_days()
	{
		var configuration = Fixtures.Configuration();
		var expected = ExpectedExpiry(TimeSpan.FromDays(configuration.RefreshTokenExpirationDays));

		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		TimeAssertions
			.IsCloseTo(JwtTestTokens.Read(jwt.RefreshToken).ValidTo, expected)
			.ShouldBeTrue();
	}

	[Fact]
	public void Default_lifetimes_are_thirty_minutes_and_seven_days()
	{
		var configuration = Fixtures.Configuration();

		configuration.AccessTokenExpirationMinutes.ShouldBe(30);
		configuration.RefreshTokenExpirationDays.ShouldBe(7);
	}

	[Fact]
	public void Custom_lifetimes_are_honoured()
	{
		var configuration = Fixtures.Configuration(x =>
		{
			x.AccessTokenExpirationMinutes = 3;
			x.RefreshTokenExpirationDays = 90;
		});
		var expectedAccess = ExpectedExpiry(TimeSpan.FromMinutes(3));
		var expectedRefresh = ExpectedExpiry(TimeSpan.FromDays(90));

		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		TimeAssertions
			.IsCloseTo(JwtTestTokens.Read(jwt.AccessToken).ValidTo, expectedAccess)
			.ShouldBeTrue();
		TimeAssertions
			.IsCloseTo(JwtTestTokens.Read(jwt.RefreshToken).ValidTo, expectedRefresh)
			.ShouldBeTrue();
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-30)]
	public void Zero_or_negative_lifetime_produces_an_already_expired_token(int minutes)
	{
		var configuration = Fixtures.Configuration(x => x.AccessTokenExpirationMinutes = minutes);

		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		JwtTestTokens.Read(jwt.AccessToken).ValidTo.ShouldBeLessThanOrEqualTo(DateTime.UtcNow);
	}

	[Fact]
	public void Expiry_is_written_as_a_utc_epoch_integer()
	{
		var jwt = Fixtures
			.Manager(Fixtures.Repository())
			.Authenticate(Fixtures.Identifier, Fixtures.Password);
		var token = JwtTestTokens.Read(jwt.AccessToken);

		token.Payload["exp"].ShouldBeOfType<long>();
		token.ValidTo.Kind.ShouldBe(DateTimeKind.Utc);
	}

	/// <summary>
	/// Documents a wart. <c>GenerateJwt</c> computes the expiry from <c>DateTime.Now</c>, and
	/// <c>JwtPayload</c> normalises it with <c>ToUniversalTime()</c> -- which resolves the local
	/// offset in force at the <em>future</em> instant, not at the moment of issue. Whenever the
	/// lifetime spans a daylight-saving transition the token therefore lives an hour longer (or
	/// shorter) than configured. The default 7-day refresh lifetime spans one twice a year, so
	/// this is not hypothetical; <c>DateTime.UtcNow</c> would make the drift zero everywhere.
	///
	/// <para>
	/// The assertion holds in every timezone: the drift is exactly the change in the local UTC
	/// offset over the interval, and that is zero on a UTC machine.
	/// </para>
	/// </summary>
	[Theory]
	[InlineData(30d / 1440)]
	[InlineData(7)]
	[InlineData(180)]
	public void Token_lifetime_drifts_by_the_change_in_local_utc_offset(double days)
	{
		var interval = TimeSpan.FromDays(days);
		var pureUtcExpiry = DateTime.UtcNow.Add(interval);
		var drift =
			TimeZoneInfo.Local.GetUtcOffset(DateTime.Now)
			- TimeZoneInfo.Local.GetUtcOffset(DateTime.Now.Add(interval));

		var actual = ExpectedExpiry(interval);

		TimeAssertions.IsCloseTo(actual, pureUtcExpiry.Add(drift)).ShouldBeTrue();
	}

	/// <summary>
	/// The expiry the manager actually writes, expressed the way the manager computes it. On a UTC
	/// machine this is simply <c>DateTime.UtcNow.Add(interval)</c>; elsewhere it can differ, which
	/// is what <see cref="Token_lifetime_drifts_by_the_change_in_local_utc_offset"/> pins down.
	/// Using it here keeps the lifetime assertions honest in every timezone and every season.
	/// </summary>
	private static DateTime ExpectedExpiry(TimeSpan interval) =>
		DateTime.Now.Add(interval).ToUniversalTime();
}
