namespace IdentityHub.Application.Dtos;

public record EffectivePermissionDto(
    string Permission,
    IReadOnlyList<string> Sources,
    bool Implicit,
    IReadOnlyList<TemporaryGrantDto>? TemporarySources = null);
