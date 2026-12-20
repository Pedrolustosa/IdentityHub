using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record RegistrationOutcome(UserDto? User, MessageResponse? Pending)
{
    public static RegistrationOutcome Created(UserDto user) => new(user, null);

    public static RegistrationOutcome Accepted(string message) => new(null, new MessageResponse(message));
}
