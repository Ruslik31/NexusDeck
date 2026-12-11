using System.Collections.Concurrent;

/// <summary>
/// Runs a test on one thread with its own synchronization context, the way Deck runs on the WinForms UI thread:
/// RequestSlots and the services' caches are not thread-safe, so continuations must come back to this thread.
/// </summary>
static class UiThread
{
    sealed class Context : SynchronizationContext
    {
        public readonly BlockingCollection<(SendOrPostCallback, object?)> Queue = new();

        public override void Post(SendOrPostCallback d, object? state) => Queue.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => d(state);
    }

    public static void Run(Func<Task> test, int timeoutMs = 10_000)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var context = new Context();
            SynchronizationContext.SetSynchronizationContext(context);
            var task = test();
            task.ContinueWith(_ => context.Queue.CompleteAdding(), TaskScheduler.Default);
            foreach (var (d, state) in context.Queue.GetConsumingEnumerable())
                d(state);
            try
            {
                task.GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.Start();
        if (!thread.Join(timeoutMs))
            throw new TimeoutException("The test did not finish in " + timeoutMs + " ms.");
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
