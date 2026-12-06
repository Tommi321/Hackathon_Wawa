using Hackathon_Wawa.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Hackathon_Wawa.Api.Services;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/media")]
[Authorize("VerifiedOnly")]
public class MediaController : ControllerBase
{
    private readonly FileStorageService _fileStorageService;

    public MediaController(
        FileStorageService fileStorageService)
    {
        _fileStorageService = fileStorageService;
    }

    [HttpPost("upload")]
    [ProducesResponseType<MediaUploadResponse>(StatusCodes.Status200OK)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Upload(
        [FromForm] IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new
            {
                message = "Nie przesłano zdjęcia."
            });
        }

        try
        {
            var photoUrl = await _fileStorageService
                .SaveImageAsync(file);

            return Ok(new MediaUploadResponse { Url = photoUrl });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new
            {
                message = ex.Message
            });
        }
    }
}
