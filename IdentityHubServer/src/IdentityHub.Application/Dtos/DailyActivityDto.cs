namespace IdentityHub.Application.Dtos;

public record DailyActivityDto(DateOnly Date, int LoginSuccess, int LoginFailed, int Registrations);
