using IdentityHub.Application.Abstractions;

namespace IdentityHub.Application.Telemetry;

public interface ISecurityMetrics
{
    void RefreshReuseDetected();

    void PrivilegeEscalationBlocked(PrivilegeOperation operation);

    void AccessRequestChanged(AccessRequestEvent change);

    void ApiKeysRevoked(ApiKeyRevocationReason reason, int count);
}
