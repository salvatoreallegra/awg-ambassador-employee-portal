using System.Text;
using System.Threading.RateLimiting;
using AwgPortal;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var demo = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Demo:Enabled");
var sqlite = builder.Environment.IsDevelopment() && builder.Configuration["LocalDatabase"] == "Sqlite";
var key = builder.Configuration["Jwt:Key"];
if (demo && string.IsNullOrWhiteSpace(key))
    key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
    throw new InvalidOperationException("Configure Jwt:Key with at least 32 bytes.");

builder.Services.AddSingleton(new TokenIssuer(key));
if (builder.Environment.IsDevelopment())
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddDbContext<PortalDb>(options =>
{
    if (sqlite) options.UseSqlite(builder.Configuration.GetConnectionString("Local") ?? "Data Source=awg-local.db");
    else options.UseSqlServer(builder.Configuration.GetConnectionString("Portal")
        ?? throw new InvalidOperationException("Configure ConnectionStrings:Portal."));
});
builder.Services.AddIdentityCore<Employee>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
    options.Lockout.MaxFailedAccessAttempts = 8;
}).AddRoles<IdentityRole>().AddEntityFrameworkStores<PortalDb>().AddSignInManager();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = TokenIssuer.Validation(key);
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<Employee>>();
            var id = context.Principal!.FindFirst("sub")?.Value;
            var stamp = context.Principal.FindFirst("stamp")?.Value;
            var employee = id is null ? null : await users.FindByIdAsync(id);
            if (employee is null || !AccountStatus.IsActive(employee) ||
                stamp is null || stamp != employee.SecurityStamp)
                context.Fail("This session is no longer active.");
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 20 }));
});
builder.Services.AddControllers();
builder.Services.AddSwaggerGen(options =>
{
    var bearer = new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } };
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer" });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement { [bearer] = Array.Empty<string>() });
});

var app = builder.Build();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/health", async (PortalDb db) =>
{
    bool canConnect = await db.Database.CanConnectAsync();
    return canConnect ? Results.Ok() : Results.StatusCode(503);
});
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
if (app.Configuration.GetValue("Database:Initialize", true))
{
    using var scope = app.Services.CreateScope();
    await Seed.Initialize(scope.ServiceProvider, app.Configuration, demo, sqlite);
}
await app.RunAsync();

public partial class Program;
