using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Dtos;

public sealed record IssuedRefreshToken(RefreshToken Entity, string Plaintext);
