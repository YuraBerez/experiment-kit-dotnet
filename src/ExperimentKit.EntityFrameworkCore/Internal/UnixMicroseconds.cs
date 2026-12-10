using System.Linq.Expressions;

namespace ExperimentKit.EntityFrameworkCore.Internal;

/// <summary>Converts a time to integer microseconds since the Unix epoch (UTC) and back.</summary>
internal static class UnixMicroseconds
{
    private const long ticksPerMicrosecond = TimeSpan.TicksPerMillisecond / 1000;

    public static Expression<Func<DateTimeOffset, long>> ToProvider { get; } = value => ToLong(value);

    public static Expression<Func<long, DateTimeOffset>> FromProvider { get; } = value => ToTime(value);

    public static Expression<Func<DateTimeOffset?, long?>> ToNullableProvider { get; } =
        value => value == null ? null : ToLong(value.Value);

    public static Expression<Func<long?, DateTimeOffset?>> FromNullableProvider { get; } =
        value => value == null ? null : ToTime(value.Value);

    public static long ToLong(DateTimeOffset value) =>
        (value.UtcTicks - DateTime.UnixEpoch.Ticks) / ticksPerMicrosecond;

    public static DateTimeOffset ToTime(long microseconds) =>
        new(DateTime.UnixEpoch.Ticks + (microseconds * ticksPerMicrosecond), TimeSpan.Zero);
}
