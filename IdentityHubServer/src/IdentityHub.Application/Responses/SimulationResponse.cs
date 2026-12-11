using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record SimulationResponse(
    IReadOnlyList<ScenarioChangeResultDto> Changes,
    SimulationSummaryDto Summary,
    IReadOnlyList<AffectedUserDto> AffectedUsers,
    int TruncatedCount,
    IReadOnlyList<AccessRiskDto> Risks);
