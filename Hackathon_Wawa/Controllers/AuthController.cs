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
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(
        RegisterRequest request)
    {
        try
        {
            var user = await _authService.RegisterAsync(request);

            return StatusCode(201, _tokenService.CreateResponse(user));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // Logowanie użytkownika
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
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

        return Ok(_tokenService.CreateResponse(user));
    }

    // Symulacja weryfikacji tożsamości
    [Authorize]
    [HttpPost("verify")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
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

        return Ok(_tokenService.CreateResponse(user,
            "Tożsamość została zweryfikowana (Mock)."));
    }
}
