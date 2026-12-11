using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record DashboardRequest([AllowedValues(7, 30, 90)] int Days = 7);
