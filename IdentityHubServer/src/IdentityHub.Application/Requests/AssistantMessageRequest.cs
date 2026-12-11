using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record AssistantMessageRequest(
    [Required, RegularExpression("^(user|assistant)$")] string Role,
    [Required, MaxLength(2000)] string Content);
