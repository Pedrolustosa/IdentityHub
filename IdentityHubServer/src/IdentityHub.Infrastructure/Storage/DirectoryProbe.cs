namespace IdentityHub.Infrastructure.Storage;

public static class DirectoryProbe
{
    public static bool IsWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return false;
        }

        return CanWrite(directory);
    }

    public static bool CanWrite(string directory)
    {
        var probe = Path.Combine(directory, $".probe-{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllBytes(probe, [0]);
            File.Delete(probe);

            return true;
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return false;
        }
    }

    private static bool IsFileSystemFailure(Exception exception) => exception
        is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
