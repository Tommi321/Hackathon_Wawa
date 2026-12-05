using System;
using System.Threading.Tasks;

namespace Hackathon_Wawa.Api.Interfaces;

public interface IReputationService
{
    Task AddScoreAsync(Guid userId, int delta);
}