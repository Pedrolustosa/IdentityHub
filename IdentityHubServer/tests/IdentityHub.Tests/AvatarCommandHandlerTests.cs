using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Features.Users.Query;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;
using Moq;

namespace IdentityHub.Tests;

public class AvatarCommandHandlerTests
{
    private const long MaxBytes = 2097152;
    private static readonly DateTime Now = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IProfileService> profileService = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly FakeFileStorage storage = new();
    private readonly CapturingLoggerProvider logs = new();

    private UploadAvatarCommandHandler CreateUploadHandler() =>
        new(profileService.Object, storage, audit.Object, new FixedTimeProvider(Now), Logger<UploadAvatarCommandHandler>());

    private RemoveAvatarCommandHandler CreateRemoveHandler() =>
        new(profileService.Object, storage, audit.Object, Logger<RemoveAvatarCommandHandler>());

    private ILogger<T> Logger<T>() => new LoggerFactory([logs]).CreateLogger<T>();

    private static UserDto User(bool hasAvatar = true) =>
        new("user-1", "Test User", "test@identityhub.dev", null, ["User"], false, hasAvatar, hasAvatar ? Now.Ticks : null);

    private static UploadAvatarCommand Upload(byte[] content) =>
        new("user-1", new MemoryStream(content), content.Length, MaxBytes, null, null);

    private static byte[] PngFile() => [.. AvatarValidatorTests.Png, 1, 2, 3, 4];

    [Fact]
    public async Task Upload_ValidImage_SavesUnderGeneratedNameAndUpdatesUser()
    {
        string? savedName = null;
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(((string, DateTime)?)null);
        profileService.Setup(service => service.SetAvatarAsync("user-1", It.IsAny<string>(), Now))
            .Callback<string, string?, DateTime?>((_, name, _) => savedName = name)
            .ReturnsAsync(Result<UserDto>.Success(User()));

        var result = await CreateUploadHandler().HandleAsync(Upload(PngFile()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(savedName);
        Assert.Matches("^[a-f0-9]{32}\\.png$", savedName);
        Assert.Equal(PngFile(), storage.Files[savedName!]);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.AvatarUpdated && entry.Succeeded && entry.Details == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Upload_ReplacingPhoto_DeletesOldFileAfterSavingNewOne()
    {
        storage.Files["old.png"] = [1];
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("old.png", Now.AddDays(-1)));
        profileService.Setup(service => service.SetAvatarAsync("user-1", It.IsAny<string>(), Now))
            .Callback(() => storage.Operations.Add("update"))
            .ReturnsAsync(Result<UserDto>.Success(User()));

        var result = await CreateUploadHandler().HandleAsync(Upload(PngFile()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(storage.Files.ContainsKey("old.png"));
        Assert.Equal(["save", "update", "delete:old.png"], storage.Operations);
    }

    [Fact]
    public async Task Upload_SaveFails_KeepsOldFileAndUser()
    {
        storage.Files["old.png"] = [1];
        storage.FailOnSave = true;
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("old.png", Now.AddDays(-1)));

        var result = await CreateUploadHandler().HandleAsync(Upload(PngFile()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unavailable, result.Kind);
        Assert.True(storage.Files.ContainsKey("old.png"));
        profileService.Verify(service => service.SetAvatarAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DateTime?>()), Times.Never);
    }

    [Fact]
    public async Task Upload_InvalidType_DoesNotSave()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray();

        var result = await CreateUploadHandler().HandleAsync(Upload(svg), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.AvatarInvalidType, result.Code);
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task Remove_WithPhoto_ClearsFieldsAndDeletesFile()
    {
        storage.Files["old.png"] = [1];
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("old.png", Now));
        profileService.Setup(service => service.SetAvatarAsync("user-1", null, null))
            .ReturnsAsync(Result<UserDto>.Success(User(hasAvatar: false)));

        var result = await CreateRemoveHandler()
            .HandleAsync(new RemoveAvatarCommand("user-1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(storage.Files);
        profileService.Verify(service => service.SetAvatarAsync("user-1", null, null), Times.Once);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.AvatarRemoved), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Remove_WithoutPhoto_IsIdempotent()
    {
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(((string, DateTime)?)null);

        var result = await CreateRemoveHandler()
            .HandleAsync(new RemoveAvatarCommand("user-1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(storage.Operations);
        profileService.Verify(service => service.SetAvatarAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DateTime?>()), Times.Never);
    }

    [Fact]
    public async Task Get_UserWithoutPhotoOrMissing_ReturnsNotFound()
    {
        profileService.Setup(service => service.GetAvatarAsync(It.IsAny<string>())).ReturnsAsync(((string, DateTime)?)null);

        var result = await new GetAvatarQueryHandler(profileService.Object, storage)
            .HandleAsync(new GetAvatarQuery("missing"), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
    }

    [Fact]
    public async Task Get_WithPhoto_ReturnsContentTypeAndVersion()
    {
        storage.Files["photo.webp"] = AvatarValidatorTests.Webp;
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("photo.webp", Now));

        var result = await new GetAvatarQueryHandler(profileService.Object, storage)
            .HandleAsync(new GetAvatarQuery("user-1"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("image/webp", result.Value!.ContentType);
        Assert.Equal(Now.Ticks, result.Value.Version);
        using var reader = new MemoryStream();
        await result.Value.Content.CopyToAsync(reader);
        Assert.Equal(AvatarValidatorTests.Webp, reader.ToArray());
    }

    private const string FailureDetail = "C:\\avatars\\old.png is locked by secret-process";

    [Fact]
    public async Task Upload_OldFileDeleteFails_LogsStableWarningAndStillSucceeds()
    {
        storage.Files["old.png"] = [1];
        storage.FailOnDelete = true;
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("old.png", Now.AddDays(-1)));
        profileService.Setup(service => service.SetAvatarAsync("user-1", It.IsAny<string>(), Now))
            .ReturnsAsync(Result<UserDto>.Success(User()));

        var result = await CreateUploadHandler().HandleAsync(Upload(PngFile()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("delete:old.png", storage.Operations);
        var log = Assert.Single(logs.Logs);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Equal("AVATAR_FILE_DELETE_FAILED operation=avatar.upload exception=IOException", log.Message);
        Assert.Null(log.Exception);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.AvatarUpdated && entry.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Remove_FileDeleteFails_LogsStableWarningAndStillSucceeds()
    {
        storage.Files["old.png"] = [1];
        storage.FailOnDelete = true;
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("old.png", Now));
        profileService.Setup(service => service.SetAvatarAsync("user-1", null, null))
            .ReturnsAsync(Result<UserDto>.Success(User(hasAvatar: false)));

        var result = await CreateRemoveHandler()
            .HandleAsync(new RemoveAvatarCommand("user-1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var log = Assert.Single(logs.Logs);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Equal("AVATAR_FILE_DELETE_FAILED operation=avatar.remove exception=IOException", log.Message);
        Assert.DoesNotContain("secret-process", log.Message);
        Assert.Null(log.Exception);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.AvatarRemoved && entry.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Upload_CancelledWhileDeletingOldFile_PropagatesCancellation()
    {
        storage.Files["old.png"] = [1];
        storage.CancelOnDelete = true;
        profileService.Setup(service => service.GetAvatarAsync("user-1")).ReturnsAsync(("old.png", Now.AddDays(-1)));
        profileService.Setup(service => service.SetAvatarAsync("user-1", It.IsAny<string>(), Now))
            .ReturnsAsync(Result<UserDto>.Success(User()));

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => CreateUploadHandler().HandleAsync(Upload(PngFile()), CancellationToken.None));
        Assert.Empty(logs.Logs);
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public List<string> Operations { get; } = [];
        public bool FailOnSave { get; set; }
        public bool FailOnDelete { get; set; }
        public bool CancelOnDelete { get; set; }

        public async Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken)
        {
            Operations.Add("save");

            if (FailOnSave)
            {
                throw new IOException("Disk full.");
            }

            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            Files[fileName] = buffer.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string fileName, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Files.TryGetValue(fileName, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(string fileName, CancellationToken cancellationToken)
        {
            Operations.Add($"delete:{fileName}");

            if (CancelOnDelete)
            {
                throw new OperationCanceledException();
            }

            if (FailOnDelete)
            {
                throw new IOException(FailureDetail);
            }

            Files.Remove(fileName);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now);
    }
}
