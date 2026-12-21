using System.Diagnostics;
using System.Globalization;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Backup;

public sealed class SqliteBackupService(
    IConfiguration configuration,
    IHostEnvironment environment,
    IOptions<BackupSettings> options,
    BackupState state,
    TimeProvider timeProvider,
    IOperationsMetrics metrics,
    ILogger<SqliteBackupService> logger) : IBackupService
{
    private const string Prefix = "identityhub-";
    private const string Extension = ".db";
    private const string TimestampFormat = "yyyyMMddHHmmss";

    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim gate = new(1, 1);

    private string Folder => Path.Combine(environment.ContentRootPath, options.Value.Path);

    public async Task<Result<BackupResponse>> RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return Result<BackupResponse>.Failure(
                ErrorKind.Conflict, "Backups are disabled in the configuration.", ErrorCodes.BackupDisabled);
        }

        if (!await gate.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return Result<BackupResponse>.Failure(
                ErrorKind.Conflict, "A backup is already running.", ErrorCodes.BackupInProgress);
        }

        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.BackupRun);

        try
        {
            var stopwatch = Stopwatch.StartNew();
            var now = Now();
            var backup = await Task.Run(() => Create(now), CancellationToken.None);

            state.RecordSuccess(now);
            logger.LogInformation(
                "BACKUP_COMPLETED file={FileName} sizeBytes={SizeBytes} durationMs={DurationMs}",
                backup.FileName, backup.SizeBytes, stopwatch.ElapsedMilliseconds);
            metrics.BackupCompleted(true);
            activity.SetOk();

            return Result<BackupResponse>.Success(backup);
        }
        catch (Exception exception)
        {
            state.RecordFailure(Now());
            logger.LogError("BACKUP_FAILED exception={ExceptionType}", exception.GetType().Name);
            metrics.BackupCompleted(false);
            activity.RecordFailure(exception);

            return Result<BackupResponse>.Failure(
                ErrorKind.Unavailable, "The backup could not be completed.", ErrorCodes.BackupFailed);
        }
        finally
        {
            gate.Release();
        }
    }

    public DateTime? FindLastBackup()
    {
        return Directory.Exists(Folder) ? ListBackups().Select(item => (DateTime?)item.CreatedAt).FirstOrDefault() : null;
    }

    private BackupResponse Create(DateTime now)
    {
        Directory.CreateDirectory(Folder);
        DeleteTemporaryFiles();

        var name = $"{Prefix}{now.ToString(TimestampFormat, CultureInfo.InvariantCulture)}{Extension}";
        var path = Path.Combine(Folder, name);
        var temporary = $"{path}.tmp";

        try
        {
            File.Create(temporary).Dispose();
            PrivateFile.Restrict(temporary);
            Copy(temporary);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception)
        {
            DeleteTemporaryFiles();

            throw;
        }

        foreach (var expired in ListBackups().Skip(options.Value.Retain))
        {
            File.Delete(expired.Path);
        }

        return new BackupResponse(name, new FileInfo(path).Length);
    }

    private void Copy(string target)
    {
        var sourceConnection = new SqliteConnectionStringBuilder(configuration.GetConnectionString("Default"))
        {
            Pooling = false
        }.ToString();
        var targetConnection = new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString();

        using var source = new SqliteConnection(sourceConnection);
        using var destination = new SqliteConnection(targetConnection);
        source.Open();
        destination.Open();
        Execute(source, $"PRAGMA busy_timeout = {(int)LockTimeout.TotalMilliseconds}");
        source.BackupDatabase(destination);
        Execute(destination, "PRAGMA journal_mode = DELETE");

        if (Execute(destination, "PRAGMA integrity_check") is not "ok")
        {
            throw new InvalidDataException("The backup did not pass the integrity check.");
        }
    }

    private static string? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return command.ExecuteScalar() as string;
    }

    private List<(string Path, DateTime CreatedAt)> ListBackups()
    {
        var backups = new List<(string Path, DateTime CreatedAt)>();

        foreach (var path in Directory.EnumerateFiles(Folder, $"{Prefix}*{Extension}"))
        {
            if (DateTime.TryParseExact(
                Path.GetFileNameWithoutExtension(path)[Prefix.Length..],
                TimestampFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var createdAt))
            {
                backups.Add((path, createdAt));
            }
        }

        return backups.OrderByDescending(item => item.CreatedAt).ToList();
    }

    private void DeleteTemporaryFiles()
    {
        foreach (var path in Directory.EnumerateFiles(Folder, $"{Prefix}*{Extension}.tmp*"))
        {
            File.Delete(path);
        }
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;
}
