using Microsoft.Extensions.Logging;

namespace ExperimentKit;

/// <summary>The log events of the evaluator, the cache and the changed hook (architecture, section Logging).</summary>
internal static partial class Log
{
    [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "The exposure sink failed for the experiment {Key}.")]
    public static partial void ExposureSinkFailed(ILogger logger, string key, Exception exception);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "The change-token check failed. The old snapshot stays.")]
    public static partial void ChangeTokenCheckFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Warning, Message = "The snapshot load failed. The old snapshot stays.")]
    public static partial void SnapshotLoadFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Error, Message = "The first snapshot load failed. Evaluations give Unavailable.")]
    public static partial void FirstLoadFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7005, Level = LogLevel.Information, Message = "A new snapshot is active. Experiments: {Count}. Change token: {Token}.")]
    public static partial void SnapshotActive(ILogger logger, int count, string token);

    [LoggerMessage(EventId = 7006, Level = LogLevel.Warning, Message = "The assignments changed hook failed for the experiment {Key}. The write stays successful.")]
    public static partial void ChangedHookFailed(ILogger logger, string key, Exception exception);
}
