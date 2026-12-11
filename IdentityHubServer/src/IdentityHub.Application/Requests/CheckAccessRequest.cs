using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record CheckAccessRequest([Required, MaxLength(450)] string UserId, [Required, MaxLength(100)] string Permission);
