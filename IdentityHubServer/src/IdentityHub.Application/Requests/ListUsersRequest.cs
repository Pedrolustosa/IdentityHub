using System.ComponentModel.DataAnnotations;
using IdentityHub.Application.Common;

namespace IdentityHub.Application.Requests;

public record ListUsersRequest(
    [MaxLength(100)] string? Search = null,
    [MaxLength(256)] string? Role = null,
    bool? IsActive = null,
    [Range(1, Paging.MaxPage)] int Page = 1,
    [Range(1, 50)] int PageSize = 10);
