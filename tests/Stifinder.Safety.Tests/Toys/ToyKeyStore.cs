using System.Security.Cryptography;
using System.Text;
using Stifinder.Core;
using Stifinder.Core.Model;

namespace Stifinder.Safety.Tests.Toys;

internal sealed class ToyKeyStore(AppPaths paths) : IKeyStore
{
    public bool HasKey => Read() is not null;

    public string? Hint => Read() is { Length: > 8 } key ? key[^4..] : null;

    public void Save(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException("Nøglen ser forkert ud.", nameof(key));
        }

        File.WriteAllBytes(paths.SecretFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
    }

    public void Remove() => File.Delete(paths.SecretFile);

    public string? Read()
    {
        try
        {
            return File.Exists(paths.SecretFile)
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(paths.SecretFile), null, DataProtectionScope.CurrentUser))
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
