using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record LogoutRequest([Required] string RefreshToken);
