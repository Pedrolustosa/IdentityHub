using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Dtos;

public record AccessRequestOpening(bool Opened, IReadOnlyList<AccessRequest> Expired);
