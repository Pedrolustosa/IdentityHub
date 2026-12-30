using IdentityHub.Application.Common;
using Microsoft.AspNetCore.Identity;

namespace IdentityHub.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    private string fullName = string.Empty;

    public string FullName
    {
        get => fullName;
        set
        {
            fullName = value;
            SearchName = SearchText.Normalize(value);
        }
    }

    public string SearchName { get; private set; } = string.Empty;
    public string? AvatarFileName { get; set; }
    public DateTime? AvatarUpdatedAt { get; set; }
    public bool MustChangePassword { get; set; }
    public int TokenVersion { get; set; }
    public long? TwoFactorLastStep { get; set; }
}
