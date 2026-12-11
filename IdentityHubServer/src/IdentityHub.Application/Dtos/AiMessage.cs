using System.Text.Json;

namespace IdentityHub.Application.Dtos;

public record AiMessage(string Role, JsonElement Content)
{
    public static AiMessage FromText(string role, string text)
    {
        return new AiMessage(role, JsonSerializer.SerializeToElement(text));
    }
}
