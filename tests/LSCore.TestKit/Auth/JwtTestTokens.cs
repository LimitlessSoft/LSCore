using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using LSCore.Auth.UserPass.Contracts;
using Microsoft.IdentityModel.Tokens;

namespace LSCore.TestKit.Auth;

/// <summary>
/// Mints JWTs with arbitrary claims, issuer, audience, algorithm and expiry, so the auth tests can
/// present tokens LSCore itself would never issue -- a wrong audience, a missing token-type claim,
/// an <c>alg: none</c> header, a token signed with someone else's key.
/// </summary>
public static class JwtTestTokens
{
	/// <summary>
	/// A signing key long enough for HS256. Anything shorter is rejected with <c>IDX10653</c>,
	/// which is itself worth a test.
	/// </summary>
	public const string DefaultSecurityKey =
		"lscore-test-signing-key-of-sufficient-length-0123456789";

	public const string DefaultIssuer = "lscore-tests";
	public const string DefaultAudience = "lscore-tests-audience";

	/// <summary>A configuration wired to the constants above, with everything else left at its default.</summary>
	public static LSCoreAuthUserPassConfiguration Configuration(
		Action<LSCoreAuthUserPassConfiguration>? customize = null
	)
	{
		var configuration = new LSCoreAuthUserPassConfiguration
		{
			SecurityKey = DefaultSecurityKey,
			Issuer = DefaultIssuer,
			Audience = DefaultAudience,
		};
		customize?.Invoke(configuration);
		return configuration;
	}

	/// <summary>
	/// Writes a token with exactly the claims given. Everything has a default, so a test only
	/// states the one thing it is varying.
	/// </summary>
	public static string Create(
		IEnumerable<Claim>? claims = null,
		string? issuer = DefaultIssuer,
		string? audience = DefaultAudience,
		string securityKey = DefaultSecurityKey,
		DateTime? expires = null,
		string algorithm = SecurityAlgorithms.HmacSha256,
		DateTime? notBefore = null
	)
	{
		var credentials = new SigningCredentials(
			new SymmetricSecurityKey(Encoding.UTF8.GetBytes(securityKey)),
			algorithm
		);

		var token = new JwtSecurityToken(
			issuer,
			audience,
			claims ?? [],
			notBefore,
			expires ?? DateTime.UtcNow.AddMinutes(30),
			credentials
		);

		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	/// <summary>An unsigned token, for the algorithm-confusion test.</summary>
	public static string CreateUnsigned(
		IEnumerable<Claim>? claims = null,
		string? issuer = DefaultIssuer,
		string? audience = DefaultAudience,
		DateTime? expires = null
	)
	{
		var token = new JwtSecurityToken(
			issuer,
			audience,
			claims ?? [],
			null,
			expires ?? DateTime.UtcNow.AddMinutes(30)
		);
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	/// <summary>Reads a token without validating it, to assert what claims it carries.</summary>
	public static JwtSecurityToken Read(string token) =>
		new JwtSecurityTokenHandler().ReadJwtToken(token);

	/// <summary>Flips one character of the payload, leaving the signature stale.</summary>
	public static string Tamper(string token)
	{
		var parts = token.Split('.');
		var payload = parts[1];
		var index = payload.Length / 2;
		var replacement = payload[index] == 'A' ? 'B' : 'A';
		parts[1] = payload[..index] + replacement + payload[(index + 1)..];
		return string.Join('.', parts);
	}
}
