using System.Security.Claims;
using Hackathon_Wawa.Api.Interfaces;

namespace Hackathon_Wawa.Api.Services;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(
        IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? User =>
        _httpContextAccessor.HttpContext?.User;

    public Guid UserId
    {
        get
        {
            var userId = User?.FindFirst("sub")?.Value;

            if (User?.Identity?.IsAuthenticated != true ||
                !Guid.TryParse(userId, out var id))
            {
                throw new UnauthorizedAccessException(
                    "Użytkownik nie jest uwierzytelniony.");
            }

            return id;
        }
    }

    public bool IsVerified =>
        User?.Identity?.IsAuthenticated == true &&
        User?.FindFirst("identity_verified")?.Value == "true";
}