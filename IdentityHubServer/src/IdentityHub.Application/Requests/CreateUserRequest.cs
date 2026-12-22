using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record CreateUserRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Phone, MaxLength(30)] string? PhoneNumber,
    [Required, MinLength(8)] string Password,
    [Required, MinLength(1), MaxLength(20)] IReadOnlyList<string> Roles);
