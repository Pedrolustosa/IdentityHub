using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record ApproveAccessRequestRequest(
    [Range(1, 72)] int Hours,
    [MaxLength(500)] string? Note = null);
