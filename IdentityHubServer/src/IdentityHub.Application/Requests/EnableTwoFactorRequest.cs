using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record EnableTwoFactorRequest([Required, RegularExpression(@"^\d{6}$")] string Code);
