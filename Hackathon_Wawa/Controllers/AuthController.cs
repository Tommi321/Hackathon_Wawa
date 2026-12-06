using System.ComponentModel.DataAnnotations;
using Hackathon_Wawa.Api.Data;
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
    private readonly EmailConfirmationService _emailConfirmation;

    public AuthController(
        AuthService authService,
        TokenService tokenService, EmailConfirmationService emailConfirmation)
    {
        _authService = authService;
        _tokenService = tokenService;
        _emailConfirmation = emailConfirmation;
    }

    // Rejestracja użytkownika
    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(
        RegisterRequest request)
    {
        if (request.Username.Trim().Length < 3)
            return BadRequest(new { message = "Nazwa użytkownika musi mieć co najmniej 3 znaki." });

        try
        {
            var user = await _authService.RegisterAsync(request);

            var message = await _emailConfirmation.SendAsync(user);
            return StatusCode(201, _tokenService.CreateResponse(user, message));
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

    [Authorize("AccountSession")]
    [HttpPost("email/resend")]
    public async Task<IActionResult> ResendEmail([FromServices] AppDbContext db, [FromServices] ICurrentUserService currentUser)
    {
        var user = await db.Users.FindAsync(currentUser.UserId);
        if (user is null)
            return NotFound();
        if (user.EmailConfirmed)
            return Conflict(new { message = "Adres e-mail jest już potwierdzony." });

        return Ok(new { message = await _emailConfirmation.SendAsync(user) });
    }

    [Authorize("AccountSession")]
    [HttpPost("email/confirm")]
    public async Task<IActionResult> ConfirmEmail(EmailCodeRequest request, [FromServices] ICurrentUserService currentUser)
    {
        if (!await _emailConfirmation.ConfirmAsync(currentUser.UserId, request.Code))
            return BadRequest(new { message = "Kod jest nieprawidłowy, wykorzystany lub wygasł." });

        return NoContent();
    }

    public record EmailCodeRequest([Required, RegularExpression("^[0-9a-fA-F]{12}$",
        ErrorMessage = "Wpisz 12-znakowy kod z wiadomości.")] string Code);
}