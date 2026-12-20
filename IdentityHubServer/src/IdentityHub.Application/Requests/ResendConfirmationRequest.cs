using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record ResendConfirmationRequest(
    [Required, EmailAddress] string Email,
    [RegularExpression("^(pt|en)$")] string Language = "en");
