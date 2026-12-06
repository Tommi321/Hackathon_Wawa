using System.Text;
using System.Threading.RateLimiting;
using Hackathon_Wawa.Api.Corridor;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Interfaces;
using Hackathon_Wawa.Api.Services;
using Hackathon_Wawa.Api.Services.Routing;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddSingleton<AndroidSmsGateway>();
builder.Services.AddHostedService<SmsAlerts>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("IMGW", http =>
{
    http.BaseAddress = new Uri("https://danepubliczne.imgw.pl/");
    http.Timeout = TimeSpan.FromSeconds(6);
});
builder.Services.AddSingleton<CorridorMapData>();
builder.Services.AddScoped<CorridorZones>();
builder.Services.AddHttpClient<CorridorWeather>(http =>
{
    http.BaseAddress = new Uri("https://api.open-meteo.com");
    http.Timeout = TimeSpan.FromSeconds(4);
});
builder.Services.AddHttpClient<CorridorRouting>(http => http.Timeout = TimeSpan.FromSeconds(6));
builder.Services.AddHttpClient<CorridorPlaceSearch>(http =>
{
    http.Timeout = TimeSpan.FromSeconds(5);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("Tarcza/1.0");
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("CorridorRoutes", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("PlaceSearch", context => RateLimitPartition.GetSlidingWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new SlidingWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6 }));
});
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<FileStorageService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IReputationService, ReputationService>();
builder.Services.AddScoped<SqliteReportService>();
builder.Services.AddScoped<IReportService>(services => services.GetRequiredService<SqliteReportService>());

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Ustaw ConnectionStrings:DefaultConnection dla bazy użytkowników.");
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddDbContext<ReportDbContext>(options => options.UseSqlite(connectionString,
    sqlite => sqlite.MigrationsHistoryTable("__ReportMigrationsHistory")));

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Ustaw Jwt:Key (minimum 32 bajty) przez user-secrets lub zmienną Jwt__Key.");
var issuer = builder.Configuration["Jwt:Issuer"];
var audience = builder.Configuration["Jwt:Audience"];
if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
    throw new InvalidOperationException("Ustaw Jwt:Issuer i Jwt:Audience.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.Zero
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AccountSession", policy => policy.RequireAuthenticatedUser());
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.AddPolicy("VerifiedOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim("identity_verified", "true"));
});
// "Bezpieczny korytarz": silnik tras omijający strefy zagrożeń (sekcja "Routing" w appsettings.json).
// Valhalla domyślnie (bez klucza); OpenRouteService po ustawieniu Routing:Silnik i klucza w user-secrets.
builder.Services.Configure<RoutingOptions>(builder.Configuration.GetSection("Routing"));
var routing = builder.Configuration.GetSection("Routing").Get<RoutingOptions>() ?? new RoutingOptions();
static Uri AdresZUkosnikiem(string adres) => new(adres.EndsWith('/') ? adres : adres + "/");
builder.Services.AddHttpClient<ValhallaRoutingEngine>(http =>
{
    http.BaseAddress = AdresZUkosnikiem(routing.Valhalla.Url);
    http.Timeout = TimeSpan.FromSeconds(20);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("Tarcza/1.0");
});
builder.Services.AddHttpClient<OpenRouteServiceRoutingEngine>(http =>
{
    http.BaseAddress = AdresZUkosnikiem(routing.OpenRouteService.Url);
    http.Timeout = TimeSpan.FromSeconds(20);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("Tarcza/1.0");
});
builder.Services.AddTransient<IRoutingEngine>(services =>
    routing.Silnik.Equals("OpenRouteService", StringComparison.OrdinalIgnoreCase)
        ? services.GetRequiredService<OpenRouteServiceRoutingEngine>()
        : services.GetRequiredService<ValhallaRoutingEngine>());
// Endpoint tras jest publiczny (ewakuacja bez logowania) – limit zapytań na adres IP
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("korytarz", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "nieznany",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

// Zachowanie CORS z main, wspólne także dla błędów uwierzytelniania.
builder.Services.AddCors(options => options.AddPolicy("AllowAll", policy =>
    policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

// Folder musi istnieć przed zbudowaniem hosta, aby pliki pierwszego uploadu były serwowane.
var webRoot = builder.Environment.WebRootPath
    ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(Path.Combine(webRoot, "uploads"));
var clientRoot = builder.Configuration["Pwa:WebRoot"];
var clientIndex = string.IsNullOrWhiteSpace(clientRoot)
    ? null
    : Path.GetFullPath(Path.Combine(clientRoot, "index.html"), builder.Environment.ContentRootPath);
if (clientIndex is not null && !File.Exists(clientIndex))
    throw new InvalidOperationException("Pwa:WebRoot musi wskazywać katalog wwwroot opublikowanego klienta.");

var app = builder.Build();
// Uruchamiaj migracje, gdy konfiguracja danej instancji na to zezwala.

{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ReportDbContext>();
    if (app.Configuration.GetValue<bool>("Database:InitializeSchema"))
        db.Database.Migrate();
    await SeedDemoReports(scope.ServiceProvider, reset: false);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/uploads", out var path))
    {
        var imageUrl = ("/uploads" + path.Value).ToLowerInvariant();
        var reports = context.RequestServices.GetRequiredService<ReportDbContext>();
        if (await reports.StoredReportImages.AnyAsync(image =>
                image.Url.ToLower() == imageUrl && image.ModerationStatus == "Ukryte", context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        context.Response.Headers.CacheControl = "no-store";
    }
    await next();
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webRoot)
});
if (clientIndex is not null)
{
    var contentTypes = new FileExtensionContentTypeProvider();
    contentTypes.Mappings[".dat"] = "application/octet-stream";
    contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.GetDirectoryName(clientIndex)!),
        ContentTypeProvider = contentTypes
    });
}
app.UseCors("AllowAll");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapPost("/api/demo/reset", async (HttpContext context) =>
{
    await SeedDemoReports(context.RequestServices, reset: true);
    return Results.NoContent();
});
app.MapGet("/api/health", async (ReportDbContext reports, AppDbContext users, CancellationToken cancellationToken) =>
{
    try
    {
        await reports.StoredReports.AnyAsync(cancellationToken);
        await users.Users.AnyAsync(cancellationToken);
        return Results.Ok(new { status = "ok" });
    }
    catch (System.Data.Common.DbException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
});
if (clientIndex is not null)
{
    app.MapFallback((HttpContext context) => context.Request.Path.StartsWithSegments("/api")
        ? Results.NotFound()
        : Results.File(clientIndex, "text/html; charset=utf-8"));
}
app.Run();

static async Task SeedDemoReports(IServiceProvider services, bool reset)
{
    var db = services.GetRequiredService<ReportDbContext>();
    await using var transaction = await db.Database.BeginTransactionAsync();
    if (reset)
    {
        await db.Database.ExecuteSqlRawAsync("""
            DELETE FROM ReportDecisions;
            DELETE FROM SmsAlertReceipts;
            DELETE FROM ClientVoteReceipts;
            DELETE FROM ClientAbuseReports;
            DELETE FROM ClientVotes;
            DELETE FROM StoredReportImages;
            DELETE FROM StoredReports;
            """);
    }
    if (!await db.StoredReports.AnyAsync())
    {
        var reports = services.GetRequiredService<SqliteReportService>();
        (int Category, double Lat, double Lng, string Description)[] incidents =
        [
            (1, 52.2302, 21.0116, "Kolizja na rondzie Dmowskiego. Dwa auta blokują prawy pas."),
            (2, 52.2521, 21.0350, "Pożar kontenera przy ulicy Okrzei na Pradze."),
            (6, 52.2458, 21.0406, "Po ulewie woda zalega na jezdni przy wejściu na Stadion Narodowy."),
            (7, 52.2380, 20.9661, "Brak prądu w kilku budynkach przy ulicy Płockiej."),
            (9, 52.2679, 20.9858, "Złamany konar blokuje alejkę w parku Żeromskiego."),
            (11, 52.1910, 21.0253, "Głęboki ubytek w jezdni przy ulicy Puławskiej na Mokotowie.")
        ];
        foreach (var incident in incidents)
            await reports.CreateAsync(Guid.NewGuid(), new Hackathon_Wawa.Shared.Dtos.CreateReportRequest
            {
                CategoryId = incident.Category, Latitude = incident.Lat, Longitude = incident.Lng,
                Description = incident.Description
            });
    }
    await transaction.CommitAsync();
}