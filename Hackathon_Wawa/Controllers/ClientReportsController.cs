using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Models;
using Hackathon_Wawa.Api.Interfaces;
using Hackathon_Wawa.Api.Services;
using Hackathon_Wawa.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/zgloszenia")]
public class ClientReportsController(ReportDbContext db, SqliteReportService reports, AppDbContext users, ICurrentUserService currentUser) : ControllerBase
{
    [HttpGet("/api/kategorie")]
    public async Task<IActionResult> Categories()
    {
        var categories = await reports.GetCategoriesAsync();
        return Ok(categories.Select(category => new
        {
            category.Id,
            Nazwa = category.Name,
            Ikona = category.Id switch
            {
                2 => "bi-fire",
                3 => "bi-cone-striped",
                4 => "bi-cloud-lightning",
<<<<<<< HEAD
                5 => "bi-exclamation-diamond",
=======
                5 => "bi-radioactive",
>>>>>>> 21ba162 (dodanie funkcjii)
                6 => "bi-water",
                _ => "bi-exclamation-triangle"
            },
            CzasWaznosciMin = category.DefaultTtlMinutes,
            Zagrozenie = category.HazardKind,
            PromienStrefyM = category.DefaultRadiusM
        }));
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var viewerId = await GetViewerIdAsync();
        var now = DateTime.UtcNow;
        var visible = db.StoredReports.AsNoTracking()
            .Where(report => report.ExpiresAt > now || (viewerId != 0 && report.AuthorId == viewerId));
        var entries = await visible.ToListAsync();
        var votes = await db.ClientVotes.AsNoTracking()
            .Where(vote => visible.Any(report => report.Id == vote.ReportId))
            .ToListAsync();
        var byReport = votes.ToLookup(vote => vote.ReportId);
        return Ok(entries.Select(report => ToClientReport(report, votes: byReport[report.Id], viewerId: viewerId)));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var report = await db.StoredReports.FindAsync(id);
        if (report is null)
            return NotFound();

        var authorId = await GetViewerIdAsync();
        var images = authorId != 0 && report.AuthorId == authorId
            ? await db.StoredReportImages.AsNoTracking().Where(image => image.ReportId == id).ToListAsync()
            : [];

        var votes = await db.ClientVotes.AsNoTracking().Where(vote => vote.ReportId == id).ToListAsync();
        return Ok(ToClientReport(report, images.Select(image => ToClientImage(image, authorId)), votes, authorId));
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Create(ClientReportRequest request)
    {
        if (request.IdLokalne == Guid.Empty)
            return BadRequest("Brakuje identyfikatora zgłoszenia.");
        if (!reports.IsReportCategory(request.KategoriaId))
            return BadRequest("Nieprawidłowa kategoria.");

        var user = await users.Users.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == currentUser.UserId);
        if (user is null)
            return Unauthorized();
        var authorId = await ClientAccountController.GetIdAsync(users, currentUser.UserId);
        if (authorId == 0)
            return Unauthorized();

        var report = await reports.CreateAsync(request.IdLokalne, new CreateReportRequest
        {
            CategoryId = request.KategoriaId,
            Latitude = request.Lat,
            Longitude = request.Lng,
            Description = request.Opis
        }, authorId, limitUnverified: !user.HasVerifiedIdentity);

        if (report is not null && report.AuthorId != authorId)
            return Conflict("Identyfikator zgłoszenia jest już używany.");

        return report is null
            ? Conflict("Wykorzystano limit 3 zgłoszeń bez weryfikacji tożsamości.")
            : CreatedAtAction(nameof(Get), new { id = report.Id }, new { Zgloszenie = ToClientReport(report) });
    }

    [Authorize("VerifiedOnly")]
    [HttpPost("{id:int}/oceny")]
    public async Task<IActionResult> Vote(int id, ClientVoteRequest request)
    {
        if (request.IdLokalne == Guid.Empty)
            return BadRequest("Brakuje identyfikatora głosu.");

        var userId = await ClientAccountController.GetIdAsync(users, currentUser.UserId);
        if (userId == 0)
            return Unauthorized();

        await using var transaction = await db.Database.BeginTransactionAsync();
        var report = await db.StoredReports.FindAsync(id);
        if (report is null)
            return NotFound();
        if (report.AuthorId == userId)
            return BadRequest("Nie można oceniać własnego zgłoszenia.");

        var now = DateTime.UtcNow;
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ClientVoteReceipts (ReportId, OperationId)
            VALUES ({id}, {request.IdLokalne})
            ON CONFLICT DO NOTHING
            """);

        if (inserted > 0)
        {
            if (report.ExpiresAt <= now)
                return BadRequest("Zgłoszenie wygasło.");

            var previous = await db.ClientVotes.SingleOrDefaultAsync(vote => vote.ReportId == id && vote.UserId == userId);
            var confirmations = (request.CzyPotwierdza ? 1 : 0) - (previous?.IsConfirmed == true ? 1 : 0);
            var denials = (request.CzyPotwierdza ? 0 : 1) - (previous?.IsConfirmed == false ? 1 : 0);
            if (previous is null)
            {
                previous = new ClientVote { ReportId = id, UserId = userId };
                db.ClientVotes.Add(previous);
            }

            previous.OperationId = request.IdLokalne;
            previous.IsConfirmed = request.CzyPotwierdza;
            previous.VotedAt = now;
            report.ConfirmationsCount += confirmations;
            report.DenialsCount += denials;
            report.ExpiresAt = report.ExpiresAt.AddMinutes(15 * (confirmations - denials));
            report.UpdatedAt = now;
            await db.SaveChangesAsync();
        }

        var votes = await db.ClientVotes.AsNoTracking().Where(vote => vote.ReportId == id).ToListAsync();
        await transaction.CommitAsync();
        return Ok(ToClientReport(report, votes: votes, viewerId: userId));
    }

    [Authorize]
    [HttpPost("{id:int}/naduzycia")]
    public async Task<IActionResult> Flag(int id, ClientAbuseRequest request)
    {
        if (request.IdLokalne == Guid.Empty || !Enum.IsDefined(request.Powod))
            return BadRequest("Podaj powód i identyfikator zgłoszenia nadużycia.");

        var userId = await ClientAccountController.GetIdAsync(users, currentUser.UserId);
        if (userId == 0)
            return Unauthorized();

        if (!await db.StoredReports.AnyAsync(report => report.Id == id))
            return NotFound();

        if (request.MediaId is int mediaId &&
            !await db.StoredReportImages.AnyAsync(image => image.Id == mediaId && image.ReportId == id))
            return BadRequest("Zdjęcie nie należy do tego zgłoszenia.");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ClientAbuseReports (ReportId, UserId, OperationId, Reason, Description, MediaId, CreatedAt)
            VALUES ({id}, {userId}, {request.IdLokalne}, {request.Powod.ToString()},
                {request.Opis}, {request.MediaId}, {DateTime.UtcNow})
            ON CONFLICT DO NOTHING
            """);
        return NoContent();
    }

    [Authorize]
    [HttpPost("{id:int}/media")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(int id, [FromQuery] Guid idLokalne,
        [FromForm] IFormFile plik, [FromServices] FileStorageService files)
    {
        if (idLokalne == Guid.Empty)
            return BadRequest("Brakuje identyfikatora zdjęcia.");

        var report = await db.StoredReports.FindAsync(id);
        if (report is null)
            return NotFound();

        var authorId = await ClientAccountController.GetIdAsync(users, currentUser.UserId);
        if (authorId == 0 || report.AuthorId != authorId)
            return Forbid();

        await using var transaction = await db.Database.BeginTransactionAsync();
        var image = await db.StoredReportImages.SingleOrDefaultAsync(image =>
            image.ReportId == id && image.OperationId == idLokalne);
        if (image is null)
        {
            string url;
            try
            {
                url = await files.SaveImageAsync(plik);
            }
            catch (ArgumentException error)
            {
                return BadRequest(error.Message);
            }

            image = new StoredReportImage
            {
                ReportId = id,
                OperationId = idLokalne,
                Url = url,
                Size = plik.Length,
                AddedAt = DateTime.UtcNow
            };
            db.StoredReportImages.Add(image);
            report.UpdatedAt = image.AddedAt;
            await db.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        return Ok(ToClientImage(image, authorId));
    }

    private Task<int> GetViewerIdAsync() =>
        User.Identity?.IsAuthenticated == true
            ? ClientAccountController.GetIdAsync(users, currentUser.UserId)
            : Task.FromResult(0);

    private object ToClientImage(StoredReportImage image, int authorId) => new
    {
        image.Id,
        ZgloszenieId = image.ReportId,
        IdLokalne = image.OperationId,
        AutorId = authorId,
        Typ = "Zdjecie",
        Url = $"{Request.Scheme}://{Request.Host}{Request.PathBase}{image.Url}",
        RozmiarB = image.Size,
        DataDodania = DateTime.SpecifyKind(image.AddedAt, DateTimeKind.Utc),
        Status = "Oczekuje"
    };

    private static object ToClientReport(StoredReport report, IEnumerable<object>? media = null, IEnumerable<ClientVote>? votes = null, int viewerId = 0) => new
    {
        report.Id,
        IdLokalne = report.PublicId,
        AutorId = report.AuthorId ?? 0,
        KategoriaId = report.CategoryId,
        PromienM = 50,
        Status = report.ExpiresAt > DateTime.UtcNow ? "UNVERIFIED" : "STALE",
        Opis = report.Description,
        Lat = report.Latitude,
        Lng = report.Longitude,
        DataObserwacji = DateTime.SpecifyKind(report.CreatedAt, DateTimeKind.Utc),
        DataOdebrania = DateTime.SpecifyKind(report.CreatedAt, DateTimeKind.Utc),
        DataAktualizacji = DateTime.SpecifyKind(report.UpdatedAt, DateTimeKind.Utc),
        WygasaO = DateTime.SpecifyKind(report.ExpiresAt, DateTimeKind.Utc),
        report.ConfirmationsCount,
        Media = media ?? [],
        Oceny = (votes ?? []).Select(vote => new
        {
            vote.Id,
            ZgloszenieId = vote.ReportId,
            IdLokalne = vote.OperationId,
            UzytkownikId = vote.UserId == viewerId ? viewerId : -vote.Id,
            UzytkownikNick = "Mieszkaniec",
            CzyPotwierdza = vote.IsConfirmed,
            WagaGlosu = 0.25,
            ZNowegoKonta = true,
            Data = DateTime.SpecifyKind(vote.VotedAt, DateTimeKind.Utc)
        }),
        report.DenialsCount
    };

    public record ClientReportRequest(
        Guid IdLokalne, int KategoriaId, [Range(-90, 90)] double Lat,
        [Range(-180, 180)] double Lng, [StringLength(500)] string Opis);
    public record ClientVoteRequest(Guid IdLokalne, bool CzyPotwierdza);
    public record ClientAbuseRequest(Guid IdLokalne, AbuseReason Powod, [StringLength(300)] string? Opis, int? MediaId);

    [JsonConverter(typeof(JsonStringEnumConverter<AbuseReason>))]
    public enum AbuseReason { Falszywe, Spam, DaneWrazliwe, NieodpowiednieMedia, Inne }
}
