using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Dashboard.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[HasPermission(Permissions.DashboardRead)]
[Route("api/admin/dashboard")]
public class AdminDashboardController(
    IQueryHandler<GetDashboardQuery, DashboardResponse> getDashboard) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Get the admin dashboard")]
    [ProducesResponseType<DashboardResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] DashboardRequest request, CancellationToken cancellationToken)
    {
        var result = await getDashboard.HandleAsync(new GetDashboardQuery(request.Days), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
