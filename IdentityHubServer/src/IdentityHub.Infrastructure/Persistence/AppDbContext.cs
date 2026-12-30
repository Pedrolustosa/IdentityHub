using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace IdentityHub.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, string>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();
    public DbSet<LoginThrottle> LoginThrottles => Set<LoginThrottle>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddInterceptors(AuditImmutabilityInterceptor.Instance);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.FullName).IsRequired().HasMaxLength(150);
            entity.Property(user => user.SearchName).IsRequired().HasMaxLength(150);
            entity.Property(user => user.AvatarFileName).HasMaxLength(100);
            entity.HasIndex(user => user.SearchName);
            entity.Property(user => user.TokenVersion)
                .HasDefaultValue(0)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            entity.Property(user => user.TwoFactorLastStep)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        });

        builder.Entity<ApplicationRole>(entity =>
        {
            entity.Property(role => role.Description).HasMaxLength(200);
        });

        builder.Entity<LoginThrottle>(entity =>
        {
            entity.HasKey(throttle => throttle.Id);
            entity.Property(throttle => throttle.KeyHash).IsRequired().HasMaxLength(LoginThrottle.KeyHashLength);
            entity.HasIndex(throttle => throttle.KeyHash).IsUnique();
            entity.HasIndex(throttle => throttle.UpdatedAt);
        });

        builder.Entity<AccessRequest>(entity =>
        {
            entity.HasKey(request => request.Id);
            entity.Property(request => request.RequesterId).IsRequired().HasMaxLength(450);
            entity.Property(request => request.RequesterEmail).IsRequired().HasMaxLength(256);
            entity.Property(request => request.RoleId).IsRequired().HasMaxLength(450);
            entity.Property(request => request.RoleName).IsRequired().HasMaxLength(256);
            entity.Property(request => request.Reason).IsRequired().HasMaxLength(AccessRequest.ReasonMaxLength);
            entity.Property(request => request.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
            entity.Property(request => request.DeciderId).HasMaxLength(450);
            entity.Property(request => request.DeciderEmail).HasMaxLength(256);
            entity.Property(request => request.DecisionNote).HasMaxLength(AccessRequest.NoteMaxLength);
            entity.HasIndex(request => new { request.RequesterId, request.Status });
            entity.HasIndex(request => new { request.RequesterId, request.RoleId })
                .IsUnique()
                .HasFilter("\"Status\" IN ('Pending', 'Approved')");
            entity.HasIndex(request => new { request.Status, request.GrantExpiresAt });
            entity.HasIndex(request => request.RoleId);
            entity.HasIndex(request => request.CreatedAt);
            entity.HasIndex(request => new { request.Status, request.CreatedAt });
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(request => request.RequesterId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(request => request.DeciderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(permission => new { permission.RoleId, permission.Permission });
            entity.Property(permission => permission.Permission).IsRequired().HasMaxLength(100);
            entity.HasOne<ApplicationRole>()
                .WithMany()
                .HasForeignKey(permission => permission.RoleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.Id);
            entity.Property(token => token.UserId).IsRequired();
            entity.Property(token => token.TokenHash).IsRequired().HasMaxLength(64);
            entity.Property(token => token.UserAgent).HasMaxLength(512);
            entity.Property(token => token.IpAddress).HasMaxLength(64);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.Property(token => token.RevokedAt).IsConcurrencyToken();
            entity.HasIndex(token => new { token.UserId, token.SessionId });
            entity.HasIndex(token => token.SessionId);
            entity.HasIndex(token => token.ExpiresAt);
            entity.HasIndex(token => token.RevokedAt);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(log => log.Id);
            entity.Property(log => log.Action).HasConversion<string>().HasMaxLength(50);
            entity.Property(log => log.ActorUserId).HasMaxLength(450);
            entity.Property(log => log.ActorEmail).HasMaxLength(256);
            entity.Property(log => log.TargetUserId).HasMaxLength(450);
            entity.Property(log => log.TargetEmail).HasMaxLength(256);
            entity.Property(log => log.IpAddress).HasMaxLength(64);
            entity.Property(log => log.UserAgent).HasMaxLength(512);
            entity.Property(log => log.Details).HasMaxLength(1000);
            entity.Property(log => log.PreviousHash).HasMaxLength(64);
            entity.Property(log => log.Hash).HasMaxLength(64);
            entity.Property(log => log.HashKeyId).HasMaxLength(50);
            entity.HasIndex(log => log.Sequence).IsUnique();
            entity.HasIndex(log => log.OccurredAt);
            entity.HasIndex(log => log.Action);
            entity.HasIndex(log => log.ActorEmail);
        });

        builder.Entity<ApiKey>(entity =>
        {
            entity.HasKey(key => key.Id);
            entity.Property(key => key.UserId).IsRequired().HasMaxLength(450);
            entity.Property(key => key.Name).IsRequired().HasMaxLength(80);
            entity.Property(key => key.Prefix).IsRequired().HasMaxLength(16);
            entity.Property(key => key.KeyHash).IsRequired().HasMaxLength(64);
            entity.Property(key => key.Scope).HasConversion<string>().HasMaxLength(20);
            entity.Property(key => key.LastUsedIp).HasMaxLength(64);
            entity.HasIndex(key => key.KeyHash).IsUnique();
            entity.HasIndex(key => key.UserId);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(key => key.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
