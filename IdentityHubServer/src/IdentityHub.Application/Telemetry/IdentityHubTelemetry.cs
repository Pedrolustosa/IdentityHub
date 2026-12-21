using System.Diagnostics;
using IdentityHub.Application.Common;

namespace IdentityHub.Application.Telemetry;

public static class IdentityHubTelemetry
{
    public const string Name = "IdentityHub";

    public const string ResultTag = "identityhub.result";
    public const string ErrorCodeTag = "identityhub.error_code";
    public const string ErrorTypeTag = "error.type";
    public const string CorrelationIdTag = "identityhub.correlation_id";

    public const string ResultOk = "ok";
    public const string ResultError = "error";

    public static readonly ActivitySource ActivitySource = new(Name);

    public static Activity? StartActivity(string name) => ActivitySource.StartActivity(name, ActivityKind.Internal);

    public static void SetResult(this Activity? activity, Result result)
    {
        if (activity is null)
        {
            return;
        }

        if (result.IsSuccess)
        {
            activity.SetOk();
            return;
        }

        activity.SetError(result.Code);
    }

    public static void SetError(this Activity? activity, string? code)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag(ResultTag, ResultError);

        if (code is not null)
        {
            activity.SetTag(ErrorCodeTag, code);
        }

        activity.SetStatus(ActivityStatusCode.Error);
    }

    public static void SetOk(this Activity? activity)
    {
        activity?.SetTag(ResultTag, ResultOk);
    }

    public static void SetFailed(this Activity? activity, string errorType)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag(ResultTag, ResultError);
        activity.SetTag(ErrorTypeTag, errorType);
        activity.SetStatus(ActivityStatusCode.Error);
    }

    public static bool RecordFailure(this Activity? activity, Exception exception)
    {
        activity.SetFailed(exception.GetType().FullName ?? exception.GetType().Name);

        return false;
    }
}
