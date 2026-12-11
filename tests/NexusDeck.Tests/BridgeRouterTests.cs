using System.Text.Json;

public class BridgeRouterTests
{
    sealed record Reply(string RequestId, string Status, JsonElement Data);

    sealed record PagedRequest(string? Uid, int Page, int Revision);

    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    readonly List<object> sent = [];
    readonly BridgeRouter router;

    public BridgeRouterTests() => router = new BridgeRouter(sent.Add);

    static JsonElement Message(object body) => JsonSerializer.SerializeToElement(body);

    List<Reply> Replies() =>
        sent.Select(x => JsonSerializer.SerializeToElement(x))
            .Where(x => x.GetProperty("type").GetString() == "reply")
            .Select(x => x.Deserialize<Reply>(Web)!)
            .ToList();

    static object Failure() => new { state = "failed" };

    [Fact]
    public void OkRequestRepliesOnceWithHandlerData() =>
        UiThread.Run(async () =>
        {
            router.MapRequest(
                "echo",
                null,
                TimeSpan.FromSeconds(5),
                (p, _) => Task.FromResult<object?>(new { value = p.GetProperty("value").GetString() }),
                Failure
            );
            await router.DispatchAsync(
                Message(
                    new
                    {
                        action = "echo",
                        requestId = "7",
                        value = "hi",
                    }
                )
            );
            var reply = Assert.Single(Replies());
            Assert.Equal("7", reply.RequestId);
            Assert.Equal("ok", reply.Status);
            Assert.Equal("hi", reply.Data.GetProperty("value").GetString());
        });

    [Fact]
    public void ThrowingHandlerRepliesFailedWithFailureShape() =>
        UiThread.Run(async () =>
        {
            router.MapRequest(
                "boom",
                null,
                TimeSpan.FromSeconds(5),
                (_, _) => throw new InvalidOperationException("x"),
                Failure
            );
            await router.DispatchAsync(Message(new { action = "boom", requestId = "1" }));
            var reply = Assert.Single(Replies());
            Assert.Equal("failed", reply.Status);
            Assert.Equal("failed", reply.Data.GetProperty("state").GetString());
        });

    [Fact]
    public void TimeoutRepliesFailedEvenWhenHandlerIgnoresItsToken() =>
        UiThread.Run(async () =>
        {
            var never = new TaskCompletionSource<object?>();
            router.MapRequest("stuck", null, TimeSpan.FromMilliseconds(80), (_, _) => never.Task, Failure);
            var started = DateTime.UtcNow;
            await router.DispatchAsync(Message(new { action = "stuck", requestId = "2" }));
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3));
            Assert.Equal("failed", Assert.Single(Replies()).Status);
        });

    [Fact]
    public void NewerRequestInSlotCancelsTheOlderOne() =>
        UiThread.Run(async () =>
        {
            var first = new TaskCompletionSource<object?>();
            var calls = 0;
            router.MapRequest(
                "load",
                "pane",
                TimeSpan.FromSeconds(5),
                (_, _) => ++calls == 1 ? first.Task : Task.FromResult<object?>(new { n = 2 }),
                Failure
            );
            var older = router.DispatchAsync(Message(new { action = "load", requestId = "a" }));
            await router.DispatchAsync(Message(new { action = "load", requestId = "b" }));
            await older;
            var replies = Replies();
            Assert.Equal(2, replies.Count);
            Assert.Equal("cancelled", replies.Single(r => r.RequestId == "a").Status);
            Assert.Equal("failed", replies.Single(r => r.RequestId == "a").Data.GetProperty("state").GetString());
            Assert.Equal("ok", replies.Single(r => r.RequestId == "b").Status);
        });

    [Fact]
    public void RequestsWithoutSlotDoNotCancelEachOther() =>
        UiThread.Run(async () =>
        {
            var gate = new TaskCompletionSource<object?>();
            router.MapRequest("free", null, TimeSpan.FromSeconds(5), (_, _) => gate.Task, Failure);
            var a = router.DispatchAsync(Message(new { action = "free", requestId = "a" }));
            var b = router.DispatchAsync(Message(new { action = "free", requestId = "b" }));
            gate.SetResult(new { });
            await Task.WhenAll(a, b);
            Assert.All(Replies(), r => Assert.Equal("ok", r.Status));
            Assert.Equal(2, Replies().Count);
        });

    [Fact]
    public void CancelRequestFromUiRepliesCancelled() =>
        UiThread.Run(async () =>
        {
            router.MapRequest(
                "slow",
                null,
                TimeSpan.FromSeconds(5),
                async (_, call) =>
                {
                    await Task.Delay(Timeout.Infinite, call.Cancel);
                    return null;
                },
                Failure
            );
            var running = router.DispatchAsync(Message(new { action = "slow", requestId = "9" }));
            await router.DispatchAsync(Message(new { action = BridgeRouter.CancelAction, value = "9" }));
            await running;
            Assert.Equal("cancelled", Assert.Single(Replies()).Status);
        });

    [Fact]
    public void SwallowedCancellationStillRepliesCancelled() =>
        UiThread.Run(async () =>
        {
            router.MapRequest(
                "swallow",
                "s",
                TimeSpan.FromSeconds(5),
                async (_, call) =>
                {
                    try
                    {
                        await Task.Delay(Timeout.Infinite, call.Cancel);
                    }
                    catch (OperationCanceledException) { }
                    return new { late = true };
                },
                Failure
            );
            var running = router.DispatchAsync(Message(new { action = "swallow", requestId = "1" }));
            router.CancelSlots("s");
            await running;
            Assert.Equal("cancelled", Assert.Single(Replies()).Status);
        });

    [Fact]
    public void AfterReplyRunsOnlyAfterAnOkReply() =>
        UiThread.Run(async () =>
        {
            var order = new List<string>();
            var router = new BridgeRouter(x =>
            {
                order.Add("reply");
                sent.Add(x);
            });
            router.MapRequest(
                "ok",
                null,
                TimeSpan.FromSeconds(5),
                (_, call) =>
                {
                    call.AfterReply(_ =>
                    {
                        order.Add("after");
                        return Task.CompletedTask;
                    });
                    return Task.FromResult<object?>(null);
                },
                Failure
            );
            router.MapRequest(
                "bad",
                null,
                TimeSpan.FromSeconds(5),
                (_, call) =>
                {
                    call.AfterReply(_ =>
                    {
                        order.Add("after-bad");
                        return Task.CompletedTask;
                    });
                    throw new InvalidOperationException();
                },
                Failure
            );
            await router.DispatchAsync(Message(new { action = "ok", requestId = "1" }));
            await router.DispatchAsync(Message(new { action = "bad", requestId = "2" }));
            Assert.Equal(["reply", "after", "reply"], order);
        });

    [Fact]
    public void RequestWithoutValidIdGetsNoReply() =>
        UiThread.Run(async () =>
        {
            router.MapRequest("x", null, TimeSpan.FromSeconds(5), (_, _) => Task.FromResult<object?>(null), Failure);
            await router.DispatchAsync(Message(new { action = "x", requestId = "bad id!" }));
            await router.DispatchAsync(Message(new { action = "x" }));
            Assert.Empty(sent);
        });

    [Fact]
    public void UnknownActionIsIgnored() =>
        UiThread.Run(async () =>
        {
            await router.DispatchAsync(Message(new { action = "nothing", requestId = "1" }));
            await router.DispatchAsync(Message(new { value = 1 }));
            Assert.Empty(sent);
        });

    [Fact]
    public void LegacyActionGetsValueField() =>
        UiThread.Run(async () =>
        {
            string? seen = null;
            router.Map("act", (_, value) => seen = value);
            await router.DispatchAsync(Message(new { action = "act", value = 42 }));
            Assert.Equal("42", seen);
        });

    [Fact]
    public void SameActionCannotBeRegisteredTwice()
    {
        router.Map("one", (_, _) => { });
        Assert.Throws<InvalidOperationException>(() =>
            router.MapRequest("one", null, TimeSpan.FromSeconds(1), (_, _) => Task.FromResult<object?>(null), Failure)
        );
        Assert.Throws<InvalidOperationException>(() => router.Map(BridgeRouter.CancelAction, (_, _) => { }));
    }

    [Fact]
    public void TypedRequestBindsNumbersSentAsStrings() =>
        UiThread.Run(async () =>
        {
            PagedRequest? seen = null;
            router.MapRequest<PagedRequest>(
                "paged",
                null,
                TimeSpan.FromSeconds(5),
                (r, _) =>
                {
                    seen = r;
                    return Task.FromResult<object?>(null);
                },
                Failure
            );
            await router.DispatchAsync(
                Message(
                    new
                    {
                        action = "paged",
                        requestId = "1",
                        uid = "u",
                        page = "3",
                    }
                )
            );
            Assert.Equal(new PagedRequest("u", 3, 0), seen);
            Assert.Equal("ok", Assert.Single(Replies()).Status);
        });

    [Fact]
    public void TypedRequestWithMalformedBodyRepliesFailed() =>
        UiThread.Run(async () =>
        {
            router.MapRequest<PagedRequest>(
                "paged",
                null,
                TimeSpan.FromSeconds(5),
                (_, _) => Task.FromResult<object?>(null),
                Failure
            );
            await router.DispatchAsync(
                Message(
                    new
                    {
                        action = "paged",
                        requestId = "1",
                        page = "three",
                    }
                )
            );
            Assert.Equal("failed", Assert.Single(Replies()).Status);
        });
}
