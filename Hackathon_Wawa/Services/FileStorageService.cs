namespace Hackathon_Wawa.Api.Services;

public class FileStorageService
{
    private readonly IWebHostEnvironment _environment;

    private const long MaxFileSize = 5 * 1024 * 1024;

    private static readonly Dictionary<string, string> AllowedTypes = new()
    {
        { "image/jpeg", ".jpg" },
        { "image/png", ".png" },
        { "image/webp", ".webp" }
    };

    public FileStorageService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public async Task<string> SaveImageAsync(IFormFile file)
    {
        // Sprawdzenie rozmiaru
        if (file.Length == 0 || file.Length > MaxFileSize)
        {
            throw new ArgumentException(
                "Zdjęcie musi mieć maksymalnie 5 MB.");
        }

        // Sprawdzenie typu MIME
        if (!AllowedTypes.TryGetValue(
            file.ContentType, out var extension))
        {
            throw new ArgumentException(
                "Dozwolone formaty: JPG, PNG, WEBP.");
        }

        // Sprawdzenie sygnatury pliku
        using var input = file.OpenReadStream();

        var header = new byte[12];
        int bytesRead = await input.ReadAtLeastAsync(
        header, 12, false);

        if (!IsValidImage(header, bytesRead, extension))
        {
            throw new ArgumentException(
                "Nieprawidłowa zawartość zdjęcia.");
        }

        // Przygotowanie folderu
        var webRoot = _environment.WebRootPath
            ?? Path.Combine(
                _environment.ContentRootPath, "wwwroot");

        var uploadsPath = Path.Combine(webRoot, "uploads");

        Directory.CreateDirectory(uploadsPath);

        // Generowanie unikalnej nazwy
        var fileName = Guid.NewGuid().ToString() + extension;

        var filePath = Path.Combine(uploadsPath, fileName);

        // Zapis zdjęcia
        using var stream = new FileStream(
            filePath, FileMode.CreateNew);

        await file.CopyToAsync(stream);

        // Zwrócenie adresu zdjęcia
        return $"/uploads/{fileName}";
    }

    private static bool IsValidImage(
        byte[] header, int length, string extension)
    {
        return extension switch
        {
            ".jpg" => length >= 3 &&
                      header[0] == 0xFF &&
                      header[1] == 0xD8 &&
                      header[2] == 0xFF,

            ".png" => length >= 8 &&
                      header.AsSpan(0, 8).SequenceEqual(
                          new byte[]
                          {
                              137, 80, 78, 71,
                              13, 10, 26, 10
                          }),

            ".webp" => length >= 12 &&
                       header.AsSpan(0, 4)
                           .SequenceEqual("RIFF"u8) &&
                       header.AsSpan(8, 4)
                           .SequenceEqual("WEBP"u8),

            _ => false
        };
    }
}