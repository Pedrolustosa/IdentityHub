using System.ComponentModel.DataAnnotations;
using IdentityHub.Application.Common;

namespace IdentityHub.Application.Requests;

public record ListAccessRequestsRequest(
    [RegularExpression("^(Pending|Approved|Denied|Cancelled|Expired|Revoked|Active|History)$")] string? Status = null,
    [MaxLength(100)] string? Search = null,
    [MaxLength(450)] string? RoleId = null,
    [Range(1, Paging.MaxPage)] int Page = 1,
    [Range(1, 50)] int PageSize = 10);
