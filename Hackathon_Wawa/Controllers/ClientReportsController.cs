using System.ComponentModel.DataAnnotations;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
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
public class ClientReportsController(ReportDbContext db, SqliteReportService reports, AppDbContext users, ICurrentUserService currentUser, IConfiguration configuration) : ControllerBase
{
    private const string GuestCookie = "tarcza-guest";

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
                1 => "bi-car-front",
                2 => "bi-fire",
                3 => "bi-cone-striped",
                4 => "bi-cloud-lightning",
                5 => "bi-exclamation-diamond",
                6 => "bi-water",
                _ => "bi-" + category.IconKey
            },
            WagaBazowa = category.Id == 15 ? 15 : 3,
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
            .Where(report => (report.ExpiresAt > now && report.ModerationStatus != "RESOLVED" && report.ModerationStatus != "FALSE_REPORT") || (viewerId != 0 && report.AuthorId == viewerId));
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

<<<<<<< HEAD
        var authorId = await GetReportAuthorIdAsync();
=======
        var authorId = await GetViewerIdAsync();
>>>>>>> a28e3959b574d79f1ddb1cb656207e9b83ad6137
        var moderator = IsModerator();
        var privateAccess = moderator || authorId != 0 && report.AuthorId == authorId;
        var images = await db.StoredReportImages.AsNoTracking().Where(image => image.ReportId == id &&
            (moderator || image.ModerationStatus == "Zaakceptowane" || privateAccess && image.ModerationStatus != "Ukryte"))
            .ToListAsync();

        var votes = await db.ClientVotes.AsNoTracking().Where(vote => vote.ReportId == id).ToListAsync();
        return Ok(ToClientReport(report, images.Select(image => ToClientImage(image, report.AuthorId ?? 0)), votes, authorId));
    }

    [AllowAnonymous]
    [HttpGet("limit-goscia")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GuestLimit(CancellationToken cancellationToken)
    {
        var guestId = GetGuestAuthorId(create: true);
        var used = await db.StoredReports.CountAsync(report => report.AuthorId == guestId, cancellationToken);
        var limit = SqliteReportService.UnverifiedReportLimit;
        return Ok(new { Limit = limit, Pozostalo = Math.Max(0, limit - used) });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Create(ClientReportRequest request)
    {
        if (request.IdLokalne == Guid.Empty)
            return BadRequest("Brakuje identyfikatora zgłoszenia.");
        if (!reports.IsReportCategory(request.KategoriaId))
            return BadRequest("Nieprawidłowa kategoria.");

        int authorId;
        var guest = User.Identity?.IsAuthenticated != true;
        var limited = guest;
        if (guest)
        {
            if (Request.Headers.ContainsKey("Authorization"))
                return Unauthorized();
            authorId = GetGuestAuthorId(create: true);
        }
        else
        {
            var user = await users.Users.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == currentUser.UserId);
            if (user is null)
                return Unauthorized();
            authorId = await ClientAccountController.GetIdAsync(users, currentUser.UserId);
            if (authorId <= 0)
                return Unauthorized();
            limited = !user.HasVerifiedIdentity;
        }

        if (!Enum.IsDefined(request.Skala) || !Enum.IsDefined(request.ZagrozenieZycia))
            return BadRequest("Nieprawidłowa skala lub informacja o zagrożeniu życia.");

        var report = await reports.CreateAsync(request.IdLokalne, new CreateReportRequest
        {
            CategoryId = request.KategoriaId,
            Latitude = request.Lat,
            Longitude = request.Lng,
            Description = request.Opis
        }, authorId, limitUnverified: limited, details: new(
            request.Adres?.Trim(), request.DokladnoscM, request.Skala.ToString(),
            request.ZagrozenieZycia.ToString(), request.DataObserwacji?.UtcDateTime));

        if (report is not null && report.AuthorId != authorId)
            return Conflict("Identyfikator zgłoszenia jest już używany.");

        return report is null
            ? Conflict(guest ? "Wykorzystano limit 3 zgłoszeń gościnnych. Zaloguj się, aby zgłosić kolejne zdarzenie."
                : "Wykorzystano limit 3 zgłoszeń bez weryfikacji tożsamości.")
            : CreatedAtAction(nameof(Get), new { id = report.Id }, new { Zgloszenie = ToClientReport(report) });
    }

    private int GetGuestAuthorId(bool create = false)
    {
        if (!Guid.TryParseExact(Request.Cookies[GuestCookie], "N", out var guest) || guest == Guid.Empty)
        {
            if (!create) return 0;
            guest = Guid.NewGuid();
            Response.Cookies.Append(GuestCookie, guest.ToString("N"), new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = Request.PathBase.Add("/api/zgloszenia").Value,
                MaxAge = TimeSpan.FromDays(365)
            });
        }

        var key = Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!);
        var hash = HMACSHA256.HashData(key, guest.ToByteArray());
        return BinaryPrimitives.ReadInt32LittleEndian(hash) | int.MinValue;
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
            if (report.StatusAt(now) is "STALE" or "RESOLVED" or "FALSE_REPORT")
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

    [AllowAnonymous]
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

        if (User.Identity?.IsAuthenticated != true && Request.Headers.ContainsKey("Authorization"))
            return Unauthorized();
        var authorId = await GetReportAuthorIdAsync();
        if (authorId == 0 || report.AuthorId != authorId)
            return Forbid();

        await using var transaction = await db.Database.BeginTransactionAsync();
        var image = await db.StoredReportImages.SingleOrDefaultAsync(image =>
            image.ReportId == id && image.OperationId == idLokalne);
        if (image is null)
        {
            if (await db.StoredReportImages.CountAsync(item => item.ReportId == id) >= 3)
                return Conflict("Do zgłoszenia można dodać maksymalnie 3 zdjęcia.");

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

    [HttpGet("historia")]
    public async Task<IActionResult> Archive([FromQuery] int? category, [FromQuery] bool? active)
    {
        var now = DateTime.UtcNow;
        var since = now.AddDays(-30);
        var query = db.StoredReports.AsNoTracking().Where(item => item.CreatedAt >= since);
        if (category is int id) query = query.Where(item => item.CategoryId == id);
        if (active == true)
            query = query.Where(item => item.ExpiresAt > now && item.ModerationStatus != "RESOLVED" &&
                item.ModerationStatus != "FALSE_REPORT");
        else if (active == false)
            query = query.Where(item => item.ExpiresAt <= now || item.ModerationStatus == "RESOLVED" ||
                item.ModerationStatus == "FALSE_REPORT");
        var listed = await query.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Take(150).ToListAsync();
        return Ok(listed.Select(item => ToClientReport(item)));
    }

    [HttpGet("{id:int}/historia")]
    public async Task<IActionResult> Timeline(int id)
    {
        var report = await db.StoredReports.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id);
        if (report is null) return NotFound();

        var decisions = await db.Database.SqlQuery<DecisionLine>($"""
            SELECT Action, CreatedAt FROM ReportDecisions
            WHERE ReportId = {id} AND Action NOT LIKE 'Zdjęcie:%' AND Action != 'Notatka moderatora'
            """).ToListAsync();
        var votes = await db.ClientVotes.AsNoTracking().Where(item => item.ReportId == id).ToListAsync();
        decisions.Add(new DecisionLine("Dodano zgłoszenie", report.CreatedAt));
        decisions.AddRange(votes.Select(item => new DecisionLine(
            item.IsConfirmed ? "Potwierdzono obecność zagrożenia" : "Zgłoszono ustąpienie zagrożenia", item.VotedAt)));
        if (report.StatusAt(DateTime.UtcNow) == "STALE")
            decisions.Add(new DecisionLine("Upłynął czas ważności zgłoszenia", report.ExpiresAt));
        return Ok(decisions.OrderByDescending(item => item.CreatedAt).Select(item => new
        {
            item.Action, CreatedAt = DateTime.SpecifyKind(item.CreatedAt, DateTimeKind.Utc)
        }));
    }

    [HttpGet("{id:int}/powiazane")]
    public async Task<IActionResult> Related(int id)
    {
        var report = await db.StoredReports.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id);
        if (report is null) return NotFound();

        var since = report.CreatedAt.AddHours(-2);
        var until = report.CreatedAt.AddHours(2);
        var origin = new Corridor.GeoPoint(report.Latitude, report.Longitude);
        var candidates = await db.StoredReports.AsNoTracking().Where(item => item.Id != id &&
            item.CategoryId == report.CategoryId && item.ModerationStatus != "FALSE_REPORT" &&
            item.CreatedAt >= since && item.CreatedAt <= until &&
            Math.Abs(item.Latitude - origin.Lat) <= .002 &&
            Math.Abs(item.Longitude - origin.Lon) <= .01).ToListAsync();
        return Ok(candidates.Select(item => (Report: item,
                Distance: origin.DistanceTo(new Corridor.GeoPoint(item.Latitude, item.Longitude))))
            .Where(item => item.Distance <= 150).OrderBy(item => item.Distance).Take(20)
            .Select(item => ToClientReport(item.Report)));
    }

    [HttpGet("grupy")]
    public async Task<IActionResult> Groups()
    {
        var since = DateTime.UtcNow.AddDays(-7);
        var candidates = await db.StoredReports.AsNoTracking().Where(item => item.CreatedAt >= since &&
            item.ModerationStatus != "FALSE_REPORT" && item.AuthorId != null)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Take(300).ToListAsync();
        var groupedIds = new HashSet<int>();
        var groups = new List<object>();
        foreach (var origin in candidates)
        {
            if (groupedIds.Contains(origin.Id)) continue;
            var originPoint = new Corridor.GeoPoint(origin.Latitude, origin.Longitude);
            var members = candidates.Where(item => item.Id != origin.Id && item.AuthorId != origin.AuthorId &&
                !groupedIds.Contains(item.Id) && item.CategoryId == origin.CategoryId &&
                (origin.CreatedAt - item.CreatedAt).Duration() <= TimeSpan.FromHours(2) &&
                originPoint.DistanceTo(new Corridor.GeoPoint(item.Latitude, item.Longitude)) <= 150)
                .DistinctBy(item => item.AuthorId).Take(20).ToList();
            if (members.Count == 0) continue;

            members.Insert(0, origin);
            groupedIds.UnionWith(members.Select(item => item.Id));
            groups.Add(new { Reports = members.Select(item => ToClientReport(item)) });
        }
        return Ok(groups);
    }

    [Authorize]
    [HttpGet("/api/moderacja")]
    public async Task<IActionResult> Moderation()
    {
        if (!IsModerator()) return Forbid();
        var abuse = await db.Database.SqlQueryRaw<AbuseRow>("""
            SELECT rowid AS Id, ReportId, UserId, Reason, Description, MediaId, CreatedAt
            FROM ClientAbuseReports ORDER BY CreatedAt DESC LIMIT 200
            """).ToListAsync();
        var audit = await db.Database.SqlQueryRaw<AuditRow>("""
            SELECT Id, ReportId, ModeratorId, Action, Details, CreatedAt
            FROM ReportDecisions ORDER BY Id DESC LIMIT 200
            """).ToListAsync();
        return Ok(new
        {
            Naduzycia = abuse.Select(item => new {
                item.Id, ZgloszenieId = item.ReportId, UzytkownikId = item.UserId, UzytkownikNick = "Mieszkaniec",
                Powod = item.Reason, Opis = item.Description, item.MediaId, Data = DateTime.SpecifyKind(item.CreatedAt, DateTimeKind.Utc)
            }),
            Audyt = audit.Select(item => new {
                item.Id, ZgloszenieId = item.ReportId, UzytkownikId = item.ModeratorId, UzytkownikNick = "Moderator",
                Akcja = item.Action, Szczegoly = item.Details, Data = DateTime.SpecifyKind(item.CreatedAt, DateTimeKind.Utc)
            })
        });
    }

    [Authorize]
    [HttpPut("{id:int}/moderacja")]
    public async Task<IActionResult> Moderate(int id, ModerationRequest decision)
    {
        if (!IsModerator()) return Forbid();
        if (decision.Status is not (null or "VERIFIED" or "RESOLVED" or "FALSE_REPORT" or "UNVERIFIED") ||
            decision.StatusMediow is not (null or "Zaakceptowane" or "Ukryte") ||
            (decision.MediaId is null) != (decision.StatusMediow is null) ||
            decision.Skala is not (null or "NieWiem" or "Punktowa" or "Lokalna" or "WiekszyObszar" or "Rozlegla" or "BardzoDuza") ||
            decision.Wplyw is not (null or "Brak" or "Potencjalny" or "Zagrozony" or "Powazny") ||
            decision.Trend is not (null or "Poprawa" or "Stabilny" or "Pogorszenie" or "Szybkie" or "Gwaltowne") ||
            decision.MediaId is null && decision.Status is null && decision.Skala is null &&
            decision.Wplyw is null && decision.Trend is null && string.IsNullOrWhiteSpace(decision.Notatka))
            return BadRequest("Podaj decyzję lub notatkę.");

        var moderatorId = await GetViewerIdAsync();
        if (moderatorId == 0) return Unauthorized();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var report = await db.StoredReports.FindAsync(id);
        if (report is null) return NotFound();

        var actions = new List<string>();
        if (decision.MediaId is int mediaId)
        {
            var photo = await db.StoredReportImages.SingleOrDefaultAsync(item => item.Id == mediaId && item.ReportId == id);
            if (photo is null) return NotFound();
            photo.ModerationStatus = decision.StatusMediow!;
            actions.Add(photo.ModerationStatus == "Ukryte" ? "Zdjęcie: ukryto" : "Zdjęcie: zaakceptowano");
        }
        if (decision.Status is { } status)
        {
            report.ModerationStatus = status == "UNVERIFIED" ? null : status;
            actions.Add(status switch
            {
                "VERIFIED" => "Moderator zweryfikował zgłoszenie",
                "RESOLVED" => "Moderator zamknął zdarzenie",
                "FALSE_REPORT" => "Moderator oznaczył zgłoszenie jako fałszywe",
                _ => "Moderator cofnął decyzję"
            });
        }
        if (decision.Skala is not null || decision.Wplyw is not null || decision.Trend is not null)
        {
            report.AssessmentScale = decision.Skala ?? report.AssessmentScale;
            report.AssessmentImpact = decision.Wplyw ?? report.AssessmentImpact;
            report.AssessmentTrend = decision.Trend ?? report.AssessmentTrend;
            actions.Add("Moderator zmienił ocenę zagrożenia");
        }
        if (actions.Count == 0) actions.Add("Notatka moderatora");
        report.UpdatedAt = DateTime.UtcNow;
        foreach (var action in actions)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO ReportDecisions (ReportId, ModeratorId, Action, Details, CreatedAt)
                VALUES ({id}, {moderatorId}, {action}, {decision.Notatka}, {report.UpdatedAt})
                """);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return await Get(id);
    }

    private bool IsModerator() => User.Identity?.IsAuthenticated == true &&
        ClientAccountController.IsModerator(configuration, currentUser.UserId);

    public sealed record ModerationRequest(string? Status, int? MediaId, string? StatusMediow,
        string? Skala, string? Wplyw, string? Trend,
        [StringLength(500)] string? Notatka);
    private sealed record DecisionLine(string Action, DateTime CreatedAt);
    private sealed record AbuseRow(int Id, int ReportId, int UserId, string Reason,
        string? Description, int? MediaId, DateTime CreatedAt);
    private sealed record AuditRow(int Id, int ReportId, int ModeratorId, string Action,
        string? Details, DateTime CreatedAt);

    private Task<int> GetViewerIdAsync() =>
        User.Identity?.IsAuthenticated == true
            ? ClientAccountController.GetIdAsync(users, currentUser.UserId)
            : Task.FromResult(0);

    private Task<int> GetReportAuthorIdAsync() =>
        User.Identity?.IsAuthenticated == true ? GetViewerIdAsync() : Task.FromResult(GetGuestAuthorId());

    private object ToClientImage(StoredReportImage image, int authorId) => new
    {
        image.Id,
        ZgloszenieId = image.ReportId,
        IdLokalne = image.OperationId,
        AutorId = Math.Max(0, authorId),
        Typ = "Zdjecie",
        Url = $"{Request.Scheme}://{Request.Host}{Request.PathBase}{image.Url}",
        RozmiarB = image.Size,
        DataDodania = DateTime.SpecifyKind(image.AddedAt, DateTimeKind.Utc),
        Status = image.ModerationStatus
    };

    private static object ToClientReport(StoredReport report, IEnumerable<object>? media = null, IEnumerable<ClientVote>? votes = null, int viewerId = 0) => new
    {
        report.Id,
        IdLokalne = report.PublicId,
        AutorId = Math.Max(0, report.AuthorId ?? 0),
        KategoriaId = report.CategoryId,
<<<<<<< HEAD
=======
        PromienM = 50,
>>>>>>> a28e3959b574d79f1ddb1cb656207e9b83ad6137
        Status = report.StatusAt(DateTime.UtcNow),
        Decyzja = report.ModerationStatus,
        Skala = report.AssessmentScale ?? "NieWiem",
        OcenaWplywu = report.AssessmentImpact,
        OcenaTrendu = report.AssessmentTrend,
        Opis = report.Description,
        report.Adres,
        report.DokladnoscM,
        ZagrozenieZycia = report.ZagrozenieZycia ?? "NieWiem",
        Lat = report.Latitude,
        Lng = report.Longitude,
        DataObserwacji = DateTime.SpecifyKind(report.ObservedAt ?? report.CreatedAt, DateTimeKind.Utc),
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
        [Range(-180, 180)] double Lng, [StringLength(500)] string Opis,
        [StringLength(120)] string? Adres, [Range(0, int.MaxValue)] int? DokladnoscM,
        ReportScale Skala, LifeDanger ZagrozenieZycia, DateTimeOffset? DataObserwacji);

    [JsonConverter(typeof(JsonStringEnumConverter<ReportScale>))]
    public enum ReportScale { NieWiem, Punktowa, Lokalna, WiekszyObszar, Rozlegla, BardzoDuza }

    [JsonConverter(typeof(JsonStringEnumConverter<LifeDanger>))]
    public enum LifeDanger { NieWiem, Tak, Nie }
    public record ClientVoteRequest(Guid IdLokalne, bool CzyPotwierdza);
    public record ClientAbuseRequest(Guid IdLokalne, AbuseReason Powod, [StringLength(300)] string? Opis, int? MediaId);

    [JsonConverter(typeof(JsonStringEnumConverter<AbuseReason>))]
    public enum AbuseReason { Falszywe, Spam, DaneWrazliwe, NieodpowiednieMedia, Inne }
}
