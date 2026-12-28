using Microsoft.AspNetCore.Identity;

namespace IdentityHub.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public string? AvatarFileName { get; set; }
    public DateTime? AvatarUpdatedAt { get; set; }
    public bool MustChangePassword { get; set; }
    public int TokenVersion { get; set; }
    public long? TwoFactorLastStep { get; set; }
}
