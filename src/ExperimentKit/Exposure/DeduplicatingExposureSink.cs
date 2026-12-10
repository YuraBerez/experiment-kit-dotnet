namespace ExperimentKit;

/// <summary>The settings of <see cref="DeduplicatingExposureSink"/>, from <c>AddExposureDeduplication</c>.</summary>
internal sealed record ExposureDeduplicationSettings(TimeSpan Window, int Capacity);

/// <summary>
/// Drops an exposure when the same deduplication key went to the inner sink less than the window
/// ago in this process (spec R-42). It keeps the capacity of keys or fewer and removes the oldest
/// key first. It is a cost control, not a guarantee.
/// </summary>
internal sealed class DeduplicatingExposureSink(IExposureSink inner, ExposureDeduplicationSettings settings, TimeProvider time)
    : IExposureSink
{
    private readonly object gate = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, DateTimeOffset SentAt)>> index = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, DateTimeOffset SentAt)> order = new();

    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(exposure);
        return Admit(exposure.DeduplicationKey) ? inner.OnExposureAsync(exposure, ct) : Task.CompletedTask;
    }

    private bool Admit(string key)
    {
        var now = time.GetUtcNow();
        lock (gate)
        {
            // The list is in the order of the send time, so the expired keys are at the start.
            while (order.First is { } oldest && now - oldest.Value.SentAt >= settings.Window)
            {
                Remove(oldest);
            }

            if (index.ContainsKey(key))
            {
                return false;
            }

            index[key] = order.AddLast((key, now));
            if (index.Count > settings.Capacity && order.First is { } first)
            {
                Remove(first);
            }

            return true;
        }
    }

    private void Remove(LinkedListNode<(string Key, DateTimeOffset SentAt)> node)
    {
        order.Remove(node);
        index.Remove(node.Value.Key);
    }
}
