using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace TuneDeck.App.Tests;

/// <summary>
/// Runs a test on a thread of its own with a one-thread synchronization context, like the WPF UI thread:
/// view models must be created there, and continuations and posts come back to it in order.
/// </summary>
public static class UiThread
{
    public static void Run(Func<Task> test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            using var context = new PumpContext();
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                Task task = test();
                _ = task.ContinueWith(_ => context.Complete(), TaskScheduler.Default);
                context.RunUntilComplete();
                task.GetAwaiter().GetResult();
            }
#pragma warning disable CA1031 // Rethrown on the test's own thread below.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>Waits on the UI thread until <paramref name="done"/> holds, letting posted work run.</summary>
    public static async Task Until(Func<bool> done, string what)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < limit, "Timed out waiting until " + what + ".");
            await Task.Delay(10);
        }
    }

    private sealed class PumpContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state)
        {
            // Work posted after the test ended (a late queue event) is dropped, as when a window closes.
            try
            {
                _queue.Add((d, state));
            }
            catch (InvalidOperationException)
            {
            }
        }

        public override void Send(SendOrPostCallback d, object? state) =>
            throw new NotSupportedException("The UI thread never waits on itself.");

        public void RunUntilComplete()
        {
            foreach ((SendOrPostCallback callback, object? state) in _queue.GetConsumingEnumerable())
            {
                callback(state);
            }
        }

        public void Complete() => _queue.CompleteAdding();

        public void Dispose() => _queue.Dispose();
    }
}
