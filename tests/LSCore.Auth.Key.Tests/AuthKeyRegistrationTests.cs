using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

public class AuthKeyRegistrationTests
{
	[Fact]
	public void AddLSCoreAuthKey_registers_the_provider_as_scoped()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthKey<TrackedAuthKeyProvider>();

		var descriptor = builder.Services.Single(x =>
			x.ServiceType == typeof(ILSCoreAuthKeyProvider)
		);
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Scoped);
		descriptor.ImplementationType.ShouldBe(typeof(TrackedAuthKeyProvider));
	}

	[Fact]
	public void AddLSCoreAuthKey_without_a_configuration_registers_the_defaults_as_a_singleton()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthKey<TrackedAuthKeyProvider>();

		var descriptor = builder.Services.Single(x =>
			x.ServiceType == typeof(LSCoreAuthKeyConfiguration)
		);
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
		var configuration = (LSCoreAuthKeyConfiguration)descriptor.ImplementationInstance!;
		configuration.AuthAll.ShouldBeFalse();
		configuration.BreakOnFailedAuth.ShouldBeTrue();
#pragma warning disable CS0618 // Asserting the obsolete property defaults to null is the point.
		configuration.ValidKeys.ShouldBeNull();
#pragma warning restore CS0618
	}

	[Fact]
	public void AddLSCoreAuthKey_registers_the_supplied_configuration_instance_as_a_singleton()
	{
		var builder = WebApplication.CreateBuilder();
		var configuration = AuthKeyTestPipeline.Configuration(
			authAll: true,
			breakOnFailedAuth: false
		);

		builder.AddLSCoreAuthKey<TrackedAuthKeyProvider>(configuration);

		var descriptor = builder.Services.Single(x =>
			x.ServiceType == typeof(LSCoreAuthKeyConfiguration)
		);
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
		descriptor.ImplementationInstance.ShouldBeSameAs(configuration);
	}

	[Fact]
	public async Task AddLSCoreAuthKey_gives_every_request_its_own_provider_instance()
	{
		// The provider being scoped rather than singleton is what lets a consumer's implementation
		// depend on a DbContext, so it is worth pinning against a lifetime change.
		var tracker = new InstanceTracker();
		var configuration = AuthKeyTestPipeline.Configuration(authAll: true);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				configuration,
				configureBuilder: builder =>
				{
					builder.Services.AddSingleton(tracker);
					builder.AddLSCoreAuthKey<TrackedAuthKeyProvider>(configuration);
				}
			)
			.StartAsync();

		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);
		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		tracker.Instances.Count.ShouldBe(2);
		tracker.Instances.Distinct().Count().ShouldBe(2);
	}

	[Fact]
	public async Task AddLSCoreAuthKey_shares_one_configuration_instance_across_requests()
	{
		var configuration = AuthKeyTestPipeline.Configuration(authAll: true);
		var seen = new List<LSCoreAuthKeyConfiguration>();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				configuration,
				new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey),
				handler: context =>
				{
					seen.Add(
						context.RequestServices.GetRequiredService<LSCoreAuthKeyConfiguration>()
					);
					return Task.CompletedTask;
				}
			)
			.StartAsync();

		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);
		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		seen.ShouldAllBe(x => ReferenceEquals(x, configuration));
	}

	[Fact]
	public async Task UseLSCoreAuthKey_adds_exactly_one_middleware()
	{
		// One call, one pass over the provider. The twin below is what a second call would look
		// like, which is what makes this assertion mean anything.
		var provider = new FakeAuthKeyProvider();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false),
				provider
			)
			.StartAsync();

		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		provider.CallCount.ShouldBe(1);
	}

	[Fact]
	public async Task UseLSCoreAuthKey_called_twice_runs_the_middleware_twice()
	{
		var provider = new FakeAuthKeyProvider();
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddSingleton(
					AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false)
				);
				services.AddSingleton<ILSCoreAuthKeyProvider>(provider);
			})
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthKey())
			.MapGet(AuthKeyTestPipeline.Path)
			.UseEndpoints()
			.StartAsync();

		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		provider.CallCount.ShouldBe(2);
	}
}

/// <summary>Collects the provider instances DI created, so a lifetime can be asserted per request.</summary>
internal sealed class InstanceTracker
{
	public List<ILSCoreAuthKeyProvider> Instances { get; } = [];

	public void Register(ILSCoreAuthKeyProvider provider) => Instances.Add(provider);
}

internal sealed class TrackedAuthKeyProvider : ILSCoreAuthKeyProvider
{
	public TrackedAuthKeyProvider(InstanceTracker tracker) => tracker.Register(this);

	public bool IsValidKey(string key) => key == AuthKeyTestPipeline.ValidKey;
}
