using System.ComponentModel.DataAnnotations;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Requests;

public record ListUsersRequest(
    [MaxLength(100)] string? Search = null,
    [EnumDataType(typeof(UserRole))] UserRole? Role = null,
    bool? IsActive = null,
    [Range(1, int.MaxValue)] int Page = 1,
    [Range(1, 50)] int PageSize = 10);
