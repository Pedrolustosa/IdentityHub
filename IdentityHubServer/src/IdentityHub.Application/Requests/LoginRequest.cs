using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);
