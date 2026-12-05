using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Hackathon_Wawa.Api.Services;
using Hackathon_Wawa.Api.Interfaces;
using Hackathon_Wawa.Shared.Dtos;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly TokenService _tokenService;

    public AuthController(
        AuthService authService,
        TokenService tokenService)
    {
        _authService = authService;
        _tokenService = tokenService;
    }

    // Rejestracja użytkownika
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        RegisterRequest request)
    {
        try
        {
            var user = await _authService.RegisterAsync(request);

            return StatusCode(201, new
            {
                user.UserId,
                user.Username,
                user.Email,
                user.IsVerified
            });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // Logowanie użytkownika
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        LoginRequest request)
    {
        var user = await _authService.LoginAsync(request);

        if (user == null)
        {
            return Unauthorized(new
            {
                message = "Nieprawidłowy email lub hasło."
            });
        }

        var token = _tokenService.GenerateToken(user);

        return Ok(new
        {
            token,
            user.UserId,
            user.Username,
            user.IsVerified,
            user.TrustScore
        });
    }

    // Symulacja weryfikacji tożsamości
    [Authorize]
    [HttpPost("verify")]
    public async Task<IActionResult> VerifyIdentity(
        [FromServices] ICurrentUserService currentUser,
        [FromServices] IWebHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        var user = await _authService
            .VerifyIdentityAsync(currentUser.UserId);

        if (user == null)
        {
            return NotFound();
        }

        var token = _tokenService.GenerateToken(user);

        return Ok(new
        {
            message = "Tożsamość została zweryfikowana (Mock).",
            user.IsVerified,
            token
        });
    }
}