using IdentityHub.Application.Common;

namespace IdentityHub.Tests;

public class RedirectUriValidatorTests
{
    [Theory]
    [InlineData("https://app.exemplo.com/cb")]
    [InlineData("http://localhost:5173/cb")]
    [InlineData("http://127.0.0.1:8080/callback")]
    public void IsValid_AcceptsAllowedUris(string uri)
    {
        Assert.True(RedirectUriValidator.IsValid(uri));
    }

    [Theory]
    [InlineData("http://app.exemplo.com/cb")]
    [InlineData("https://app.exemplo.com/cb#fragment")]
    [InlineData("https://*.exemplo.com/cb")]
    [InlineData("https://app.exemplo.com/*")]
    [InlineData("/cb")]
    [InlineData("cb")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://app.exemplo.com/cb")]
    [InlineData("")]
    public void IsValid_RejectsUnsafeUris(string uri)
    {
        Assert.False(RedirectUriValidator.IsValid(uri));
    }

    [Fact]
    public void IsValidList_RejectsDuplicatesAndLimits()
    {
        Assert.False(RedirectUriValidator.IsValidList(["https://a.com/cb", "https://a.com/cb"], 1, 10));
        Assert.False(RedirectUriValidator.IsValidList([], 1, 10));
        Assert.False(RedirectUriValidator.IsValidList(Enumerable.Range(0, 11).Select(i => $"https://a.com/{i}").ToList(), 1, 10));
        Assert.True(RedirectUriValidator.IsValidList([], 0, 10));
    }
}
