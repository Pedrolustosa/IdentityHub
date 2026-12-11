using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.FullName).IsRequired().HasMaxLength(150);
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.Id);
            entity.Property(token => token.UserId).IsRequired();
            entity.Property(token => token.Token).IsRequired().HasMaxLength(200);
            entity.Property(token => token.UserAgent).HasMaxLength(512);
            entity.Property(token => token.IpAddress).HasMaxLength(64);
            entity.HasIndex(token => token.Token).IsUnique();
            entity.HasIndex(token => new { token.UserId, token.SessionId });
        });
    }
}
