using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.Domain;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace LSCore.Auth.UserPass.Tests;

/// <summary>
/// Shared setup for the userpass suite.
///
/// <para>
/// Everything hashes at <see cref="LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor"/>.
/// The production default of 12 costs roughly a quarter of a second per hash, which only
/// <c>PasswordHashingTests</c> has a reason to pay.
/// </para>
/// </summary>
internal static class Fixtures
{
	public const int FastWorkFactor = LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor;
	public const long Identifier = 42;
	public const string Password = "correct horse battery staple";

	/// <summary>An obviously fake second key, for the "signed by someone else" tests.</summary>
	public const string OtherSecurityKey = "lscore-tests-a-completely-different-key-0123456789";

	public static string Hash(string password = Password) =>
		LSCoreAuthUserPassHelpers.HashPassword(password, FastWorkFactor);

	public static LSCoreAuthUserPassConfiguration Configuration(
		Action<LSCoreAuthUserPassConfiguration>? customize = null
	) =>
		JwtTestTokens.Configuration(configuration =>
		{
			configuration.PasswordHashWorkFactor = FastWorkFactor;
			customize?.Invoke(configuration);
		});

	public static FakeUserPassRepository<long> Repository(
		string? storedHash = null,
		string? refreshToken = null
	) => new FakeUserPassRepository<long>().With(Identifier, storedHash ?? Hash(), refreshToken);

	public static LSCoreAuthUserPassManager<long> Manager(
		ILSCoreAuthUserPassIdentityEntityRepository<long> repository,
		LSCoreAuthUserPassConfiguration? configuration = null,
		ILogger<LSCoreAuthUserPassManager<long>>? logger = null
	) => new(repository, configuration ?? Configuration(), logger);

	public static ILogger<LSCoreAuthUserPassManager<long>> Logger(
		CapturingLoggerProvider provider
	) => new LoggerFactory([provider]).CreateLogger<LSCoreAuthUserPassManager<long>>();

	/// <summary>
	/// The claims LSCore itself puts on a token, so a test only has to state the one it varies.
	/// </summary>
	public static Claim[] Claims(
		string tokenType = LSCoreAuthTokenTypes.Access,
		string identifier = "42"
	) =>
		[
			new(JwtRegisteredClaimNames.Sub, identifier),
			new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new(LSCoreAuthClaims.Identifier, identifier),
			new(LSCoreAuthClaims.TokenType, tokenType),
		];

	/// <summary>
	/// A token carrying no <c>exp</c> at all. <see cref="JwtTestTokens.Create"/> always supplies
	/// one, and the point of this token is that it does not.
	/// </summary>
	public static string TokenWithoutExpiry(
		IEnumerable<Claim>? claims = null,
		string issuer = JwtTestTokens.DefaultIssuer,
		string audience = JwtTestTokens.DefaultAudience,
		string securityKey = JwtTestTokens.DefaultSecurityKey
	)
	{
		var credentials = new SigningCredentials(
			new SymmetricSecurityKey(Encoding.UTF8.GetBytes(securityKey)),
			SecurityAlgorithms.HmacSha256
		);
		var token = new JwtSecurityToken(
			issuer,
			audience,
			claims ?? Claims(),
			null,
			null,
			credentials
		);
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	/// <summary>
	/// A token signed with RS256 instead of HS256, for the algorithm-confusion test. The key is
	/// generated per call and never leaves the process.
	/// </summary>
	public static string Rs256Token(
		IEnumerable<Claim>? claims = null,
		string issuer = JwtTestTokens.DefaultIssuer,
		string audience = JwtTestTokens.DefaultAudience
	)
	{
		using var rsa = RSA.Create(2048);
		var credentials = new SigningCredentials(
			new RsaSecurityKey(rsa.ExportParameters(true)),
			SecurityAlgorithms.RsaSha256
		);
		var token = new JwtSecurityToken(
			issuer,
			audience,
			claims ?? Claims(),
			null,
			DateTime.UtcNow.AddMinutes(30),
			credentials
		);
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	/// <summary>Validates a token exactly the way the bearer handler would.</summary>
	public static ClaimsPrincipal ValidateAsAccessToken(
		string token,
		LSCoreAuthUserPassConfiguration configuration
	) =>
		new JwtSecurityTokenHandler().ValidateToken(
			token,
			LSCoreAuthUserPassTokenValidation.CreateAccessTokenParameters(configuration),
			out _
		);
}
