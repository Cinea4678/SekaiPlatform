using SekaiPlatform.ClaimService.Claiming;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddSekaiPlatformWebDefaults(SekaiAuthenticationMode.InternalToken);
builder.Services.AddSekaiPlatformDatabase(builder.Configuration);
builder.Services.Configure<ClaimCaptchaOptions>(builder.Configuration.GetSection(ClaimCaptchaOptions.SectionName));
builder.Services.Configure<ClaimRedisOptions>(builder.Configuration.GetSection(ClaimRedisOptions.SectionName));
builder.Services.AddScoped<ClaimingTaskApplicationService>();

var app = builder.Build();

app.UseSekaiPlatformWebDefaults();
app.MapHealthChecks("/health");
app.MapClaimingEndpoints();

app.Run();

/// <summary>
/// ASP.NET Core entry point marker for Claim Service hosting and tests.
/// </summary>
public partial class Program;
