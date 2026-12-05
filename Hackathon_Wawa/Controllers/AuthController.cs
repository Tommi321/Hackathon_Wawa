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
    private readonly IIdentityVerificationService _verificationService;

    public AuthController(
        AuthService authService,
        TokenService tokenService,
        IIdentityVerificationService verificationService)
    {
        _authService = authService;
        _tokenService = tokenService;
        _verificationService = verificationService;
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

    // Rozpoczęcie weryfikacji Authologic
    [Authorize]
    [HttpPost("verify/start")]
    public async Task<IActionResult> StartVerification(
        [FromServices] ICurrentUserService currentUser,
        [FromServices] IWebHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        try
        {
            var result = await _verificationService
                .StartVerificationAsync(currentUser.UserId);

            return Ok(new
            {
                conversationId = result.ConversationId,
                url = result.Url
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode(502, new
            {
                message = "Błąd komunikacji z Authologic."
            });
        }
    }

    // Zakończenie weryfikacji Authologic
    [Authorize]
    [HttpPost("verify/complete")]
    public async Task<IActionResult> CompleteVerification(
        [FromQuery] string conversationId,
        [FromServices] ICurrentUserService currentUser,
        [FromServices] IWebHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(conversationId))
        {
            return BadRequest(new
            {
                message = "Brak identyfikatora konwersacji."
            });
        }

        try
        {
            var user = await _authService.VerifyIdentityAsync(
                currentUser.UserId,
                conversationId);

            if (user == null)
            {
                return BadRequest(new
                {
                    message = "Weryfikacja nie została potwierdzona."
                });
            }

            var token = _tokenService.GenerateToken(user);

            return Ok(new
            {
                message = "Weryfikacja testowa zakończona pomyślnie.",
                user.IsVerified,
                token
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode(502, new
            {
                message = "Błąd komunikacji z Authologic."
            });
        }
    }
}