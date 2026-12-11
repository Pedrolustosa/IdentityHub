using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record CheckAccessResponse(
    bool Allowed, string Decision, IReadOnlyList<AccessTraceStepDto> Trace, IReadOnlyList<string> GrantableBy);
