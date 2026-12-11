using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>Context of one UI request: its id and the token that stops it when it is replaced, cancelled or times out.</summary>
sealed class BridgeRequest(string id, CancellationToken cancel)
{
    public string Id { get; } = id;
    public CancellationToken Cancel { get; } = cancel;
    internal Func<CancellationToken, Task>? After { get; private set; }

    /// <summary>
    /// Work to run after the "ok" reply was sent, such as reading marks the UI receives as push messages.
    /// It keeps the request's slot and token, so a newer request in the slot stops it.
    /// </summary>
    public void AfterReply(Func<CancellationToken, Task> work) => After = work;
}

/// <summary>
/// The single entry point for messages from the UI (window.chrome.webview.postMessage).
/// <para>Actions (<see cref="Map(string, Action{JsonElement, string})"/>) are fire-and-forget, as before: the host
/// answers, if at all, with its own push messages.</para>
/// <para>Requests (<see cref="MapRequest"/>) carry a "requestId" and always get exactly one
/// <c>{type:"reply", requestId, status, data}</c>, where status is:
/// "ok" (data from the handler), "failed" (the handler threw or timed out; data is the mapping's failure shape),
/// or "cancelled" (a newer request took the slot, or the UI sent "cancelRequest"; data is the failure shape).</para>
/// </summary>
sealed partial class BridgeRouter(Action<object> send)
{
    sealed record RequestRoute(
        string? Slot,
        TimeSpan Timeout,
        Func<JsonElement, BridgeRequest, Task<object?>> Handler,
        Func<object> Failure
    );

    public const string CancelAction = "cancelRequest";

    readonly Dictionary<string, Func<JsonElement, string, Task>> actions = new(StringComparer.Ordinal);
    readonly Dictionary<string, RequestRoute> requests = new(StringComparer.Ordinal);
    readonly RequestSlots slots = new();

    public IEnumerable<string> ActionNames => actions.Keys.Concat(requests.Keys).Append(CancelAction);

    public void Map(string action, Action<JsonElement, string> handler) => Add(action, (p, value) =>
        {
            handler(p, value);
            return Task.CompletedTask;
        });

    public void Map(string action, Func<JsonElement, string, Task> handler) => Add(action, handler);

    public void MapRequest(
        string action,
        string? slot,
        TimeSpan timeout,
        Func<JsonElement, BridgeRequest, Task<object?>> handler,
        Func<object> failure
    )
    {
        EnsureNew(action);
        requests.Add(action, new(slot, timeout, handler, failure));
    }

    /// <summary>A request whose body is read into <typeparamref name="TRequest"/>; a body that does not fit replies "failed".</summary>
    public void MapRequest<TRequest>(
        string action,
        string? slot,
        TimeSpan timeout,
        Func<TRequest, BridgeRequest, Task<object?>> handler,
        Func<object> failure
    ) =>
        MapRequest(
            action,
            slot,
            timeout,
            (message, call) =>
                handler(
                    message.Deserialize<TRequest>(Json) ?? throw new JsonException("The request has no body."),
                    call
                ),
            failure
        );

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    void Add(string action, Func<JsonElement, string, Task> handler)
    {
        EnsureNew(action);
        actions.Add(action, handler);
    }

    void EnsureNew(string action)
    {
        if (action == CancelAction || actions.ContainsKey(action) || requests.ContainsKey(action))
            throw new InvalidOperationException("UI action '" + action + "' is registered twice.");
    }

    /// <summary>Runs one message. Exceptions from fire-and-forget actions propagate to the caller, as before.</summary>
    public async Task DispatchAsync(JsonElement message)
    {
        var action = Text(message, "action");
        if (action == CancelAction)
        {
            slots.CancelRequest(Text(message, "value"));
            return;
        }
        if (requests.TryGetValue(action, out var route))
        {
            await RunRequest(action, route, message);
            return;
        }
        if (actions.TryGetValue(action, out var handler))
        {
            await handler(message, Text(message, "value"));
            return;
        }
        DeckLog.Warn("Unknown UI action: " + (action.Length > 80 ? action[..80] : action));
    }

    async Task RunRequest(string action, RequestRoute route, JsonElement message)
    {
        var id = Text(message, "requestId");
        if (!RequestIdPattern().IsMatch(id))
        {
            DeckLog.Warn("UI request '" + action + "' has no valid requestId.");
            return;
        }
        var lease = slots.Start(id, route.Slot, route.Timeout);
        var call = new BridgeRequest(id, lease.Token);
        object? data = null;
        Exception? error = null;
        Task<object?>? work = null;
        try
        {
            work = route.Handler(message, call);
            // Stop waiting at the budget or on replacement even when the handler ignores its token.
            data = await work.WaitAsync(lease.Token);
        }
        catch (Exception e)
        {
            error = e;
        }
        if (work is { IsCompleted: false })
            _ = work.ContinueWith(
                abandoned =>
                    DeckLog.Warn("UI request '" + action + "' failed after it stopped waiting", abandoned.Exception),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
        try
        {
            // Decide by what happened to the lease, not by the exception type: a handler may swallow a cancellation.
            var status =
                lease.Cancelled ? "cancelled"
                : error is null ? "ok"
                : "failed";
            if (error is OperationCanceledException && !lease.Cancelled)
                DeckLog.Warn("UI request '" + action + "' timed out after " + route.Timeout.TotalSeconds + " s");
            else if (error is not null && error is not OperationCanceledException)
                DeckLog.Warn("UI request '" + action + "' failed", error);
            send(
                new
                {
                    type = "reply",
                    requestId = id,
                    status,
                    data = status == "ok" ? data : route.Failure(),
                }
            );
            if (status == "ok" && call.After is not null)
                try
                {
                    await call.After(lease.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    DeckLog.Warn("Follow-up of UI request '" + action + "' failed", e);
                }
        }
        finally
        {
            slots.End(lease);
        }
    }

    /// <summary>Cancels the requests running in these slots; each replies "cancelled".</summary>
    public void CancelSlots(params string[] names)
    {
        foreach (var name in names)
            slots.CancelSlot(name);
    }

    static string Text(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object
        && e.TryGetProperty(key, out var v)
        && v.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? v.ToString()
            : "";

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex RequestIdPattern();
}
