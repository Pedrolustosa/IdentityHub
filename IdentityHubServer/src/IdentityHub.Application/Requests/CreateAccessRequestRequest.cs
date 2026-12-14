using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record CreateAccessRequestRequest(
    [Required, MaxLength(450)] string RoleId,
    [Range(1, 72)] int Hours,
    [Required, StringLength(500, MinimumLength = 10)] string Reason);
