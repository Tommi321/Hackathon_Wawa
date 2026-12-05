using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hackathon_Wawa.Api.Interfaces;

namespace Hackathon_Wawa.Api.Services;

public class IdentityVerificationService
    : IIdentityVerificationService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    private const string MediaType =
        "application/vnd.authologic.v1.1+json";

    public IdentityVerificationService(
        HttpClient httpClient,
        IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;

        var username = configuration["Authologic:Username"]
            ?? throw new InvalidOperationException(
                "Brak loginu Authologic.");

        var apiKey = configuration["Authologic:ApiKey"]
            ?? throw new InvalidOperationException(
                "Brak klucza API Authologic.");

        var baseUrl = configuration["Authologic:BaseUrl"]
            ?? "https://sandbox.authologic.com";

        _httpClient.BaseAddress = new Uri(baseUrl);

        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{username}:{apiKey}"));

        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Basic", credentials);

        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue(MediaType));
    }

    // Rozpoczęcie weryfikacji
    public async Task<(string ConversationId, string Url)>
        StartVerificationAsync(Guid userId)
    {
        var request = new
        {
            userKey = userId.ToString(),

            strategy = _configuration["Authologic:Strategy"],

            returnUrl = _configuration["Authologic:ReturnUrl"],

            query = new
            {
                identity = new
                {
                    requireOneOf = new[]
                    {
                        new[]
                        {
                            "PERSON_NAME_FIRSTNAME",
                            "PERSON_NAME_LASTNAME"
                        }
                    }
                }
            }
        };

        using var content = new StringContent(
            JsonSerializer.Serialize(request),
            Encoding.UTF8,
            MediaType);

        using var response = await _httpClient.PostAsync(
            "/api/conversations", content);

        response.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        var conversationId = json.RootElement
            .GetProperty("id").GetString()!;

        var url = json.RootElement
            .GetProperty("url").GetString()!;

        return (conversationId, url);
    }

    // Sprawdzenie wyniku weryfikacji
    public async Task<bool> CheckVerificationAsync(
        Guid userId,
        string conversationId)
    {
        using var response = await _httpClient.GetAsync(
            $"/api/conversations/{Uri.EscapeDataString(conversationId)}");

        response.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        var root = json.RootElement;

        // Sprawdzenie właściciela konwersacji
        if (root.GetProperty("userKey").GetString()
            != userId.ToString())
        {
            return false;
        }

        // Sprawdzenie zakończenia konwersacji
        if (root.GetProperty("status").GetString()
            != "FINISHED")
        {
            return false;
        }

        // Sprawdzenie wyniku weryfikacji tożsamości
        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("identity", out var identity))
        {
            return false;
        }

        return identity.TryGetProperty(
            "status", out var status)
            && status.GetString() == "FINISHED";
    }
}