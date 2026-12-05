using System;
using System.Text.Json.Serialization;

namespace Hackathon_Wawa.Shared.Dtos;

public record VoteRequest
{
    [JsonRequired]
    public required bool IsConfirmed { get; init; }
}