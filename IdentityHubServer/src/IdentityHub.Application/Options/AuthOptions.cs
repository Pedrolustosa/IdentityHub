namespace IdentityHub.Application.Options;

public class AuthOptions
{
    public const string SectionName = "Auth";

    public int RefreshTokenReuseGraceSeconds { get; set; } = 10;
}
