using System.ComponentModel.DataAnnotations;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Requests;

public record RegisterRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Phone, MaxLength(30)] string? PhoneNumber,
    [Required, MinLength(8)] string Password,
    [EnumDataType(typeof(UserRole))] UserRole Role);
