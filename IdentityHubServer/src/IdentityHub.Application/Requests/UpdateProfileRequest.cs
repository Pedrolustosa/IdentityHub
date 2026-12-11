using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record UpdateProfileRequest(
    [Required, MaxLength(150)] string FullName,
    [Phone, MaxLength(30)] string? PhoneNumber,
    string? CurrentPassword,
    [MinLength(8)] string? NewPassword);
