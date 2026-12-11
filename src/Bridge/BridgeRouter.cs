using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>Context of one UI request: its id and the token that stops it when it is replaced, cancelled or times out.</summary>
sealed record BridgeRequest(string Id, CancellationToken Cancel);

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
        object? data = null;
        Exception? error = null;
        try
        {
            data = await route.Handler(message, new BridgeRequest(id, lease.Token));
        }
        catch (Exception e)
        {
            error = e;
        }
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
        }
        finally
        {
            slots.End(lease);
        }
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
