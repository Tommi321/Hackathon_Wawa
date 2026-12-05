using System;

namespace Hackathon_Wawa.Api.Interfaces;

public interface ICurrentUserService
{
    Guid UserId { get; }
    bool IsVerified { get; }
}