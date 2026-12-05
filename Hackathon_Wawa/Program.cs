<<<<<<< HEAD
using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore;
=======
using System.Text;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Interfaces;
using Hackathon_Wawa.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
>>>>>>> c2804883c79e99a2d88b423ad397da3165c9c0a5

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
<<<<<<< HEAD

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader());
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=database/cyfrowa_tarcza.db"));
=======
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<FileStorageService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IReputationService, ReputationService>();
// Zachowujemy API zgłoszeń kolegów. Implementacja trwałego zapisu wymaga kodu DEV 3.
builder.Services.AddSingleton<IReportService, InMemoryReportService>();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Ustaw ConnectionStrings:DefaultConnection dla bazy użytkowników.");
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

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
    options.AddPolicy("VerifiedOnly", policy => policy
        .RequireAuthenticatedUser().RequireClaim("is_verified", "true")));
// Zachowanie CORS z main, wspólne także dla błędów uwierzytelniania.
builder.Services.AddCors(options => options.AddPolicy("AllowAll", policy =>
    policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

// Folder musi istnieć przed zbudowaniem hosta, aby pliki pierwszego uploadu były serwowane.
var webRoot = builder.Environment.WebRootPath
    ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(Path.Combine(webRoot, "uploads"));
>>>>>>> c2804883c79e99a2d88b423ad397da3165c9c0a5

var app = builder.Build();
// Inicjalizacja schematu wyłącznie w Development po włączeniu opcji.
// Opcja przeznaczona dla osobnej lokalnej bazy demonstracyjnej.
if (app.Environment.IsDevelopment() &&
    app.Configuration.GetValue<bool>("Database:InitializeSchema"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
}

<<<<<<< HEAD
app.UseCors("AllowAll");
app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
=======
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
>>>>>>> c2804883c79e99a2d88b423ad397da3165c9c0a5
