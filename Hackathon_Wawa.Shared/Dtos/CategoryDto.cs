using System;
using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record CategoryDto
{
    [Range(1, int.MaxValue)]
    public required int Id { get; init; }

    [Required, StringLength(50)]
    public required string Name { get; init; }

    [Required, StringLength(50)]
    public required string IconKey { get; init; }

    [Range(1, 1440)]
    public required int DefaultTtlMinutes { get; init; }
}