using Hackathon_Wawa.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Interfaces;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public UsersController(
        AppDbContext context,
        ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMe()
    {
        var user = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                u => u.UserId == _currentUser.UserId);

        if (user == null)
        {
            return NotFound(new
            {
                message = "Nie znaleziono użytkownika."
            });
        }

        return Ok(new UserDto
        {
            UserId = user.UserId,
            Username = user.Username,
            Email = user.Email,
            IsVerified = user.HasVerifiedIdentity,
            TrustScore = user.TrustScore
        });
    }
}
