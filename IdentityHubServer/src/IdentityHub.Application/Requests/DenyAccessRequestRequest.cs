using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record DenyAccessRequestRequest(
    [Required, StringLength(500, MinimumLength = 3)] string Note);
