using System.Text.Json;
using IdentityHub.Infrastructure.Audit;

namespace IdentityHub.Tests;

public class AuditMetadataSanitizerTests
{
    [Fact]
    public void Sanitize_Json_RemovesSensitiveKeysAtEveryLevel()
    {
        const string metadata = """
            {"role":"Support","newPassword":"leak","nested":{"AccessToken":"leak","keep":1,"items":[{"client_secret":"leak","ok":true}]},
             "apiKey":"leak","recoveryCodes":["leak"],"Authorization":"leak","keyHash":"leak"}
            """;

        Assert.Equal(
            """{"role":"Support","nested":{"keep":1,"items":[{"ok":true}]}}""", AuditMetadataSanitizer.Sanitize(metadata));
    }

    [Fact]
    public void Sanitize_LongValues_AreCut()
    {
        var json = AuditMetadataSanitizer.Sanitize(JsonSerializer.Serialize(new { note = new string('x', 900) }));

        Assert.Equal(500, JsonDocument.Parse(json!).RootElement.GetProperty("note").GetString()!.Length);
        Assert.Equal(500, AuditMetadataSanitizer.Sanitize(new string('x', 1500))!.Length);
    }

    [Theory]
    [InlineData("Support (4h)")]
    [InlineData("fullName, password")]
    [InlineData("invalid_reset_token")]
    [InlineData("{not json")]
    public void Sanitize_PlainText_IsKept(string metadata)
    {
        Assert.Equal(metadata, AuditMetadataSanitizer.Sanitize(metadata));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Sanitize_Blank_BecomesNull(string? metadata)
    {
        Assert.Null(AuditMetadataSanitizer.Sanitize(metadata));
    }
}
