using IdentityHub.Application.Common.Access;

namespace IdentityHub.Application.Features.Access.Query;

public record GetEffectiveAccessQuery(string UserId);

public record CheckAccessQuery(string UserId, string Permission);

public record ListPermissionHoldersQuery(string Permission, int Page, int PageSize);

public record SimulateAccessQuery(IReadOnlyList<ScenarioChange> Changes, string ActorUserId, bool ActorIsAdmin);

public record ExplainAccessQuery(string Language, CheckAccessQuery? Check, SimulateAccessQuery? Simulate);
