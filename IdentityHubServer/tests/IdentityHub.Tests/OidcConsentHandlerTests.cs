using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Features.Oidc.Handler;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class OidcConsentHandlerTests
{
    private readonly Mock<IOidcClientService> clients = new();
    private readonly Mock<IOidcConsentService> consents = new();
    private readonly Mock<IAuditService> audit = new();

    private static readonly OidcClientDto Client = new(
        "id-1", "my-app", "My App", OidcClientType.Public, OidcConsentType.Explicit,
        ["https://app.exemplo.com/cb"], [], ["openid", "profile"]);

    public OidcConsentHandlerTests()
    {
        clients.Setup(service => service.FindByClientIdAsync("my-app", It.IsAny<CancellationToken>())).ReturnsAsync(Client);
    }

    private static AuthorizeRequestDto Request(string redirectUri = "https://app.exemplo.com/cb", string? state = null) =>
        new("my-app", redirectUri, "code", "openid profile", "challenge", "S256", null, state);

    [Fact]
    public async Task Grant_ScopeOutsideAllowed_ReturnsInvalidScope()
    {
        var handler = new GrantConsentCommandHandler(clients.Object, consents.Object, new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

        var result = await handler.HandleAsync(
            new GrantConsentCommand("user-1", "my-app", ["openid", "email"], null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.InvalidScope, result.Code);
        consents.Verify(service => service.GrantAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Grant_AllowedScopes_StoresAuthorization()
    {
        var handler = new GrantConsentCommandHandler(clients.Object, consents.Object, new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

        var result = await handler.HandleAsync(
            new GrantConsentCommand("user-1", "my-app", ["profile", "openid"], null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        consents.Verify(service => service.GrantAsync(
            "user-1", "my-app", It.Is<IReadOnlyCollection<string>>(scopes => scopes.SequenceEqual(new[] { "openid", "profile" })),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Deny_WithState_ReturnsAccessDeniedAndState()
    {
        var result = await new DenyConsentCommandHandler(clients.Object, audit.Object)
            .HandleAsync(new DenyConsentCommand(Request(state: "abc 123"), "user-1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("https://app.exemplo.com/cb?error=access_denied&state=abc%20123", result.Value!.RedirectUrl);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.OidcConsentDenied && entry.Details == "my-app"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Deny_WithoutState_OmitsState()
    {
        var result = await new DenyConsentCommandHandler(clients.Object, audit.Object)
            .HandleAsync(new DenyConsentCommand(Request(), "user-1", null, null), CancellationToken.None);

        Assert.Equal("https://app.exemplo.com/cb?error=access_denied", result.Value!.RedirectUrl);
    }

    [Fact]
    public async Task Deny_UnregisteredRedirectUri_ReturnsInvalidRequest()
    {
        var result = await new DenyConsentCommandHandler(clients.Object, audit.Object)
            .HandleAsync(new DenyConsentCommand(Request("https://evil.exemplo.com/cb"), "user-1", null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.OidcInvalidRequest, result.Code);
    }

    [Fact]
    public async Task RevokeAuthorization_OfAnotherUser_ReturnsNotFound()
    {
        consents.Setup(service => service.RevokeAsync("user-1", "auth-of-user-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync((OidcAuthorizationDto?)null);

        var result = await new RevokeAuthorizationCommandHandler(consents.Object, new FakeAuditedTransaction(audit.Object))
            .HandleAsync(new RevokeAuthorizationCommand("user-1", "auth-of-user-2", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        audit.Verify(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData(null)]
    public async Task AuthorizeInfo_WithoutS256_ReturnsInvalidRequest(string? method)
    {
        var handler = new GetAuthorizeInfoQueryHandler(clients.Object, consents.Object);

        var result = await handler.HandleAsync(
            new Application.Features.Oidc.Query.GetAuthorizeInfoQuery(
                "user-1", Request() with { CodeChallengeMethod = method }),
            CancellationToken.None);

        Assert.Equal(ErrorCodes.OidcInvalidRequest, result.Code);
    }
}
