using LSCore.Auth.Contracts;
using LSCore.Auth.UserPass.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Sample.AuthUserPass.Api.Controllers;

public class UsersController(ILSCoreAuthUserPassManager<string> authPasswordManager)
	: ControllerBase
{
	[HttpPost]
	[Route("/login")]
	public IActionResult Login([FromBody] LoginRequest request) =>
		Ok(authPasswordManager.Authenticate(request.Username, request.Password));

	/// <summary>
	/// Exchanges a refresh token for a new token pair. The presented refresh token is rotated,
	/// so calling this twice with the same token fails with 403.
	/// </summary>
	[HttpPost]
	[Route("/refresh")]
	public IActionResult Refresh([FromBody] RefreshRequest request) =>
		Ok(authPasswordManager.Refresh(request.RefreshToken));

	/// <summary>
	/// Revokes the refresh token of the authenticated user.
	/// </summary>
	[HttpPost]
	[LSCoreAuth]
	[Route("/logout")]
	public IActionResult Logout([FromServices] LSCoreAuthContextEntity<string> authContext)
	{
		authPasswordManager.RevokeRefreshToken(authContext.Identifier!);
		return Ok();
	}

	[HttpGet]
	[Route("/users")]
	public IActionResult Get() => Ok("Here is some data");

	[HttpGet]
	[LSCoreAuth]
	[Route("/users-auth")]
	public IActionResult GetAuth() => Ok("Here is some auth data");
}
