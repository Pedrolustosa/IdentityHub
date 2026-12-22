using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record ResetTwoFactorRequest(
    [Required] string Password,
    [RegularExpression("^(pt|en)$")] string Language = "en");
