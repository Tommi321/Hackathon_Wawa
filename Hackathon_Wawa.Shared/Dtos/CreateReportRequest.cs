using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record CreateReportRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Wybierz poprawną kategorię.")]
    public required int CategoryId { get; init; }

    [Range(-90, 90, ErrorMessage = "Szerokość geograficzna musi być między -90 a 90.")]
    public required double Latitude { get; init; }

    [Range(-180, 180, ErrorMessage = "Długość geograficzna musi być między -180 a 180.")]
    public required double Longitude { get; init; }

    [StringLength(500, ErrorMessage = "Opis może mieć maksymalnie 500 znaków.")]
    public string? Description { get; init; }

    [Url(ErrorMessage = "Niepoprawny format adresu URL zdjęcia.")]
    public string? PhotoUrl { get; init; }
}