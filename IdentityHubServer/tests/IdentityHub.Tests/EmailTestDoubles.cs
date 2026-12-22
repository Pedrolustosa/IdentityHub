using System.Collections.Concurrent;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityHub.Tests;

internal sealed class RecordingEmailDispatcher : IEmailDispatcher
{
    private readonly ConcurrentQueue<EmailMessage> messages = new();

    public IReadOnlyList<EmailMessage> Messages => messages.ToList();

    public void Enqueue(EmailMessage message) => messages.Enqueue(message);

    public void Clear() => messages.Clear();
}

internal sealed class ScriptedEmailService(Func<int, CancellationToken, Task> send) : IEmailService
{
    private int calls;

    public int Calls => calls;

    public ConcurrentQueue<(string Kind, string Email)> Sent { get; } = new();

    public Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken) =>
        RunAsync("reset", email, cancellationToken);

    public Task SendEmailConfirmationAsync(
        string email, string userId, string token, string language, CancellationToken cancellationToken) =>
        RunAsync("confirmation", email, cancellationToken);

    public Task SendRegistrationAttemptAsync(string email, string language, CancellationToken cancellationToken) =>
        RunAsync("attempt", email, cancellationToken);

    public Task SendTwoFactorResetAsync(string email, string language, CancellationToken cancellationToken) =>
        RunAsync("two-factor-reset", email, cancellationToken);

    private async Task RunAsync(string kind, string email, CancellationToken cancellationToken)
    {
        var call = Interlocked.Increment(ref calls);
        await send(call, cancellationToken);
        Sent.Enqueue((kind, email));
    }
}

internal sealed class BlockingEmailService : IEmailService
{
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Started => started.Task;

    public Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken) =>
        BlockAsync(cancellationToken);

    public Task SendEmailConfirmationAsync(
        string email, string userId, string token, string language, CancellationToken cancellationToken) =>
        BlockAsync(cancellationToken);

    public Task SendRegistrationAttemptAsync(string email, string language, CancellationToken cancellationToken) =>
        BlockAsync(cancellationToken);

    public Task SendTwoFactorResetAsync(string email, string language, CancellationToken cancellationToken) =>
        BlockAsync(cancellationToken);

    private Task BlockAsync(CancellationToken cancellationToken)
    {
        started.TrySetResult();

        return Task.Delay(Timeout.Infinite, cancellationToken);
    }
}

internal sealed class CountingPasswordHasher : IPasswordHasher<ApplicationUser>
{
    private readonly PasswordHasher<ApplicationUser> inner = new();
    private int hashes;
    private int verifications;

    public int Hashes => hashes;

    public int Verifications => verifications;

    public string HashPassword(ApplicationUser user, string password)
    {
        Interlocked.Increment(ref hashes);
        return inner.HashPassword(user, password);
    }

    public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
    {
        Interlocked.Increment(ref verifications);
        return inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
    }
}
