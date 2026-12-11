using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record RegenerateRecoveryCodesRequest([Required, RegularExpression(@"^\d{6}$")] string Code);
