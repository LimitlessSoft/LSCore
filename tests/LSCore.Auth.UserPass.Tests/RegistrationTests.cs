using LSCore.Auth.Contracts;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Auth.UserPass.Domain;
using LSCore.TestKit.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class RegistrationTests
{
	[Fact]
	public void AddLSCoreAuthUserPass_registers_the_auth_context_as_scoped() =>
		Descriptor<LSCoreAuthContextEntity<long>>().Lifetime.ShouldBe(ServiceLifetime.Scoped);

	[Fact]
	public void AddLSCoreAuthUserPass_registers_the_configuration_as_a_singleton()
	{
		var configuration = Fixtures.Configuration();
		var services = Register(configuration);

		var descriptor = services.Single(x =>
			x.ServiceType == typeof(LSCoreAuthUserPassConfiguration)
		);

		descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
		descriptor.ImplementationInstance.ShouldBeSameAs(configuration);
	}

	[Fact]
	public void AddLSCoreAuthUserPass_registers_the_manager_and_repository_as_scoped()
	{
		var manager = Descriptor<ILSCoreAuthUserPassManager<long>>();
		var repository = Descriptor<ILSCoreAuthUserPassIdentityEntityRepository<long>>();

		manager.Lifetime.ShouldBe(ServiceLifetime.Scoped);
		manager.ImplementationType.ShouldBe(typeof(LSCoreAuthUserPassManager<long>));
		repository.Lifetime.ShouldBe(ServiceLifetime.Scoped);
		repository.ImplementationType.ShouldBe(typeof(FakeUserPassRepository<long>));
	}

	[Fact]
	public void AddLSCoreAuthUserPass_registers_authentication_and_authorization()
	{
		var services = Register(Fixtures.Configuration());

		services.ShouldContain(x => x.ServiceType == typeof(IAuthenticationService));
		services.ShouldContain(x => x.ServiceType == typeof(IAuthorizationService));
	}

	[Fact]
	public void AddLSCoreAuthUserPass_registers_the_jwt_bearer_scheme()
	{
		var provider = Register(Fixtures.Configuration()).BuildServiceProvider();

		var options = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

		options.Schemes.ShouldContain(x => x.Name == JwtBearerDefaults.AuthenticationScheme);
	}

	/// <summary>
	/// The bearer handler is what actually enforces the token rules, so its parameters must be the
	/// ones on the configuration. A drift here -- a stale audience, a disabled lifetime check --
	/// would be invisible until a forged or expired token was accepted.
	/// </summary>
	[Fact]
	public void The_bearer_handler_validates_against_the_configured_values()
	{
		var configuration = Fixtures.Configuration(x => x.TokenSkew = TimeSpan.FromSeconds(42));

		var parameters = BearerOptions(configuration).TokenValidationParameters;

		parameters.ValidIssuer.ShouldBe(configuration.Issuer);
		parameters.ValidAudience.ShouldBe(configuration.Audience);
		parameters.ClockSkew.ShouldBe(TimeSpan.FromSeconds(42));
		parameters
			.IssuerSigningKey.ShouldBeOfType<SymmetricSecurityKey>()
			.Key.ShouldBe(System.Text.Encoding.UTF8.GetBytes(configuration.SecurityKey));
	}

	/// <summary>
	/// Every one of these off by default in <c>TokenValidationParameters</c> would mean a token
	/// from any issuer, for any audience, of any age is accepted.
	/// </summary>
	[Fact]
	public void The_bearer_handler_enables_every_validation()
	{
		var parameters = BearerOptions(Fixtures.Configuration()).TokenValidationParameters;

		parameters.ValidateIssuer.ShouldBeTrue();
		parameters.ValidateAudience.ShouldBeTrue();
		parameters.ValidateLifetime.ShouldBeTrue();
		parameters.ValidateIssuerSigningKey.ShouldBeTrue();
		parameters.RequireExpirationTime.ShouldBeTrue();
	}

	/// <summary>
	/// The refresh audience must never be accepted by the bearer handler, and the token-type event
	/// must be wired: those two together are what keep a refresh token from acting as one.
	/// </summary>
	[Fact]
	public void The_bearer_handler_rejects_the_refresh_audience_and_checks_the_token_type()
	{
		var configuration = Fixtures.Configuration();
		var options = BearerOptions(configuration);

		options.TokenValidationParameters.ValidAudience.ShouldNotBe(configuration.RefreshAudience);
		options.Events.ShouldNotBeNull().OnTokenValidated.ShouldNotBeNull();
	}

	[Fact]
	public void The_refresh_audience_is_derived_from_the_audience()
	{
		var configuration = Fixtures.Configuration(x => x.Audience = "my-api");

		configuration.RefreshAudience.ShouldBe("my-api:refresh");
	}

	[Fact]
	public void The_configuration_defaults_are_the_documented_ones()
	{
		var configuration = new LSCoreAuthUserPassConfiguration
		{
			SecurityKey = "an-obviously-fake-local-key-0123456789",
			Issuer = "issuer",
			Audience = "audience",
		};

		configuration.AccessTokenExpirationMinutes.ShouldBe(30);
		configuration.RefreshTokenExpirationDays.ShouldBe(7);
		configuration.TokenSkew.ShouldBe(TimeSpan.FromMinutes(5));
		configuration.PasswordHashWorkFactor.ShouldBe(12);
		configuration.AllowLegacyBCryptHashes.ShouldBeFalse();
		configuration.AuthAll.ShouldBeFalse();
		configuration.BreakOnFailedAuth.ShouldBeTrue();
	}

	private static JwtBearerOptions BearerOptions(LSCoreAuthUserPassConfiguration configuration) =>
		Register(configuration)
			.BuildServiceProvider()
			.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
			.Get(JwtBearerDefaults.AuthenticationScheme);

	private static ServiceDescriptor Descriptor<TService>() =>
		Register(Fixtures.Configuration()).Single(x => x.ServiceType == typeof(TService));

	private static IServiceCollection Register(LSCoreAuthUserPassConfiguration configuration)
	{
		var builder = WebApplication.CreateBuilder();
		builder.AddLSCoreAuthUserPass<
			long,
			LSCoreAuthUserPassManager<long>,
			FakeUserPassRepository<long>
		>(configuration);
		return builder.Services;
	}
}
