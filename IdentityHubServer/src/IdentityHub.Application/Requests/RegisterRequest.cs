using System.ComponentModel.DataAnnotations;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Requests;

public record RegisterRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Phone, MaxLength(30)] string? PhoneNumber,
    [Required, MinLength(8)] string Password,
    [Required, MaxLength(256)] string Role = Roles.User,
    [RegularExpression("^(pt|en)$")] string Language = "en");
