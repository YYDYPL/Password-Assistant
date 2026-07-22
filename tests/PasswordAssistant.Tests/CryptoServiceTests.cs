using System.Security.Cryptography;
using PasswordAssistant.App.Security;

namespace PasswordAssistant.Tests;

public sealed class CryptoServiceTests
{
    private readonly CryptoService _crypto = new();

    [Fact]
    public void EncryptDecrypt_RoundTripsWithAssociatedData()
    {
        var key = _crypto.CreateKey();
        var plaintext = "sensitive-value"u8.ToArray();
        var payload = _crypto.Encrypt(plaintext, key, "record|metadata|1");

        var decrypted = _crypto.Decrypt(payload, key, "record|metadata|1");

        Assert.Equal(plaintext, decrypted);
        CryptographicOperations.ZeroMemory(key);
        CryptographicOperations.ZeroMemory(plaintext);
        CryptographicOperations.ZeroMemory(decrypted);
    }

    [Fact]
    public void Decrypt_RejectsTamperedCiphertextAndWrongAssociatedData()
    {
        var key = _crypto.CreateKey();
        var payload = _crypto.Encrypt("secret"u8, key, "expected");
        var tampered = payload.Ciphertext.ToArray();
        tampered[0] ^= 0x40;

        Assert.Throws<CryptographicException>(() => _crypto.Decrypt(payload with { Ciphertext = tampered }, key, "expected"));
        Assert.Throws<CryptographicException>(() => _crypto.Decrypt(payload, key, "different"));
        CryptographicOperations.ZeroMemory(key);
    }

    [Fact]
    public void Encrypt_UsesUniqueNonces()
    {
        var key = _crypto.CreateKey();
        var nonces = Enumerable.Range(0, 64)
            .Select(_ => Convert.ToHexString(_crypto.Encrypt("same"u8, key, "same").Nonce))
            .ToArray();

        Assert.Equal(nonces.Length, nonces.Distinct(StringComparer.Ordinal).Count());
        CryptographicOperations.ZeroMemory(key);
    }
}
