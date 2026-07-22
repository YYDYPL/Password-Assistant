using System.Security.Cryptography;
using System.Text;
using Sodium;

namespace PasswordAssistant.App.Security;

public sealed record EncryptedPayload(byte[] Nonce, byte[] Ciphertext);

public sealed class CryptoService
{
    public const int KeyLength = 32;
    public const int SaltLength = 16;
    public const long OpsLimit = 3;
    public const int MemLimit = 64 * 1024 * 1024;

    public byte[] CreateSalt() => RandomNumberGenerator.GetBytes(SaltLength);

    public byte[] CreateKey() => RandomNumberGenerator.GetBytes(KeyLength);

    public byte[] DeriveKey(string password, byte[] salt, long opsLimit = OpsLimit, int memLimit = MemLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentNullException.ThrowIfNull(salt);

        var passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return PasswordHash.ArgonHashBinary(
                passwordBytes,
                salt,
                opsLimit,
                memLimit,
                KeyLength,
                PasswordHash.ArgonAlgorithm.Argon_2ID13);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    public EncryptedPayload Encrypt(ReadOnlySpan<byte> plaintext, byte[] key, string associatedData)
    {
        ValidateKey(key);
        var nonce = SecretAeadXChaCha20Poly1305.GenerateNonce();
        var message = plaintext.ToArray();
        var aad = Encoding.UTF8.GetBytes(associatedData);
        try
        {
            var ciphertext = SecretAeadXChaCha20Poly1305.Encrypt(message, nonce, key, aad);
            return new EncryptedPayload(nonce, ciphertext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(message);
            CryptographicOperations.ZeroMemory(aad);
        }
    }

    public byte[] Decrypt(EncryptedPayload payload, byte[] key, string associatedData)
    {
        ValidateKey(key);
        var aad = Encoding.UTF8.GetBytes(associatedData);
        try
        {
            return SecretAeadXChaCha20Poly1305.Decrypt(payload.Ciphertext, payload.Nonce, key, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(aad);
        }
    }

    private static void ValidateKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeyLength)
        {
            throw new ArgumentException($"Key must be {KeyLength} bytes.", nameof(key));
        }
    }
}
