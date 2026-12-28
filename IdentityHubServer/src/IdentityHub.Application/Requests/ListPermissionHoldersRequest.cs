using System.ComponentModel.DataAnnotations;
using IdentityHub.Application.Common;

namespace IdentityHub.Application.Requests;

public record ListPermissionHoldersRequest([Range(1, Paging.MaxPage)] int Page = 1, [Range(1, 100)] int PageSize = 20);
