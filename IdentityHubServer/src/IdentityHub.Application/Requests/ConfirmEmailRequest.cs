using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record ConfirmEmailRequest(
    [Required, MaxLength(450)] string UserId,
    [Required, MaxLength(2048)] string Token);
