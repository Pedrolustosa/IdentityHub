using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace IdentityHub.Infrastructure.Security;

public static class TotpValidator
{
    public const int StepSeconds = 30;
    public const int ToleranceSteps = 1;

    private const int Digits = 6;
    private const int Modulus = 1_000_000;
    private const int BitsPerCharacter = 5;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static long? FindStep(string? base32Key, string code, DateTimeOffset now)
    {
        if (code.Length != Digits || !code.All(char.IsAsciiDigit) || DecodeKey(base32Key) is not { Length: > 0 } key)
        {
            return null;
        }

        var received = Encoding.ASCII.GetBytes(code);
        var current = now.ToUnixTimeSeconds() / StepSeconds;
        long? matched = null;

        for (var step = current - ToleranceSteps; step <= current + ToleranceSteps; step++)
        {
            if (CryptographicOperations.FixedTimeEquals(ComputeCode(key, step), received))
            {
                matched = step;
            }
        }

        return matched;
    }

    private static byte[] ComputeCode(byte[] key, long step)
    {
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(key, counter, hash);

        var offset = hash[^1] & 0x0f;
        var value = BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & int.MaxValue;

        return Encoding.ASCII.GetBytes((value % Modulus).ToString("D6", CultureInfo.InvariantCulture));
    }

    private static byte[]? DecodeKey(string? base32Key)
    {
        if (base32Key is null)
        {
            return null;
        }

        var characters = base32Key.TrimEnd('=').ToUpperInvariant();
        var key = new byte[characters.Length * BitsPerCharacter / 8];
        var buffer = 0;
        var bits = 0;
        var index = 0;

        foreach (var character in characters)
        {
            var value = Alphabet.IndexOf(character, StringComparison.Ordinal);

            if (value < 0)
            {
                return null;
            }

            buffer = ((buffer << BitsPerCharacter) | value) & 0xfff;
            bits += BitsPerCharacter;

            if (bits >= 8)
            {
                bits -= 8;
                key[index++] = (byte)(buffer >> bits);
            }
        }

        return key;
    }
}
