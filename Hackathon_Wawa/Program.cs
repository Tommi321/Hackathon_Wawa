using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Hackathon_Wawa.Api.Services;
using Hackathon_Wawa.Api.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// 1. Rejestracja kontrolerów
builder.Services.AddControllers();

// 2. Dependency Injection
builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<FileStorageService>();

builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IReputationService, ReputationService>();

// 3. Konfiguracja bazy danych
// TODO: konfiguracja przez DEV 3

// 4. Pobranie tajnego klucza JWT
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Brak klucza JWT.");

// 5. Konfiguracja uwierzytelniania JWT
builder.Services.AddAuthentication(
    JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidAudience = builder.Configuration["Jwt:Audience"],

                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)),

                ClockSkew = TimeSpan.Zero
            };
    });

// 6. Konfiguracja autoryzacji
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("VerifiedOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("is_verified", "true");
    });
});

// 7. Budowanie aplikacji
var app = builder.Build();

// 8. Middleware
app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// 9. Mapowanie endpointów
app.MapControllers();

// 10. Uruchomienie aplikacji
app.Run();