namespace IdentityHub.Application.Telemetry;

public interface ISecurityMetrics
{
    void RefreshReuseDetected();

    void PrivilegeEscalationBlocked(PrivilegeOperation operation);

    void AccessRequestChanged(AccessRequestEvent change);
}
