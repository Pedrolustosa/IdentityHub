using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record RevokeAccessGrantRequest(
    [MaxLength(500)] string? Note = null);
