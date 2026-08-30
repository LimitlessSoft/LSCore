using System.Security.Claims;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Auth.UserPass.Domain;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LSCore.IntegrationTests;

/// <summary>
/// The identities every hand-built pipeline in this suite authenticates against. A static store
/// so the type can be registered by DI, which is how <c>AddLSCoreAuthUserPass</c> and friends take
/// their repositories.
/// </summary>
public sealed class TestAuthRepository
	: ILSCoreAuthUserPassIdentityEntityRepository<string>,
		ILSCoreAuthRoleIdentityEntityRepository<string, TestRole>,
		ILSCoreAuthPermissionIdentityEntityRepository<string, TestPermission>
{
	private sealed class Entity
		: ILSCoreAuthUserPassEntity<string>,
			ILSCoreAuthRoleEntity<string, TestRole>,
			ILSCoreAuthPermissionEntity<string, TestPermission>
	{
		public required string Identifier { get; init; }
		public required string Password { get; set; }
		public string? RefreshToken { get; set; }
		public required TestRole Role { get; set; }
		public required ICollection<TestPermission> Permissions { get; set; }
	}

	// Work factor 4 rather than the default 12: these hashes are verified in tests, not in
	// production, and the default costs a quarter of a second per login.
	private static readonly Dictionary<string, Entity> Entities = new()
	{
		[AuthPipeline.Admin] = new Entity
		{
			Identifier = AuthPipeline.Admin,
			Password = LSCoreAuthUserPassHelpers.HashPassword(AuthPipeline.Password, 4),
			Role = TestRole.Admin,
			Permissions = [TestPermission.Read, TestPermission.Write],
		},
		[AuthPipeline.Reader] = new Entity
		{
			Identifier = AuthPipeline.Reader,
			Password = LSCoreAuthUserPassHelpers.HashPassword(AuthPipeline.Password, 4),
			Role = TestRole.User,
			Permissions = [TestPermission.Read],
		},
	};

	ILSCoreAuthUserPassEntity<string>? ILSCoreAuthUserPassIdentityEntityRepository<string>.GetOrDefault(
		string identifier
	) => Entities.GetValueOrDefault(identifier);

	public void SetRefreshToken(string entityIdentifier, string? refreshToken)
	{
		if (Entities.TryGetValue(entityIdentifier, out var entity))
			entity.RefreshToken = refreshToken;
	}

	ILSCoreAuthRoleEntity<string, TestRole>? ILSCoreAuthRoleIdentityEntityRepository<
		string,
		TestRole
	>.GetOrDefault(string identifier) => Entities.GetValueOrDefault(identifier);

	ILSCoreAuthPermissionEntity<
		string,
		TestPermission
	>? ILSCoreAuthPermissionIdentityEntityRepository<string, TestPermission>.GetOrDefault(
		string identifier
	) => Entities.GetValueOrDefault(identifier);
}

/// <summary>
/// Builds the LSCore auth stack on a <see cref="MiddlewarePipelineBuilder"/>. Registration and
/// pipeline order are kept separate on purpose: every test states its own middleware order, which
/// is what most of them are about.
/// </summary>
internal static class AuthPipeline
{
	public const string Admin = "admin-user";
	public const string Reader = "reader-user";
	public const string Password = "correct-horse";
	public const string ValidKey = "valid-key";

	/// <summary>Registers everything <c>UseLSCoreAuthUserPass</c> needs, tokens included.</summary>
	public static MiddlewarePipelineBuilder AddUserPass(
		this MiddlewarePipelineBuilder pipeline,
		Action<LSCoreAuthUserPassConfiguration>? customize = null
	) =>
		pipeline.ConfigureBuilder(builder =>
			builder.AddLSCoreAuthUserPass<
				string,
				LSCoreAuthUserPassManager<string>,
				TestAuthRepository
			>(JwtTestTokens.Configuration(customize))
		);

	/// <summary>
	/// Registers what <c>UseLSCoreAuthKey</c> needs. <paramref name="breakOnFailedAuth"/> is left
	/// off by default because the key middleware runs before authentication in the canonical
	/// order, so a bearer-only request reaches it with nothing to show.
	/// </summary>
	public static MiddlewarePipelineBuilder AddKey(
		this MiddlewarePipelineBuilder pipeline,
		bool breakOnFailedAuth = false,
		bool authAll = false,
		FakeAuthKeyProvider? provider = null
	) =>
		pipeline.ConfigureServices(services =>
		{
			services.AddSingleton(
				new LSCoreAuthKeyConfiguration
				{
					BreakOnFailedAuth = breakOnFailedAuth,
					AuthAll = authAll,
				}
			);
			services.AddSingleton<ILSCoreAuthKeyProvider>(
				provider ?? new FakeAuthKeyProvider(ValidKey)
			);
		});

	public static MiddlewarePipelineBuilder AddRole(this MiddlewarePipelineBuilder pipeline) =>
		pipeline.ConfigureBuilder(builder =>
			builder.AddLSCoreAuthRole<string, TestRole, TestAuthRepository>()
		);

	public static MiddlewarePipelineBuilder AddPermission(
		this MiddlewarePipelineBuilder pipeline
	) =>
		pipeline.ConfigureBuilder(builder =>
			builder.AddLSCoreAuthPermission<string, TestPermission, TestAuthRepository>()
		);

	/// <summary>A bearer token the JWT handler accepts, for <paramref name="identifier"/>.</summary>
	public static string AccessToken(string identifier = Admin) =>
		JwtTestTokens.Create([
			new Claim(LSCoreAuthClaims.Identifier, identifier),
			new Claim(LSCoreAuthClaims.TokenType, LSCoreAuthTokenTypes.Access),
		]);

	/// <summary>
	/// A token of the shape the refresh flow issues: the refresh token type, and the separate
	/// refresh audience.
	/// </summary>
	public static string RefreshToken(string identifier = Admin) =>
		JwtTestTokens.Create(
			[
				new Claim(LSCoreAuthClaims.Identifier, identifier),
				new Claim(LSCoreAuthClaims.TokenType, LSCoreAuthTokenTypes.Refresh),
			],
			audience: $"{JwtTestTokens.DefaultAudience}:refresh"
		);

	/// <summary>
	/// Writes what the request's <see cref="LSCoreAuthContextEntity{T}"/> holds, as
	/// <c>identifier/type</c>, with <c>-</c> for either half the middleware never filled in.
	/// </summary>
	public static Task WriteAuthContext(HttpContext context)
	{
		var authContext = context.RequestServices.GetRequiredService<
			LSCoreAuthContextEntity<string>
		>();

		return context.Response.WriteAsync(
			$"{authContext.Identifier ?? "-"}/{authContext.Type?.ToString() ?? "-"}"
		);
	}
}
