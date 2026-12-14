using Microsoft.AspNetCore.Identity;

namespace IdentityHub.Infrastructure.Identity;

public class ApplicationRole : IdentityRole
{
    public ApplicationRole()
    {
    }

    public ApplicationRole(string roleName) : base(roleName)
    {
    }

    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public bool IsRequestable { get; set; }
    public int? MaxGrantHours { get; set; }
}
