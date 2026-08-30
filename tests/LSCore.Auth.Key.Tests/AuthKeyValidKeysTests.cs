using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.TestKit.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

/// <summary>
/// The backward-compatible <c>ValidKeys</c> path. Everything it touches is <c>[Obsolete]</c>, and
/// the warnings are suppressed narrowly because the obsolete surface is what is under test.
/// </summary>
public class AuthKeyValidKeysTests
{
#pragma warning disable CS0618 // ValidKeys is obsolete; the obsolete path is deliberately under test.
	private static LSCoreAuthKeyConfiguration WithValidKeys(
		bool authAll = true,
		bool breakOnFailedAuth = true,
		params string[] keys
	) =>
		new()
		{
			AuthAll = authAll,
			BreakOnFailedAuth = breakOnFailedAuth,
			ValidKeys = [.. keys],
		};
#pragma warning restore CS0618

	[Fact]
	public async Task Invoke_never_consults_the_provider_when_ValidKeys_is_set()
	{
		// ValidKeys wins outright -- a registered provider is dead code as long as it is non-null,
		// even for a key the provider would have accepted.
		var provider = new FakeAuthKeyProvider("provider-key");
		await using var pipeline = await AuthKeyTestPipeline
			.Build(WithValidKeys(keys: [AuthKeyTestPipeline.ValidKey]), provider)
			.StartAsync();

		var accepted = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);
		var rejected = await pipeline.Client.GetWithKey("provider-key");

		accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
		rejected.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Invoke_authenticates_a_key_listed_in_ValidKeys()
	{
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(WithValidKeys(keys: [AuthKeyTestPipeline.ValidKey]), handler: capture.Handle)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		capture.User!.Identity!.AuthenticationType.ShouldBe("ApiKey");
		capture.User.Claims.ShouldBeEmpty();
	}

	[Fact]
	public async Task Invoke_rejects_a_key_not_listed_in_ValidKeys()
	{
		await using var pipeline = await AuthKeyTestPipeline
			.Build(WithValidKeys(keys: [AuthKeyTestPipeline.ValidKey]))
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("wrong-key");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Invoke_matches_ValidKeys_case_sensitively()
	{
		// The default HashSet<string> comparer is ordinal, so casing is significant.
		await using var pipeline = await AuthKeyTestPipeline
			.Build(WithValidKeys(keys: [AuthKeyTestPipeline.ValidKey]))
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("VALID-KEY");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Invoke_rejects_every_key_when_ValidKeys_is_empty()
	{
		// An empty set is not the same as no set: it takes precedence and validates nothing.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(WithValidKeys(), provider)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Invoke_continues_unauthenticated_for_an_unlisted_key_when_BreakOnFailedAuth_is_false()
	{
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				WithValidKeys(breakOnFailedAuth: false, keys: [AuthKeyTestPipeline.ValidKey]),
				handler: capture.Handle
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("wrong-key");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		capture.User!.Identity!.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void AddLSCoreAuthKey_obsolete_overload_registers_the_dummy_provider_as_scoped()
	{
		var builder = WebApplication.CreateBuilder();
#pragma warning disable CS0612 // The obsolete configuration-only overload is under test.
		builder.AddLSCoreAuthKey(new LSCoreAuthKeyConfiguration());
#pragma warning restore CS0612

		var descriptor = builder.Services.Single(x =>
			x.ServiceType == typeof(ILSCoreAuthKeyProvider)
		);

		descriptor.Lifetime.ShouldBe(ServiceLifetime.Scoped);
		descriptor.ImplementationType!.Name.ShouldBe("DummyLSCoreAuthKeyProvider");
	}

	[Fact]
	public void DummyLSCoreAuthKeyProvider_rejects_every_key()
	{
		var builder = WebApplication.CreateBuilder();
#pragma warning disable CS0612 // The obsolete configuration-only overload is under test.
		builder.AddLSCoreAuthKey(new LSCoreAuthKeyConfiguration());
#pragma warning restore CS0612
		var dummyType = builder
			.Services.Single(x => x.ServiceType == typeof(ILSCoreAuthKeyProvider))
			.ImplementationType!;

		var dummy = (ILSCoreAuthKeyProvider)Activator.CreateInstance(dummyType)!;

		dummy.IsValidKey(AuthKeyTestPipeline.ValidKey).ShouldBeFalse();
		dummy.IsValidKey(string.Empty).ShouldBeFalse();
	}

	[Fact]
	public async Task AddLSCoreAuthKey_obsolete_overload_without_ValidKeys_locks_everything_out()
	{
		// Silent lockout: the overload registers only the dummy provider, so without ValidKeys
		// there is no key that can ever authenticate and nothing says so at startup.
		var configuration = AuthKeyTestPipeline.Configuration(authAll: true);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				configuration,
				configureBuilder: builder =>
				{
#pragma warning disable CS0612 // The obsolete configuration-only overload is under test.
					builder.AddLSCoreAuthKey(configuration);
#pragma warning restore CS0612
				}
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task AddLSCoreAuthKey_obsolete_overload_authenticates_through_ValidKeys()
	{
		var configuration = WithValidKeys(keys: [AuthKeyTestPipeline.ValidKey]);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				configuration,
				configureBuilder: builder =>
				{
#pragma warning disable CS0612 // The obsolete configuration-only overload is under test.
					builder.AddLSCoreAuthKey(configuration);
#pragma warning restore CS0612
				}
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}
}
