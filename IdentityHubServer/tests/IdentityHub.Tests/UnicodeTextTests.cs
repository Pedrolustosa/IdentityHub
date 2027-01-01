using IdentityHub.Application.Common;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Access.Handler;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Domain.Constants;
using Moq;
using static IdentityHub.Tests.AccessTestData;

namespace IdentityHub.Tests;

public class UnicodeTextTests
{
    public static TheoryData<string> Hostile =>
    [
        "a\uFFFEb",
        "\uFFFF",
        "\uFDD0",
        "\uFDEF",
        "\uDBFF\uDFFE",
        "a\u0000b",
        "a\u001Fb",
        "a\u0085b",
    ];

    public static TheoryData<string> Valid =>
    [
        "José da Silva",
        "x\uD83D\uDE00y",
        "你好世界",
        "مرحبا بالعالم",
        "A\u0302ngela",
        "line one\nline two\tcol",
        "",
    ];

    [Theory]
    [MemberData(nameof(Hostile))]
    public void IsWellFormed_RejectsHostileText(string value)
    {
        Assert.False(UnicodeText.IsWellFormed(value));
    }

    [Theory]
    [MemberData(nameof(Valid))]
    public void IsWellFormed_AcceptsLegitimateText(string value)
    {
        Assert.True(UnicodeText.IsWellFormed(value));
    }

    [Fact]
    public void IsWellFormed_AcceptsNull()
    {
        Assert.True(UnicodeText.IsWellFormed(null));
    }

    [Fact]
    public void LoneSurrogates_AreRejectedSanitizedAndNeverThrow()
    {
        var loneHigh = "a" + (char)0xD800 + "b";
        var loneLow = "a" + (char)0xDC00 + "b";
        var orphanHigh = "x" + (char)0xDBFF;

        foreach (var value in new[] { loneHigh, loneLow, orphanHigh })
        {
            Assert.False(UnicodeText.IsWellFormed(value));
            Assert.True(UnicodeText.IsWellFormed(UnicodeText.Sanitize(value)));
            Assert.Null(Record.Exception(() => SearchText.Normalize(value)));
        }

        Assert.Equal("ab", UnicodeText.Sanitize(loneHigh));
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public void Sanitize_ProducesWellFormedText(string value)
    {
        var cleaned = UnicodeText.Sanitize(value);

        Assert.True(UnicodeText.IsWellFormed(cleaned));
    }

    [Theory]
    [MemberData(nameof(Valid))]
    public void Sanitize_LeavesLegitimateTextUnchanged(string value)
    {
        Assert.Equal(value, UnicodeText.Sanitize(value));
    }

    [Fact]
    public void Sanitize_DropsOnlyTheOffendingCharacters()
    {
        Assert.Equal("ab", UnicodeText.Sanitize("a\uFFFEb"));
        Assert.Equal("José", UnicodeText.Sanitize("Jos\uD800é"));
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public void Normalize_NeverThrowsOnHostileText(string value)
    {
        var exception = Record.Exception(() => SearchText.Normalize(value));

        Assert.Null(exception);
    }

    [Fact]
    public void Normalize_StripsMalformedAndKeepsSearchable()
    {
        Assert.Equal("ab", SearchText.Normalize("a\uFFFEb"));
        Assert.Equal("angela", SearchText.Normalize("\uFFFE\u00C2ngela"));
    }

    [Fact]
    public async Task ListPermissionHolders_OrdersLegacyHostileNameWithoutThrowing()
    {
        var reader = new Mock<IAccessSnapshotReader>();
        var hostile = User("hostile", Support) with { FullName = "a\uFFFEb" };
        var plain = User("plain", Support) with { FullName = "Ana" };

        reader.Setup(item => item.LoadRolesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DefaultRoles());
        reader
            .Setup(item => item.ListPermissionCandidateIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["hostile", "plain"]);
        reader
            .Setup(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([hostile, plain]);

        var result = await new ListPermissionHoldersQueryHandler(reader.Object)
            .HandleAsync(new ListPermissionHoldersQuery(Permissions.UsersRead, 1, 20), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Items.Count);
    }
}
