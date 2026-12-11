using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record DisableTwoFactorRequest(
    [Required] string Password,
    [Required, MaxLength(32)] string Code);
