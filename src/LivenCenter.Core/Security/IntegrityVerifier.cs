using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace LivenCenter.Core.Security;

/// <summary>
/// Provides SHA-256 file integrity checks and Ed25519 asymmetric signature verification
/// for LivenCenter's official GitHub module registry.
/// </summary>
public static class IntegrityVerifier
{
    /// <summary>
    /// Official Ed25519 PUBLIC key embedded in LivenCenter.exe (GLivenn/LivenCenter).
    /// Safe to publish openly in source code: it can ONLY verify signatures, never create them.
    /// </summary>
    public const string OfficialRegistryPublicKeyBase64 = "N2fQ3a4r/a1rHE510vQeyWz7DyAAkEexAqdVaslnd9A=";

    public static string ComputeSha256Hex(Stream stream)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken ct = default)
    {
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static async Task<bool> VerifyFileSha256Async(string filePath, string expectedHex, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(expectedHex) || !File.Exists(filePath))
            return false;

        var normalized = expectedHex.Trim().ToLowerInvariant();
        if (normalized.Length != 64)
            return false;

        var actualHex = await ComputeSha256HexAsync(filePath, ct).ConfigureAwait(false);
        return FixedTimeEqualsHex(actualHex, normalized);
    }

    public static bool FixedTimeEqualsHex(string actualHex, string expectedHex)
    {
        try
        {
            var a = Convert.FromHexString(actualHex.Trim());
            var b = Convert.FromHexString(expectedHex.Trim());
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
        catch
        {
            return false;
        }
    }

    public static (string PublicKeyBase64, string PrivateKeyBase64) GenerateEd25519KeyPair()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = generator.GenerateKeyPair();
        var pub = ((Ed25519PublicKeyParameters)pair.Public).GetEncoded();
        var priv = ((Ed25519PrivateKeyParameters)pair.Private).GetEncoded();
        return (Convert.ToBase64String(pub), Convert.ToBase64String(priv));
    }

    public static string SignEd25519(byte[] data, string privateKeyBase64)
    {
        var privBytes = Convert.FromBase64String(privateKeyBase64.Trim());
        var privKey = new Ed25519PrivateKeyParameters(privBytes, 0);
        var signer = new Ed25519Signer();
        signer.Init(true, privKey);
        signer.BlockUpdate(data, 0, data.Length);
        return Convert.ToBase64String(signer.GenerateSignature());
    }

    public static bool VerifyEd25519(byte[] data, string signatureBase64, string publicKeyBase64)
    {
        if (data.Length == 0 || string.IsNullOrWhiteSpace(signatureBase64) || string.IsNullOrWhiteSpace(publicKeyBase64))
            return false;

        try
        {
            var pubBytes = Convert.FromBase64String(publicKeyBase64.Trim());
            var sigBytes = Convert.FromBase64String(signatureBase64.Trim());
            if (pubBytes.Length != 32 || sigBytes.Length != 64)
                return false;

            var pubKey = new Ed25519PublicKeyParameters(pubBytes, 0);
            var verifier = new Ed25519Signer();
            verifier.Init(false, pubKey);
            verifier.BlockUpdate(data, 0, data.Length);
            return verifier.VerifySignature(sigBytes);
        }
        catch
        {
            return false;
        }
    }
}
