using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record SimulateRequest([Required, MinLength(1), MaxLength(20)] IReadOnlyList<ScenarioChangeRequest> Changes);
