namespace IdentityHub.Application.Telemetry;

public interface IAuthMetrics
{
    void LoginCompleted(LoginOutcome outcome, TimeSpan duration);

    void RefreshCompleted(RefreshOutcome outcome);

    void AccountLocked();

    void TwoFactorFailed();

    void PasswordChanged(PasswordChangeSource source);
}
