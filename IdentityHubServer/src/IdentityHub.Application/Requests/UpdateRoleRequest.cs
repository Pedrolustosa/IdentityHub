using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record UpdateRoleRequest(
    [Required, StringLength(50, MinimumLength = 3), RegularExpression(@"^[\p{L}\p{N}_-]+(?: [\p{L}\p{N}_-]+)*$")] string Name,
    [MaxLength(200)] string? Description = null,
    bool IsRequestable = false,
    [Range(1, 72)] int? MaxGrantHours = null);
