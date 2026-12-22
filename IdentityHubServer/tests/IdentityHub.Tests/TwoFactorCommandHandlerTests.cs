using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Features.TwoFactor.Handler;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class TwoFactorCommandHandlerTests
{
    private const string UserId = "user-1";
    private const string ValidCode = "123456";
    private const string SharedKey = "ABCD EFGH IJKL MNOP";

    private static readonly IReadOnlyList<string> Codes =
        ["AAAAA-11111", "BBBBB-22222", "CCCCC-33333", "DDDDD-44444", "EEEEE-55555", "FFFFF-66666", "GGGGG-77777", "HHHHH-88888"];

    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<ITwoFactorService> twoFactorService = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly List<AuditEntry> recorded = [];

    public TwoFactorCommandHandlerTests()
    {
        twoFactorService.Setup(service => service.VerifyTwoFactorCodeAsync(
                UserId, ValidCode, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        twoFactorService.Setup(service => service.VerifyTwoFactorCodeAsync(
                UserId, "000000", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode));
        credentialService.Setup(service => service.VerifyCurrentPasswordAsync(
                UserId, "Password1", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        credentialService.Setup(service => service.VerifyCurrentPasswordAsync(
                UserId, "wrong", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Invalid password.", ErrorCodes.InvalidPassword));
        twoFactorService.Setup(service => service.VerifyAuthenticatorOrRecoveryAsync(
                UserId, ValidCode, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        twoFactorService.Setup(service => service.VerifyAuthenticatorOrRecoveryAsync(
                UserId, "999999", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode));
        twoFactorService.Setup(service => service.VerifyAuthenticatorOrRecoveryAsync(
                UserId, Codes[0], It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        twoFactorService.Setup(service => service.EnableTwoFactorAsync(UserId)).ReturnsAsync(Codes);
        twoFactorService.Setup(service => service.GenerateRecoveryCodesAsync(UserId)).ReturnsAsync(Codes);
        twoFactorService.Setup(service => service.DisableTwoFactorAsync(UserId)).ReturnsAsync(true);
        twoFactorService.Setup(service => service.ResetAuthenticatorAsync(UserId))
            .ReturnsAsync(new AuthenticatorSetupDto(SharedKey, "otpauth://totp/IdentityHub:test?secret=ABCDEFGHIJKLMNOP"));
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback<AuditEntry, CancellationToken>((entry, _) => recorded.Add(entry))
            .Returns(Task.CompletedTask);
    }

    private void SetEnabled(bool enabled)
    {
        twoFactorService.Setup(service => service.GetTwoFactorStatusAsync(UserId))
            .ReturnsAsync(new TwoFactorStatusDto(enabled, enabled ? 8 : 0));
    }

    private void AssertNoSecretsRecorded()
    {
        foreach (var entry in recorded)
        {
            var text = entry.ToString();
            Assert.DoesNotContain("ABCD", text);
            Assert.DoesNotContain("otpauth", text);
            Assert.DoesNotContain(ValidCode, text);
            Assert.DoesNotContain("Password1", text);
            Assert.All(Codes, code => Assert.DoesNotContain(code, text));
        }
    }

    [Fact]
    public async Task Setup_WhenAlreadyEnabled_ReturnsConflict()
    {
        SetEnabled(true);

        var result = await new SetupTwoFactorCommandHandler(twoFactorService.Object, audit.Object)
            .HandleAsync(new SetupTwoFactorCommand(UserId, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.TwoFactorAlreadyEnabled, result.Code);
        twoFactorService.Verify(service => service.ResetAuthenticatorAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Setup_WhenDisabled_ReturnsKeyAndUri()
    {
        SetEnabled(false);

        var result = await new SetupTwoFactorCommandHandler(twoFactorService.Object, audit.Object)
            .HandleAsync(new SetupTwoFactorCommand(UserId, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(SharedKey, result.Value!.SharedKey);
        Assert.StartsWith("otpauth://totp/", result.Value.OtpAuthUri);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.TwoFactorSetupStarted && !entry.ToString().Contains(SharedKey)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private EnableTwoFactorCommandHandler EnableHandler() => new(twoFactorService.Object, refreshTokens.Object, new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    [Fact]
    public async Task Enable_WithWrongCode_DoesNotEnable()
    {
        SetEnabled(false);

        var result = await EnableHandler().HandleAsync(
            new EnableTwoFactorCommand(UserId, Guid.NewGuid(), "000000", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, result.Code);
        twoFactorService.Verify(service => service.EnableTwoFactorAsync(It.IsAny<string>()), Times.Never);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.False(Assert.Single(recorded).Succeeded);
    }

    [Fact]
    public async Task Enable_WithSession_ReturnsCodesAndRevokesOtherSessions()
    {
        SetEnabled(false);
        var sessionId = Guid.NewGuid();

        var result = await EnableHandler().HandleAsync(
            new EnableTwoFactorCommand(UserId, sessionId, ValidCode, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(8, result.Value!.RecoveryCodes.Count);
        refreshTokens.Verify(repository => repository.RevokeOtherSessionsAsync(UserId, sessionId, It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.RevokeAllForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(AuditAction.TwoFactorEnabled, Assert.Single(recorded).Action);
        AssertNoSecretsRecorded();
    }

    [Fact]
    public async Task Enable_WithoutSession_RevokesAllSessions()
    {
        SetEnabled(false);

        await EnableHandler().HandleAsync(new EnableTwoFactorCommand(UserId, null, ValidCode, null, null), CancellationToken.None);

        refreshTokens.Verify(repository => repository.RevokeAllForUserAsync(UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Enable_WhenAlreadyEnabled_ReturnsConflict()
    {
        SetEnabled(true);

        var result = await EnableHandler().HandleAsync(
            new EnableTwoFactorCommand(UserId, null, ValidCode, null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.TwoFactorAlreadyEnabled, result.Code);
    }

    private DisableTwoFactorCommandHandler DisableHandler() => new(credentialService.Object, twoFactorService.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    [Fact]
    public async Task Disable_WithWrongPassword_DoesNotDisable()
    {
        SetEnabled(true);

        var result = await DisableHandler().HandleAsync(
            new DisableTwoFactorCommand(UserId, null, "wrong", ValidCode, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.InvalidPassword, result.Code);
        twoFactorService.Verify(service => service.DisableTwoFactorAsync(It.IsAny<string>()), Times.Never);
        AssertNoSecretsRecorded();
    }

    [Fact]
    public async Task Disable_WithWrongCode_DoesNotDisable()
    {
        SetEnabled(true);

        var result = await DisableHandler().HandleAsync(
            new DisableTwoFactorCommand(UserId, null, "Password1", "999999", null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, result.Code);
        twoFactorService.Verify(service => service.DisableTwoFactorAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Disable_WithRecoveryCode_DisablesAndRevokesOtherSessions()
    {
        SetEnabled(true);
        var sessionId = Guid.NewGuid();

        var result = await DisableHandler().HandleAsync(
            new DisableTwoFactorCommand(UserId, sessionId, "Password1", Codes[0], null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        twoFactorService.Verify(service => service.DisableTwoFactorAsync(UserId), Times.Once);
        refreshTokens.Verify(repository => repository.RevokeOtherSessionsAsync(UserId, sessionId, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(AuditAction.TwoFactorDisabled, Assert.Single(recorded).Action);
        AssertNoSecretsRecorded();
    }

    [Fact]
    public async Task Disable_WithoutSession_RevokesAllSessions()
    {
        SetEnabled(true);

        await DisableHandler().HandleAsync(
            new DisableTwoFactorCommand(UserId, null, "Password1", ValidCode, null, null), CancellationToken.None);

        refreshTokens.Verify(repository => repository.RevokeAllForUserAsync(UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Regenerate_WithValidCode_ReturnsNewCodesWithoutRecordingThem()
    {
        SetEnabled(true);
        var sessionId = Guid.NewGuid();

        var result = await new RegenerateRecoveryCodesCommandHandler(twoFactorService.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new RegenerateRecoveryCodesCommand(UserId, sessionId, ValidCode, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(Codes, result.Value!.RecoveryCodes);
        refreshTokens.Verify(repository => repository.RevokeOtherSessionsAsync(UserId, sessionId, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(AuditAction.TwoFactorRecoveryCodesRegenerated, Assert.Single(recorded).Action);
        AssertNoSecretsRecorded();
    }

    [Fact]
    public async Task Regenerate_WithWrongCode_KeepsOldCodes()
    {
        SetEnabled(true);

        var result = await new RegenerateRecoveryCodesCommandHandler(twoFactorService.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new RegenerateRecoveryCodesCommand(UserId, null, "000000", null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, result.Code);
        twoFactorService.Verify(service => service.GenerateRecoveryCodesAsync(It.IsAny<string>()), Times.Never);
    }
}
