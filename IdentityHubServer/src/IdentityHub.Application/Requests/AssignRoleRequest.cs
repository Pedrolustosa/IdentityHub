using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record AssignRoleRequest([Required] string Role);
