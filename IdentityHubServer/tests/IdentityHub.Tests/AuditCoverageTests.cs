using System.Reflection;
using IdentityHub.Api.Controllers;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.AccessRequest.Handler;
using IdentityHub.Application.Features.ApiKey.Handler;
using IdentityHub.Application.Features.Assistant.Handler;
using IdentityHub.Application.Features.Audit.Handler;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Application.Features.Oidc.Handler;
using IdentityHub.Application.Features.Operations.Handler;
using IdentityHub.Application.Features.Role.Handler;
using IdentityHub.Application.Features.Session.Handler;
using IdentityHub.Application.Features.TwoFactor.Handler;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace IdentityHub.Tests;

public class AuditCoverageTests
{
    private static readonly string[] WriteMethods = ["POST", "PUT", "PATCH", "DELETE"];

    private static readonly Dictionary<string, Coverage> Table = new()
    {
        ["AccessController.Check"] = Coverage.Exempt("Read only: evaluates a permission and changes nothing."),
        ["AccessController.Simulate"] = Coverage.Exempt("Read only: simulates a change in memory."),
        ["AccessController.Explain"] = Coverage.Exempt("Read only: describes the result of a check or a simulation."),
        ["AccessRequestsController.Create"] = Coverage.By<CreateAccessRequestCommandHandler>(AuditAction.AccessRequested),
        ["AccessRequestsController.Cancel"] = Coverage.By<CancelAccessRequestCommandHandler>(AuditAction.AccessCancelled),
        ["AccessRequestsController.Approve"] = Coverage.By<ApproveAccessRequestCommandHandler>(AuditAction.AccessApproved),
        ["AccessRequestsController.Deny"] = Coverage.By<DenyAccessRequestCommandHandler>(AuditAction.AccessDenied),
        ["AccessRequestsController.Revoke"] = Coverage.By<RevokeAccessGrantCommandHandler>(AuditAction.AccessRevoked),
        ["AdminOperationsController.StartBackup"] = Coverage.By<StartBackupCommandHandler>(AuditAction.BackupStarted),
        ["AdminOperationsController.RevokeAllSessions"] =
            Coverage.By<RevokeAllSessionsCommandHandler>(AuditAction.AllSessionsRevoked, AuditAction.ApiKeysRevoked),
        ["ApiKeysController.Create"] = Coverage.By<CreateApiKeyCommandHandler>(AuditAction.ApiKeyCreated),
        ["ApiKeysController.Revoke"] = Coverage.By<RevokeApiKeyCommandHandler>(AuditAction.ApiKeyRevoked),
        ["AssistantController.Chat"] =
            Coverage.By<AssistantChatCommandHandler>(AuditAction.AssistantQuery, AuditAction.AssistantToolDenied),
        ["AuditLogsController.Verify"] = Coverage.By<VerifyAuditCommandHandler>(AuditAction.AuditVerified),
        ["AuthController.Register"] =
            Coverage.By<RegisterCommandHandler>(AuditAction.Register, AuditAction.RegistrationAttemptExistingEmail),
        ["AuthController.ConfirmEmail"] = Coverage.By<ConfirmEmailCommandHandler>(AuditAction.EmailConfirmed),
        ["AuthController.ResendConfirmation"] =
            Coverage.Exempt("Only queues a confirmation email; the confirmation itself is audited."),
        ["AuthController.Login"] = Coverage.By<LoginCommandHandler>(AuditAction.LoginSuccess, AuditAction.LoginFailed),
        ["AuthController.LoginTwoFactor"] =
            Coverage.By<TwoFactorLoginCommandHandler>(AuditAction.LoginSuccess, AuditAction.TwoFactorLoginFailed),
        ["AuthController.RefreshToken"] = Coverage.By<RefreshTokenCommandHandler>(AuditAction.TokenRefreshed),
        ["AuthController.ChangePassword"] = Coverage.By<ChangePasswordCommandHandler>(
            AuditAction.PasswordChanged, AuditAction.ApiKeysRevoked),
        ["AuthController.Logout"] = Coverage.By<LogoutCommandHandler>(AuditAction.Logout),
        ["AuthController.ForgotPassword"] = Coverage.By<ForgotPasswordCommandHandler>(AuditAction.PasswordResetRequested),
        ["AuthController.ResetPassword"] = Coverage.By<ResetPasswordCommandHandler>(
            AuditAction.PasswordReset, AuditAction.ApiKeysRevoked),
        ["ConnectController.Authorize"] = Coverage.Exempt("OpenID Connect protocol: the consent is audited when it is granted."),
        ["ConnectController.Exchange"] = Coverage.Exempt("OpenID Connect protocol: issued tokens are stored by OpenIddict."),
        ["ConnectController.UserInfo"] = Coverage.Exempt("OpenID Connect protocol: read only."),
        ["ConnectController.Logout"] = Coverage.Exempt("OpenID Connect protocol: only clears the provider cookie."),
        ["OidcClientsController.Create"] = Coverage.By<CreateClientCommandHandler>(AuditAction.OidcClientCreated),
        ["OidcClientsController.Update"] = Coverage.By<UpdateClientCommandHandler>(AuditAction.OidcClientUpdated),
        ["OidcClientsController.RotateSecret"] =
            Coverage.By<RotateClientSecretCommandHandler>(AuditAction.OidcClientSecretRotated),
        ["OidcClientsController.Delete"] = Coverage.By<DeleteClientCommandHandler>(AuditAction.OidcClientDeleted),
        ["OidcConsentController.Grant"] = Coverage.By<GrantConsentCommandHandler>(AuditAction.OidcConsentGranted),
        ["OidcConsentController.Deny"] = Coverage.By<DenyConsentCommandHandler>(AuditAction.OidcConsentDenied),
        ["OidcConsentController.Revoke"] = Coverage.By<RevokeAuthorizationCommandHandler>(AuditAction.OidcConsentRevoked),
        ["OidcKeysController.Rotate"] = Coverage.By<RotateOidcKeysCommandHandler>(AuditAction.OidcKeysRotated),
        ["OidcSessionController.Create"] = Coverage.Exempt("Copies the already audited sign-in to the provider cookie."),
        ["OidcSessionController.Delete"] = Coverage.Exempt("Only clears the provider cookie."),
        ["RolesController.Create"] = Coverage.By<CreateRoleCommandHandler>(AuditAction.RoleCreated),
        ["RolesController.Update"] = Coverage.By<UpdateRoleCommandHandler>(AuditAction.RoleUpdated),
        ["RolesController.SetPermissions"] =
            Coverage.By<SetRolePermissionsCommandHandler>(AuditAction.RolePermissionsChanged),
        ["RolesController.Delete"] = Coverage.By<DeleteRoleCommandHandler>(AuditAction.RoleDeleted),
        ["SessionsController.RevokeOthers"] = Coverage.By<RevokeOtherSessionsCommandHandler>(AuditAction.OtherSessionsRevoked),
        ["SessionsController.Revoke"] = Coverage.By<RevokeSessionCommandHandler>(AuditAction.SessionRevoked),
        ["TwoFactorController.Setup"] = Coverage.By<SetupTwoFactorCommandHandler>(AuditAction.TwoFactorSetupStarted),
        ["TwoFactorController.Enable"] = Coverage.By<EnableTwoFactorCommandHandler>(AuditAction.TwoFactorEnabled),
        ["TwoFactorController.Disable"] = Coverage.By<DisableTwoFactorCommandHandler>(AuditAction.TwoFactorDisabled),
        ["TwoFactorController.RegenerateRecoveryCodes"] =
            Coverage.By<RegenerateRecoveryCodesCommandHandler>(AuditAction.TwoFactorRecoveryCodesRegenerated),
        ["UsersController.Create"] = Coverage.By<CreateUserCommandHandler>(AuditAction.UserCreatedByAdmin),
        ["UsersController.ResetTwoFactor"] = Coverage.By<ResetTwoFactorCommandHandler>(
            AuditAction.UserTwoFactorReset, AuditAction.ApiKeysRevoked),
        ["UsersController.UpdateMe"] = Coverage.By<UpdateProfileCommandHandler>(AuditAction.ProfileUpdated),
        ["UsersController.UpdateStatus"] =
            Coverage.By<SetUserStatusCommandHandler>(
                AuditAction.UserActivated, AuditAction.UserDeactivated, AuditAction.ApiKeysRevoked),
        ["UsersController.AssignRole"] = Coverage.By<AssignRoleCommandHandler>(AuditAction.RoleAssigned),
        ["UsersController.RemoveRole"] = Coverage.By<RemoveRoleCommandHandler>(AuditAction.RoleRemoved),
        ["UsersController.UploadAvatar"] = Coverage.By<UploadAvatarCommandHandler>(AuditAction.AvatarUpdated),
        ["UsersController.RemoveAvatar"] = Coverage.By<RemoveAvatarCommandHandler>(AuditAction.AvatarRemoved)
    };

    private static readonly AuditAction[] WrittenOutsideControllers =
    [
        AuditAction.AdminBootstrapCreated,
        AuditAction.AccessExpired,
        AuditAction.TokenRejected,
        AuditAction.PrivilegeEscalationBlocked,
        AuditAction.AdminAccountProtected,
        AuditAction.PasswordVerificationFailed,
        AuditAction.TwoFactorVerificationFailed,
        AuditAction.AccountLocked,
        AuditAction.RefreshTokenReuseDetected,
        AuditAction.PublicRoleProtected,
        AuditAction.LoginBlocked,
        AuditAction.TotpKeyUnreadable
    ];

    private static IEnumerable<string> WriteActions() => typeof(AuditLogsController).Assembly.GetTypes()
        .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
        .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        .Where(method => method.GetCustomAttributes<HttpMethodAttribute>()
            .SelectMany(attribute => attribute.HttpMethods)
            .Any(WriteMethods.Contains))
        .Select(method => $"{method.DeclaringType!.Name}.{method.Name}");

    private static bool DependsOn<TService>(Type type) =>
        type.GetConstructors().Any(item => item.GetParameters().Any(parameter => parameter.ParameterType == typeof(TService)));

    [Fact]
    public void EveryWriteAction_HasAnEventOrAJustifiedExemption()
    {
        Assert.Equal(WriteActions().Order(StringComparer.Ordinal), Table.Keys.Order(StringComparer.Ordinal));
        Assert.All(Table.Values, coverage => Assert.True(coverage.Actions.Length > 0 || coverage.Exemption?.Length > 20));
    }

    [Fact]
    public void EveryEvent_IsClassifiedAndWrittenSomewhere()
    {
        var all = Enum.GetValues<AuditAction>();

        Assert.Equal(all.Order(), AuditActionCatalog.Criticality.Keys.Order());
        Assert.Equal(
            all.Order(),
            Table.Values.SelectMany(coverage => coverage.Actions).Concat(WrittenOutsideControllers).Distinct().Order());
    }

    [Fact]
    public void CriticalEvents_AreWrittenOnlyThroughTheAuditedTransaction()
    {
        foreach (var (action, coverage) in Table.Where(row => row.Value.Handler is not null))
        {
            var critical = coverage.Actions.Select(item => item.GetCriticality()).Distinct().Single()
                == AuditCriticality.Critical;

            Assert.True(DependsOn<IAuditedTransaction>(coverage.Handler!) == critical, action);
            Assert.True(DependsOn<IAuditService>(coverage.Handler!) != critical, action);
        }
    }

    [Fact]
    public void AuditService_IsUsedOnlyByKnownBestEffortWriters()
    {
        var bestEffort = Table.Values.Select(coverage => coverage.Handler).OfType<Type>()
            .Where(type => !DependsOn<IAuditedTransaction>(type))
            .Append(typeof(AuditFailureRecorder))
            .Append(typeof(PrivilegePolicy))
            .Append(typeof(IdentityService));

        var actual = new[] { typeof(IAuditService), typeof(AuditService), typeof(AuditLogsController) }
            .SelectMany(type => type.Assembly.GetTypes())
            .Where(DependsOn<IAuditService>);

        Assert.Equal(bestEffort.Select(type => type.Name).Order(), actual.Select(type => type.Name).Order());
    }

    private sealed record Coverage(Type? Handler, AuditAction[] Actions, string? Exemption)
    {
        public static Coverage By<THandler>(params AuditAction[] actions) => new(typeof(THandler), actions, null);

        public static Coverage Exempt(string reason) => new(null, [], reason);
    }
}
