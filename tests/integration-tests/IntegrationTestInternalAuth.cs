using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using SekaiPlatform.Shared.Web.Auth;

namespace SekaiPlatform.IntegrationTests;

/// <summary>
/// Provides process-local internal token keys and configuration for integration tests.
/// </summary>
internal static class IntegrationTestInternalAuth
{
    private const string Issuer = "sekai-platform-internal";
    private static readonly Lazy<ActorKey> ApiService = new(CreateActorKey);
    private static readonly Lazy<ActorKey> AssetService = new(CreateActorKey);
    private static readonly Lazy<ActorKey> OpenApiService = new(CreateActorKey);
    private static readonly Lazy<ActorKey> SyncWorker = new(CreateActorKey);

    /// <summary>
    /// Adds internal token configuration for a test host.
    /// </summary>
    public static void AddConfiguration(
        IDictionary<string, string?> configuration,
        string actor,
        bool includePrivateKey = false)
    {
        configuration["InternalAuth:Issuer"] = Issuer;
        configuration["InternalAuth:Actor"] = actor;
        configuration["InternalAuth:PublicKeys:api-service"] = ApiService.Value.PublicKey;
        configuration["InternalAuth:PublicKeys:asset-service"] = AssetService.Value.PublicKey;
        configuration["InternalAuth:PublicKeys:openapi-service"] = OpenApiService.Value.PublicKey;
        configuration["InternalAuth:PublicKeys:sync-worker"] = SyncWorker.Value.PublicKey;

        if (includePrivateKey)
        {
            configuration["InternalAuth:PrivateKeyPkcs8"] = GetActorKey(actor).PrivateKey;
        }
    }

    /// <summary>
    /// Issues an internal token from the requested actor.
    /// </summary>
    public static string Issue(
        string actor,
        string audience,
        string scope,
        long? subjectUserId = null,
        long? tenantId = null)
    {
        return IssueWithSigningActor(
            actor,
            actor,
            audience,
            scope,
            subjectUserId,
            tenantId);
    }

    /// <summary>
    /// Issues a token whose actor claim differs from the private key used to sign it.
    /// </summary>
    public static string IssueWithSigningActor(
        string signingActor,
        string tokenActor,
        string audience,
        string scope,
        long? subjectUserId = null,
        long? tenantId = null)
    {
        var issuer = new SekaiInternalTokenIssuer(Options.Create(new SekaiInternalAuthOptions
        {
            Issuer = Issuer,
            Actor = tokenActor,
            PrivateKeyPkcs8 = GetActorKey(signingActor).PrivateKey,
            PublicKeys = new Dictionary<string, string>
            {
                [SekaiInternalAuthDefaults.ApiServiceActor] = ApiService.Value.PublicKey,
                [SekaiInternalAuthDefaults.AssetServiceActor] = AssetService.Value.PublicKey,
                [SekaiInternalAuthDefaults.OpenApiServiceActor] = OpenApiService.Value.PublicKey,
                [SekaiInternalAuthDefaults.SyncWorkerActor] = SyncWorker.Value.PublicKey
            }
        }));

        return issuer.Issue(audience, scope, subjectUserId, tenantId);
    }

    /// <summary>
    /// Issues an internal token with raw delegated claim values for negative authorization tests.
    /// </summary>
    public static string IssueWithRawDelegation(
        string actor,
        string audience,
        string scope,
        string? subjectUserId,
        string? tenantId,
        string? fallbackSubject = null)
    {
        var now = DateTimeOffset.UtcNow;
        var claims = new List<Claim>
        {
            new(SekaiInternalAuthDefaults.ActorClaimType, actor),
            new(SekaiInternalAuthDefaults.ScopeClaimType, scope),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(
                JwtRegisteredClaimNames.Iat,
                now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64)
        };

        if (subjectUserId is not null)
        {
            claims.Add(new Claim(SekaiInternalAuthDefaults.SubjectUserIdClaimType, subjectUserId));
        }

        if (tenantId is not null)
        {
            claims.Add(new Claim(SekaiAuthDefaults.TenantIdClaimType, tenantId));
        }

        if (fallbackSubject is not null)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, fallbackSubject));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, fallbackSubject));
        }

        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(GetActorKey(actor).PrivateKey), out _);
        var key = new RsaSecurityKey(rsa) { KeyId = actor };
        var token = new JwtSecurityToken(
            Issuer,
            audience,
            claims,
            expires: now.AddMinutes(5).UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        token.Header["kid"] = actor;
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static ActorKey GetActorKey(string actor)
    {
        return actor switch
        {
            SekaiInternalAuthDefaults.ApiServiceActor => ApiService.Value,
            SekaiInternalAuthDefaults.AssetServiceActor => AssetService.Value,
            SekaiInternalAuthDefaults.OpenApiServiceActor => OpenApiService.Value,
            SekaiInternalAuthDefaults.SyncWorkerActor => SyncWorker.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(actor), actor, "No integration-test key for actor.")
        };
    }

    private static ActorKey CreateActorKey()
    {
        using var rsa = RSA.Create(2048);
        return new ActorKey(
            Convert.ToBase64String(rsa.ExportPkcs8PrivateKey()),
            Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()));
    }

    private sealed record ActorKey(string PrivateKey, string PublicKey);
}
