using LSCore.ApiClient.Rest.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.ApiClient.Rest.Tests;

public class DependencyInjectionRegistrationTests
{
	private static WebApplicationBuilder NewBuilder() => WebApplication.CreateBuilder();

	private static LSCoreApiClientRestConfiguration<TClient> ConfigurationFor<TClient>(
		string baseUrl
	)
		where TClient : LSCoreApiClient => new() { BaseUrl = baseUrl };

	[Fact]
	public void AddLSCoreApiClientRest_resolves_a_client_taking_the_configuration_interface()
	{
		var builder = NewBuilder();
		builder.AddLSCoreApiClientRest(
			ConfigurationFor<InterfaceConfigurationClient>("https://interface.test/")
		);

		using var provider = builder.Services.BuildServiceProvider();

		var client = provider.GetRequiredService<InterfaceConfigurationClient>();

		client.HttpClient.BaseAddress.ShouldBe(new Uri("https://interface.test/"));
	}

	[Fact]
	public void AddLSCoreApiClientRest_resolves_a_client_taking_the_closed_generic_configuration()
	{
		var builder = NewBuilder();
		builder.AddLSCoreApiClientRest(
			ConfigurationFor<ClosedGenericConfigurationClient>("https://closed.test/")
		);

		using var provider = builder.Services.BuildServiceProvider();

		var client = provider.GetRequiredService<ClosedGenericConfigurationClient>();

		client.HttpClient.BaseAddress.ShouldBe(new Uri("https://closed.test/"));
	}

	[Fact]
	public void AddLSCoreApiClientRest_resolves_the_rest_of_the_constructor_from_the_container()
	{
		var collaborator = Substitute.For<IClientCollaborator>();
		collaborator.Name.Returns("collaborator");

		var builder = NewBuilder();
		builder.Services.AddSingleton(collaborator);
		builder.AddLSCoreApiClientRest(
			ConfigurationFor<CollaboratorTakingClient>("https://collaborator.test/")
		);

		using var provider = builder.Services.BuildServiceProvider();

		provider
			.GetRequiredService<CollaboratorTakingClient>()
			.Collaborator.Name.ShouldBe("collaborator");
	}

	[Fact]
	public void AddLSCoreApiClientRest_registers_the_client_as_transient()
	{
		var builder = NewBuilder();
		builder.AddLSCoreApiClientRest(
			ConfigurationFor<InterfaceConfigurationClient>("https://interface.test/")
		);

		using var provider = builder.Services.BuildServiceProvider();

		var first = provider.GetRequiredService<InterfaceConfigurationClient>();
		var second = provider.GetRequiredService<InterfaceConfigurationClient>();

		second.ShouldNotBeSameAs(first);
	}

	[Fact]
	public void AddLSCoreApiClientRest_registers_the_configuration_as_a_singleton()
	{
		var configuration = ConfigurationFor<InterfaceConfigurationClient>(
			"https://interface.test/"
		);

		var builder = NewBuilder();
		builder.AddLSCoreApiClientRest(configuration);

		using var provider = builder.Services.BuildServiceProvider();

		var first = provider.GetRequiredService<
			LSCoreApiClientRestConfiguration<InterfaceConfigurationClient>
		>();
		var second = provider.GetRequiredService<
			LSCoreApiClientRestConfiguration<InterfaceConfigurationClient>
		>();

		first.ShouldBeSameAs(configuration);
		second.ShouldBeSameAs(configuration);
	}

	[Fact]
	public void AddLSCoreApiClientRest_keeps_the_configurations_of_two_clients_separate()
	{
		var builder = NewBuilder();
		builder.AddLSCoreApiClientRest(
			ConfigurationFor<InterfaceConfigurationClient>("https://first.test/")
		);
		builder.AddLSCoreApiClientRest(ConfigurationFor<SecondaryClient>("https://second.test/"));

		using var provider = builder.Services.BuildServiceProvider();

		provider
			.GetRequiredService<InterfaceConfigurationClient>()
			.HttpClient.BaseAddress.ShouldBe(new Uri("https://first.test/"));
		provider
			.GetRequiredService<SecondaryClient>()
			.HttpClient.BaseAddress.ShouldBe(new Uri("https://second.test/"));
	}

	[Fact]
	public void AddLSCoreApiClientRest_does_not_register_the_configuration_interface()
	{
		// The configuration is handed to ActivatorUtilities rather than registered as
		// ILSCoreApiClientRestConfiguration, which is what keeps two clients from sharing one
		// configuration. The interface therefore stays unresolvable on its own.
		var builder = NewBuilder();
		builder.AddLSCoreApiClientRest(
			ConfigurationFor<InterfaceConfigurationClient>("https://interface.test/")
		);

		using var provider = builder.Services.BuildServiceProvider();

		provider.GetService<ILSCoreApiClientRestConfiguration>().ShouldBeNull();
	}

	[Fact]
	public void AddLSCoreApiClientRest_with_a_null_configuration_throws_ArgumentNullException()
	{
		var builder = NewBuilder();

		var exception = Should.Throw<ArgumentNullException>(() =>
			builder.AddLSCoreApiClientRest<InterfaceConfigurationClient>(null!)
		);

		exception.ParamName.ShouldBe("configuration");
	}

	[Fact]
	public void AddLSCoreApiClientRest_with_a_null_configuration_registers_nothing()
	{
		var builder = NewBuilder();
		var registrationCount = builder.Services.Count;

		Should.Throw<ArgumentNullException>(() =>
			builder.AddLSCoreApiClientRest<InterfaceConfigurationClient>(null!)
		);

		builder.Services.Count.ShouldBe(registrationCount);
	}
}
