using LivenCenter.Core.Security;

namespace LivenCenter.Signer;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "keygen":
            {
                var outPath = args.Length > 1 ? args[1] : "liven-signing.key";
                var (pub, priv) = IntegrityVerifier.GenerateEd25519KeyPair();
                await File.WriteAllTextAsync(outPath, priv);
                Console.WriteLine("Ed25519 keypair generated!");
                Console.WriteLine($"  Private key saved to: {Path.GetFullPath(outPath)} (KEEP SECRET, NEVER COMMIT!)");
                Console.WriteLine($"  Public key (embed into IntegrityVerifier.OfficialRegistryPublicKeyBase64):");
                Console.WriteLine($"  {pub}");
                return 0;
            }
            case "hash":
            {
                if (args.Length < 2 || !File.Exists(args[1]))
                {
                    Console.Error.WriteLine("Usage: LivenCenter.Signer hash <file>");
                    return 1;
                }
                var sha = await IntegrityVerifier.ComputeSha256HexAsync(args[1]);
                Console.WriteLine(sha);
                return 0;
            }
            case "sign":
            {
                if (args.Length < 3 || !File.Exists(args[1]) || !File.Exists(args[2]))
                {
                    Console.Error.WriteLine("Usage: LivenCenter.Signer sign <registry.json> <private-key-file>");
                    return 1;
                }
                var data = await File.ReadAllBytesAsync(args[1]);
                var priv = (await File.ReadAllTextAsync(args[2])).Trim();
                var sig = IntegrityVerifier.SignEd25519(data, priv);
                var sigPath = args[1] + ".sig";
                await File.WriteAllTextAsync(sigPath, sig + Environment.NewLine);
                Console.WriteLine($"Signed {args[1]} -> {sigPath}");
                return 0;
            }
            case "verify":
            {
                if (args.Length < 2 || !File.Exists(args[1]) || !File.Exists(args[1] + ".sig"))
                {
                    Console.Error.WriteLine("Usage: LivenCenter.Signer verify <registry.json>");
                    return 1;
                }
                var data = await File.ReadAllBytesAsync(args[1]);
                var sig = (await File.ReadAllTextAsync(args[1] + ".sig")).Trim();
                var ok = IntegrityVerifier.VerifyEd25519(data, sig, IntegrityVerifier.OfficialRegistryPublicKeyBase64);
                Console.WriteLine(ok ? "Ed25519 signature VALID against embedded public key." : "Ed25519 signature INVALID!");
                return ok ? 0 : 2;
            }
            default:
                PrintUsage();
                return 1;
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("LivenCenter Ed25519 Registry Signer");
        Console.WriteLine("  keygen [keyfile]                  Generate Ed25519 keypair");
        Console.WriteLine("  hash <archive.zip>                Compute SHA-256 hex digest");
        Console.WriteLine("  sign <registry.json> <keyfile>    Create registry.json.sig");
    }
}
