using System.Text;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Interfaces;
using Hackathon_Wawa.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ConfirmationMail>();
builder.Services.AddScoped<EmailConfirmationService>();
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
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                if (context.Principal?.FindFirst("email_confirmed")?.Value == "true")
                    return;

                if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId))
                {
                    context.Fail("Nieprawidłowa sesja.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                if (!await db.Users.AnyAsync(user => user.UserId == userId && !user.EmailConfirmed,
                        context.HttpContext.RequestAborted))
                    context.Fail("Po potwierdzeniu adresu e-mail zaloguj się ponownie.");
            }
        };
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
        .RequireClaim("email_confirmed", "true")
        .Build();
    options.AddPolicy("VerifiedOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim("email_confirmed", "true")
        .RequireClaim("identity_verified", "true"));
});
// Zachowanie CORS z main, wspólne także dla błędów uwierzytelniania.
builder.Services.AddCors(options => options.AddPolicy("AllowAll", policy =>
    policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

// Folder musi istnieć przed zbudowaniem hosta, aby pliki pierwszego uploadu były serwowane.
var webRoot = builder.Environment.WebRootPath
    ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(Path.Combine(webRoot, "uploads"));

var app = builder.Build();
// Inicjalizacja schematu wyłącznie w Development po włączeniu opcji.
// Opcja przeznaczona dla osobnej lokalnej bazy demonstracyjnej.
if (app.Environment.IsDevelopment() &&
    app.Configuration.GetValue<bool>("Database:InitializeSchema"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<ReportDbContext>().Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webRoot)
});
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();
