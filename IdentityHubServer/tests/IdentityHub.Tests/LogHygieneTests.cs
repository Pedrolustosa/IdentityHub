using System.Text.RegularExpressions;

namespace IdentityHub.Tests;

public partial class LogHygieneTests
{
    private static readonly IReadOnlyDictionary<string, string> Allowed = new Dictionary<string, string>();

    [GeneratedRegex(
        @"\bLog(Error|Warning|Critical|Information|Debug|Trace)?\(\s*(LogLevel\.\w+\s*,\s*)?(ex|e|exception|error|err)\b")]
    private static partial Regex ExceptionArgument();

    private static string SourceRoot => Path.Combine(RepositoryRoot(), "IdentityHubServer", "src");

    private static IEnumerable<string> SourceFiles() => Directory
        .EnumerateFiles(SourceRoot, "*.cs", SearchOption.AllDirectories)
        .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));

    private static string Relative(string path) =>
        Path.GetRelativePath(SourceRoot, path).Replace(Path.DirectorySeparatorChar, '/');

    [Fact]
    public void NoLogCall_ReceivesTheException()
    {
        var found = SourceFiles()
            .SelectMany(path => ExceptionArgument().Matches(File.ReadAllText(path))
                .Select(match => $"{Relative(path)}: {match.Value}"))
            .Where(hit => !Allowed.ContainsKey(hit.Split(':')[0]))
            .ToList();

        Assert.True(SourceFiles().Count() > 100);
        Assert.Empty(found);
    }

    [Fact]
    public void ThePattern_CatchesTheForbiddenForms()
    {
        Assert.Matches(ExceptionArgument(), "logger.LogError(exception, \"FAILED\");");
        Assert.Matches(ExceptionArgument(), "Logger.LogWarning(\n    ex, \"FAILED\");");
        Assert.Matches(ExceptionArgument(), "logger.Log(LogLevel.Error, e, \"FAILED\");");
        Assert.DoesNotMatch(ExceptionArgument(), "logger.LogError(\"FAILED exception={ExceptionType}\", exception.GetType().Name);");
    }

    [Fact]
    public void AllowedList_OnlyNamesExistingFiles()
    {
        Assert.All(Allowed, entry =>
        {
            Assert.True(File.Exists(Path.Combine(SourceRoot, entry.Key)), entry.Key);
            Assert.False(string.IsNullOrWhiteSpace(entry.Value), entry.Key);
        });
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
            && !(Directory.Exists(Path.Combine(directory.FullName, "IdentityHubServer"))
                && Directory.Exists(Path.Combine(directory.FullName, "docs"))))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
