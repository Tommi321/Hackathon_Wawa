namespace Hackathon_Wawa.Shared.Dtos;

public record MediaUploadResponse
{
    // Alias dla klientów DEV 1; wspólny kontrakt używa Url.
    public string PhotoUrl => Url;
    public string Url { get; init; } = string.Empty;
}