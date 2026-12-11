using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record RefreshTokenRequest([Required] string RefreshToken);
