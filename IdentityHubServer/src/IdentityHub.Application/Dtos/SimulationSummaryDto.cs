namespace IdentityHub.Application.Dtos;

public record SimulationSummaryDto(int AffectedUsers, int UsersGainingAccess, int UsersLosingAccess, int RejectedChanges);
