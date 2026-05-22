using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Generates Aliyun Captcha V3 encrypted scene IDs for frontend initialization.
/// </summary>
internal sealed class ClaimCaptchaSceneIdEncryptor(IOptions<ClaimCaptchaOptions> options)
{
    private const int AesKeyLengthBytes = 32;
    private const int AesIvLengthBytes = 16;

    /// <summary>
    /// Creates a fresh encrypted scene ID when encrypted mode configuration is available.
    /// </summary>
    public ClaimCaptchaEncryptedSceneId? TryCreate()
    {
        var value = options.Value;
        if (string.IsNullOrWhiteSpace(value.SceneId) || string.IsNullOrWhiteSpace(value.EKey))
        {
            return null;
        }

        var keyBytes = Convert.FromBase64String(value.EKey);
        if (keyBytes.Length != AesKeyLengthBytes)
        {
            throw new InvalidOperationException("Captcha:EKey must be a Base64-encoded 32-byte AES key.");
        }

        var now = DateTimeOffset.UtcNow;
        var ttlSeconds = value.BoundedEncryptedSceneIdTtlSeconds;
        var plaintext = $"{value.SceneId}&{now.ToUnixTimeSeconds()}&{ttlSeconds}";
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var ivBytes = RandomNumberGenerator.GetBytes(AesIvLengthBytes);

        using var aes = Aes.Create();
        aes.Key = keyBytes;
        aes.IV = ivBytes;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var encryptor = aes.CreateEncryptor();
        var encryptedBytes = encryptor.TransformFinalBlock(plaintextBytes, 0, plaintextBytes.Length);
        var result = new byte[ivBytes.Length + encryptedBytes.Length];
        Buffer.BlockCopy(ivBytes, 0, result, 0, ivBytes.Length);
        Buffer.BlockCopy(encryptedBytes, 0, result, ivBytes.Length, encryptedBytes.Length);

        return new ClaimCaptchaEncryptedSceneId(
            Convert.ToBase64String(result),
            now.AddSeconds(ttlSeconds));
    }
}

/// <summary>
/// Contains a frontend-safe encrypted Aliyun scene ID and its local expiry timestamp.
/// </summary>
internal sealed record ClaimCaptchaEncryptedSceneId(string Value, DateTimeOffset ExpiresAt);
