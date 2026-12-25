using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Ai;

/// <summary>
/// Keeps the API key encrypted with DPAPI, so only this Windows user on this computer can read it. The key is never
/// part of a message: every error here is written without it.
/// </summary>
public sealed partial class KeyStore(AppPaths paths) : IKeyStore
{
    // Not a secret. It keeps another program that runs as the same user from decrypting the file by accident.
    private static readonly byte[] Entropy = "Stifinder/Anthropic/1"u8.ToArray();

    private readonly Lock _gate = new();

    public bool HasKey => Read() is not null;

    public string? Hint => Read() is { } key ? key[^4..] : null;

    /// <summary>Throws <see cref="FormatException"/> with a message when the text is not shaped like a key.</summary>
    public void Save(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var trimmed = key.Trim();
        if (!KeyShape().IsMatch(trimmed))
        {
            throw new FormatException(Say(
                "Det ligner ikke en nøgle fra Anthropic. Den begynder med sk-ant- og skal kopieres i hele sin længde.",
                "This does not look like a key from Anthropic. It begins with sk-ant- and has to be copied in full."));
        }

        var plain = Encoding.UTF8.GetBytes(trimmed);
        try
        {
            var encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            lock (_gate)
            {
                // Write next to the file and swap, so a crash never leaves half a file.
                var temporary = paths.SecretFile + ".ny";
                File.WriteAllBytes(temporary, encrypted);
                File.Move(temporary, paths.SecretFile, overwrite: true);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public void Remove()
    {
        lock (_gate)
        {
            File.Delete(paths.SecretFile);
        }
    }

    /// <summary>Null when there is no key, and when the file is damaged or was written by another Windows user.</summary>
    public string? Read()
    {
        byte[]? plain = null;
        try
        {
            lock (_gate)
            {
                if (!File.Exists(paths.SecretFile))
                {
                    return null;
                }

                plain = ProtectedData.Unprotect(File.ReadAllBytes(paths.SecretFile), Entropy, DataProtectionScope.CurrentUser);
            }

            var key = Encoding.UTF8.GetString(plain);
            return KeyShape().IsMatch(key) ? key : null;
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    [GeneratedRegex(@"\Ask-ant-[A-Za-z0-9_\-]{20,300}\z")]
    private static partial Regex KeyShape();
}
