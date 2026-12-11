using System.Text;
using IdentityHub.Application.Common;

namespace IdentityHub.Tests;

public class AvatarValidatorTests
{
    private const long MaxBytes = 2097152;

    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    public static readonly byte[] Webp = [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBP"u8];

    [Theory]
    [InlineData("jpeg", "image/jpeg", ".jpg")]
    [InlineData("png", "image/png", ".png")]
    [InlineData("webp", "image/webp", ".webp")]
    public void Validate_SupportedImage_ReturnsDetectedType(string kind, string contentType, string extension)
    {
        var header = kind switch
        {
            "jpeg" => Jpeg,
            "png" => Png,
            _ => Webp
        };

        var result = AvatarValidator.Validate(header, 1024, MaxBytes);

        Assert.True(result.IsValid);
        Assert.Equal(contentType, result.ContentType);
        Assert.Equal(extension, result.Extension);
        Assert.Null(result.ErrorCode);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")]
    [InlineData("GIF89a......")]
    [InlineData("just a plain text file named photo.jpg")]
    public void Validate_UnsupportedContent_ReturnsInvalidType(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);

        var result = AvatarValidator.Validate(bytes.AsSpan(0, Math.Min(bytes.Length, AvatarValidator.HeaderLength)), bytes.Length, MaxBytes);

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.AvatarInvalidType, result.ErrorCode);
    }

    [Fact]
    public void Validate_Empty_ReturnsEmpty()
    {
        var result = AvatarValidator.Validate([], 0, MaxBytes);

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.AvatarEmpty, result.ErrorCode);
    }

    [Fact]
    public void Validate_OverLimit_ReturnsTooLarge()
    {
        var result = AvatarValidator.Validate(Png, MaxBytes + 1, MaxBytes);

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.AvatarTooLarge, result.ErrorCode);
    }

    [Theory]
    [InlineData("a.jpg", "image/jpeg")]
    [InlineData("a.png", "image/png")]
    [InlineData("a.webp", "image/webp")]
    [InlineData("a.svg", null)]
    public void ContentTypeFromFileName_MapsOnlySupportedTypes(string fileName, string? expected)
    {
        Assert.Equal(expected, AvatarValidator.ContentTypeFromFileName(fileName));
    }
}
