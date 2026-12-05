using System;
using System.Threading.Tasks;

namespace Hackathon_Wawa.Api.Interfaces;

public interface IIdentityVerificationService
{
    Task<(string ConversationId, string Url)> StartVerificationAsync(
        Guid userId);

    Task<bool> CheckVerificationAsync(
        Guid userId,
        string conversationId);
}