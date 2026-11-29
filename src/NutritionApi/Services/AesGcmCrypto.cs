using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using NutritionApi.Configuration;

namespace NutritionApi.Services;

public interface IAesGcmCrypto
{
    string Encrypt(string plaintext);
    string Decrypt(string ciphertext);
}

/// <summary>AES-256-GCM. Output format: base64( nonce(12) | tag(16) | ciphertext ). Key from env (KMS in prod).</summary>
public class AesGcmCrypto : IAesGcmCrypto
{
    private readonly byte[] _key;

    public AesGcmCrypto(IOptions<AppOptions> options)
    {
        var b64 = options.Value.Aes.KeyBase64;
        _key = string.IsNullOrEmpty(b64)
            ? RandomNumberGenerator.GetBytes(32) // ephemeral dev key (tokens won't survive restart)
            : Convert.FromBase64String(b64);
        if (_key.Length != 32) throw new InvalidOperationException("Aes:KeyBase64 must be 32 bytes base64");
    }

    public string Encrypt(string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var data = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[data.Length];
        using var gcm = new AesGcm(_key);
        gcm.Encrypt(nonce, data, cipher, tag);
        var result = new byte[nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, result, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, result, nonce.Length + tag.Length, cipher.Length);
        return Convert.ToBase64String(result);
    }

    public string Decrypt(string ciphertext)
    {
        var raw = Convert.FromBase64String(ciphertext);
        var nonce = raw[..12];
        var tag = raw[12..28];
        var cipher = raw[28..];
        var data = new byte[cipher.Length];
        using var gcm = new AesGcm(_key);
        gcm.Decrypt(nonce, cipher, tag, data);
        return Encoding.UTF8.GetString(data);
    }
}
