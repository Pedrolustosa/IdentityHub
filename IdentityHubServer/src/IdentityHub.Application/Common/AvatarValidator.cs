namespace IdentityHub.Application.Common;

public record AvatarValidationResult(bool IsValid, string? ContentType, string? Extension, string? ErrorCode);

public static class AvatarValidator
{
    public const int HeaderLength = 12;

    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] RiffSignature = "RIFF"u8.ToArray();
    private static readonly byte[] WebpSignature = "WEBP"u8.ToArray();

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    public static AvatarValidationResult Validate(ReadOnlySpan<byte> header, long length, long maxBytes)
    {
        if (length <= 0 || header.IsEmpty)
        {
            return Invalid(ErrorCodes.AvatarEmpty);
        }

        if (length > maxBytes)
        {
            return Invalid(ErrorCodes.AvatarTooLarge);
        }

        if (header.StartsWith(JpegSignature))
        {
            return Valid(".jpg");
        }

        if (header.StartsWith(PngSignature))
        {
            return Valid(".png");
        }

        if (header.Length >= HeaderLength && header[..4].SequenceEqual(RiffSignature) && header[8..12].SequenceEqual(WebpSignature))
        {
            return Valid(".webp");
        }

        return Invalid(ErrorCodes.AvatarInvalidType);
    }

    public static string? ContentTypeFromFileName(string fileName) =>
        ContentTypes.TryGetValue(Path.GetExtension(fileName), out var contentType) ? contentType : null;

    private static AvatarValidationResult Valid(string extension) => new(true, ContentTypes[extension], extension, null);

    private static AvatarValidationResult Invalid(string code) => new(false, null, null, code);
}
