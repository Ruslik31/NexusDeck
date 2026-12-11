/// <summary>One running UI request. <see cref="Cancelled"/> is set only when it was replaced or cancelled by the UI, never on timeout.</summary>
sealed class RequestLease(string id, string? slot, TimeSpan timeout) : IDisposable
{
    readonly CancellationTokenSource source = new(timeout);
    public string Id { get; } = id;
    public string? Slot { get; } = slot;
    public CancellationToken Token => source.Token;
    public bool Cancelled { get; private set; }

    public void Cancel()
    {
        Cancelled = true;
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException) { }
    }

    public void Dispose() => source.Dispose();
}

/// <summary>
/// Running requests by id, and at most one per named slot: starting a request in a slot cancels the one there.
/// Used on the UI thread only.
/// </summary>
sealed class RequestSlots
{
    readonly Dictionary<string, RequestLease> bySlot = new(StringComparer.Ordinal);
    readonly Dictionary<string, RequestLease> byId = new(StringComparer.Ordinal);

    public RequestLease Start(string id, string? slot, TimeSpan timeout)
    {
        if (byId.TryGetValue(id, out var duplicate))
            duplicate.Cancel();
        var lease = new RequestLease(id, slot, timeout);
        if (slot is not null)
        {
            if (bySlot.TryGetValue(slot, out var previous))
                previous.Cancel();
            bySlot[slot] = lease;
        }
        byId[id] = lease;
        return lease;
    }

    public void CancelSlot(string slot)
    {
        if (bySlot.TryGetValue(slot, out var lease))
            lease.Cancel();
    }

    public void CancelRequest(string id)
    {
        if (byId.TryGetValue(id, out var lease))
            lease.Cancel();
    }

    /// <summary>Removes the lease; only its current owner entry is cleared.</summary>
    public void End(RequestLease lease)
    {
        if (byId.TryGetValue(lease.Id, out var current) && ReferenceEquals(current, lease))
            byId.Remove(lease.Id);
        if (lease.Slot is not null && bySlot.TryGetValue(lease.Slot, out var owner) && ReferenceEquals(owner, lease))
            bySlot.Remove(lease.Slot);
        lease.Dispose();
    }
}
