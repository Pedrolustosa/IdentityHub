using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Features.Oidc.Handler;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class OidcClientCommandHandlerTests
{
    private readonly Mock<IOidcClientService> clients = new();
    private readonly Mock<IAuditService> audit = new();

    private CreateClientCommandHandler CreateHandler() => new(clients.Object, new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    private static CreateClientCommand Command(
        OidcClientType type = OidcClientType.Public,
        IReadOnlyList<string>? redirectUris = null,
        IReadOnlyList<string>? scopes = null) =>
        new("my-app", "My App", type, OidcConsentType.Explicit, redirectUris ?? ["https://app.exemplo.com/cb"], null,
            scopes ?? ["profile"], "admin-1", null, null);

    private void SetupCreate()
    {
        clients.Setup(service => service.CreateAsync(It.IsAny<OidcClientData>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OidcClientData data, string? _, CancellationToken _) => new OidcClientDto(
                "id-1", data.ClientId, data.DisplayName, data.Type, data.ConsentType, data.RedirectUris,
                data.PostLogoutRedirectUris, data.AllowedScopes));
    }

    [Fact]
    public async Task Create_DuplicateClientId_ReturnsClientIdInUse()
    {
        clients.Setup(service => service.FindByClientIdAsync("my-app", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OidcClientDto("id-0", "my-app", "Other", OidcClientType.Public, OidcConsentType.Explicit, [], [], []));

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.ClientIdInUse, result.Code);
        clients.Verify(service => service.CreateAsync(It.IsAny<OidcClientData>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_AlwaysIncludesOpenId()
    {
        SetupCreate();

        var result = await CreateHandler().HandleAsync(Command(scopes: ["email", "profile"]), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(["openid", "profile", "email"], result.Value!.Client.AllowedScopes);
    }

    [Fact]
    public async Task Create_MoreThanTenRedirectUris_IsRejected()
    {
        var uris = Enumerable.Range(0, 11).Select(i => $"https://app.exemplo.com/cb{i}").ToList();

        var result = await CreateHandler().HandleAsync(Command(redirectUris: uris), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.InvalidRedirectUri, result.Code);
    }

    [Fact]
    public async Task Create_UnknownScope_IsRejected()
    {
        var result = await CreateHandler().HandleAsync(Command(scopes: ["admin"]), CancellationToken.None);

        Assert.Equal(ErrorCodes.InvalidScope, result.Code);
    }

    [Fact]
    public async Task Create_PublicClient_HasNoSecret()
    {
        SetupCreate();

        var result = await CreateHandler().HandleAsync(Command(OidcClientType.Public), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.Secret);
        clients.Verify(service => service.CreateAsync(It.IsAny<OidcClientData>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_ConfidentialClient_ReturnsSecretOnce()
    {
        SetupCreate();
        string? stored = null;
        clients.Setup(service => service.CreateAsync(It.IsAny<OidcClientData>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<OidcClientData, string?, CancellationToken>((_, secret, _) => stored = secret)
            .ReturnsAsync(new OidcClientDto("id-1", "my-app", "My App", OidcClientType.Confidential, OidcConsentType.Explicit, [], [], []));

        var result = await CreateHandler().HandleAsync(Command(OidcClientType.Confidential), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value!.Secret);
        Assert.Equal(stored, result.Value.Secret);
        Assert.Equal(64, result.Value.Secret!.Length);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.OidcClientCreated && entry.Details == "my-app"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
