using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace OrderManagement.Identity.Application.Auth.Tokens;

/// <summary>Opaque tokens (refresh, reset, activation). The raw value goes to the client once; the server keeps only the hash.</summary>
public static class TokenGenerator
{
    private const int TokenBytes = 32;

    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
