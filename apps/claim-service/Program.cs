using Microsoft.Extensions.Options;
using SekaiPlatform.ClaimService.Claiming;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Hosting;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.AddSekaiPlatformWebDefaults(SekaiAuthenticationMode.InternalToken);
builder.Services.AddSekaiPlatformDatabase(builder.Configuration);
builder.Services.AddOptions<ClaimCaptchaOptions>()
    .Bind(builder.Configuration.GetSection(ClaimCaptchaOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<ClaimCaptchaOptions>, ClaimCaptchaOptionsValidator>();
builder.Services.Configure<ClaimRedisOptions>(builder.Configuration.GetSection(ClaimRedisOptions.SectionName));
builder.Services.Configure<ClaimQueueOptions>(builder.Configuration.GetSection(ClaimQueueOptions.SectionName));
builder.Services.AddSingleton<IConnectionMultiplexer>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IConfiguration>().GetSection(ClaimRedisOptions.SectionName).Get<ClaimRedisOptions>()
        ?? new ClaimRedisOptions();
    return ConnectionMultiplexer.Connect(options.Redis);
});
builder.Services.AddSingleton<IClaimAttemptQueue>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IConfiguration>().GetSection(ClaimQueueOptions.SectionName).Get<ClaimQueueOptions>()
        ?? new ClaimQueueOptions();
    return options.UseRedis
        ? ActivatorUtilities.CreateInstance<RedisClaimAttemptQueue>(serviceProvider)
        : new InMemoryClaimAttemptQueue();
});
builder.Services.AddSingleton<ClaimAttemptCompletionRegistry>();
builder.Services.AddSingleton<ClaimCaptchaSceneIdEncryptor>();
builder.Services.AddSingleton<IAliyunCaptchaGateway, AliyunCaptchaSdkGateway>();
builder.Services.AddSingleton<IClaimCaptchaVerifier>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<ClaimCaptchaOptions>>().Value;
    return options.VerifierProvider.ToLowerInvariant() switch
    {
        "m4-stub" => ActivatorUtilities.CreateInstance<M4StubClaimCaptchaVerifier>(serviceProvider),
        "aliyun" => ActivatorUtilities.CreateInstance<AliyunCaptchaVerifier>(serviceProvider),
        _ => throw new InvalidOperationException($"Unsupported captcha verifier provider: {options.VerifierProvider}")
    };
});
builder.Services.AddScoped<ClaimingTaskApplicationService>();
builder.Services.AddScoped<ClaimingClaimApplicationService>();
builder.Services.AddScoped<ClaimingAttemptQueryService>();
builder.Services.AddHostedService<ClaimAttemptQueueWorker>();
builder.Services.AddHostedService<ClaimDemoCleanupWorker>();

var app = builder.Build();

app.UseSekaiPlatformWebDefaults();
app.MapHealthChecks("/health");
app.MapClaimingEndpoints();

app.Run();

/// <summary>
/// ASP.NET Core entry point marker for Claim Service hosting and tests.
/// </summary>
public partial class Program;
