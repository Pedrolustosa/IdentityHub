using IdentityHub.Infrastructure.Storage;

namespace IdentityHub.Tests;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-avatars-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("../x.png")]
    [InlineData("a/b.png")]
    [InlineData("..\\x.png")]
    [InlineData("")]
    public async Task InvalidNames_AreRejected(string fileName)
    {
        var storage = new LocalFileStorage(root);

        await Assert.ThrowsAsync<ArgumentException>(() => storage.SaveAsync(fileName, new MemoryStream([1]), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => storage.OpenReadAsync(fileName, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => storage.DeleteAsync(fileName, CancellationToken.None));
    }

    [Fact]
    public async Task ValidFile_CanBeSavedReadAndDeleted()
    {
        var storage = new LocalFileStorage(root);
        byte[] content = [1, 2, 3];

        await storage.SaveAsync("photo.png", new MemoryStream(content), CancellationToken.None);

        await using (var stream = await storage.OpenReadAsync("photo.png", CancellationToken.None))
        {
            Assert.NotNull(stream);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            Assert.Equal(content, buffer.ToArray());
        }

        await storage.DeleteAsync("photo.png", CancellationToken.None);

        Assert.Null(await storage.OpenReadAsync("photo.png", CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(root, "photo.png")));
    }
}
