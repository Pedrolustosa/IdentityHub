using System.Text.RegularExpressions;
using IdentityHub.Application.Abstractions;

namespace IdentityHub.Infrastructure.Storage;

public partial class LocalFileStorage : IFileStorage
{
    private readonly string root;

    public LocalFileStorage(string rootPath)
    {
        root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(root);
    }

    public async Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken)
    {
        var path = Resolve(fileName);

        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = Resolve(fileName);

        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        try
        {
            Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            return Task.FromResult<Stream?>(stream);
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task DeleteAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = Resolve(fileName);

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string Resolve(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Contains("..") || fileName == "." || !SafeName().IsMatch(fileName))
        {
            throw new ArgumentException("Invalid file name.", nameof(fileName));
        }

        var path = Path.GetFullPath(Path.Combine(root, fileName));

        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid file name.", nameof(fileName));
        }

        return path;
    }

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex SafeName();
}
