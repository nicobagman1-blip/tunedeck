using System.Diagnostics.CodeAnalysis;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;

namespace TuneDeck.Core.Transfers;

/// <summary>Event data for <see cref="TransferQueue.Finished"/>.</summary>
/// <param name="summary">What the run did.</param>
public sealed class QueueFinishedEventArgs(QueueSummary summary) : EventArgs
{
    /// <summary>What the run did.</summary>
    public QueueSummary Summary { get; } = summary;
}

/// <summary>
/// Runs changes one at a time on a background thread (Q13, ADR 0004). A refusal skips one item; a
/// device failure or unexpected error fails the item and stops the queue, leaving the rest not started.
/// Nothing is retried automatically.
/// </summary>
/// <param name="session">The connected player.</param>
/// <param name="operations">Makes the operations for the player's storage and capability.</param>
/// <param name="log">Where failures are recorded.</param>
[SuppressMessage("Naming", "CA1711", Justification = "It is the transfer queue of the design (Q13).")]
public sealed class TransferQueue(
    IPlayerSession session,
    Func<IDeviceStorage, DeviceCapability, PlayerOperations> operations,
    IAppLog log) : IDisposable
{
    /// <summary>Shown on an item that failed because of the player.</summary>
    public const string DeviceFailed = "The player stopped responding or was unplugged.";

    /// <summary>Shown on an item that failed for an unexpected reason; details go to the log only (A10).</summary>
    public const string UnexpectedFailure = "Something went wrong. Details were saved to the log.";

    /// <summary>Shown on an item stopped part-way by the user.</summary>
    public const string StoppedPartWay = "Stopped before it finished.";

    private readonly Lock _gate = new();
    private readonly Queue<TransferItem> _waiting = new();
    private readonly List<TransferItem> _items = [];
    private CancellationTokenSource _stop = new();
    private Task _run = Task.CompletedTask;
    private bool _running;

    /// <summary>Raised on the queue's thread when a run ends.</summary>
    public event EventHandler<QueueFinishedEventArgs>? Finished;

    /// <summary>True while items are being worked through.</summary>
    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    /// <summary>The current run, for waiting on it; completed when idle.</summary>
    public Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _run;
            }
        }
    }

    /// <summary>Adds items and starts working through them if idle. Refused items are kept but never run.</summary>
    /// <param name="items">Items from <see cref="TransferPlanner"/>.</param>
    public void Enqueue(IEnumerable<TransferItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        lock (_gate)
        {
            foreach (TransferItem item in items)
            {
                _items.Add(item);
                if (item.State == TransferState.Waiting)
                {
                    _waiting.Enqueue(item);
                }
            }

            if (!_running && _waiting.Count > 0)
            {
                _running = true;
                _stop.Dispose();
                _stop = new CancellationTokenSource();
                CancellationToken token = _stop.Token;
                _run = Task.Run(() => RunAll(token), CancellationToken.None);
            }
        }
    }

    /// <summary>Stops after the current file; items not started are marked so.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_running)
            {
                _stop.Cancel();
            }
        }
    }

    /// <summary>Forgets finished items.</summary>
    public void ClearFinished()
    {
        lock (_gate)
        {
            _items.RemoveAll(i => i.IsFinished);
        }
    }

    /// <summary>Stops the queue and releases its stop signal. Does not wait for the current item.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_running)
            {
                _stop.Cancel();
            }
            else
            {
                _stop.Dispose();
            }
        }
    }

    private void RunAll(CancellationToken stop)
    {
        QueueOutcome outcome = QueueOutcome.Completed;
        while (true)
        {
            TransferItem? item;
            lock (_gate)
            {
                if (stop.IsCancellationRequested || outcome != QueueOutcome.Completed)
                {
                    outcome = outcome == QueueOutcome.Completed ? QueueOutcome.StoppedByUser : outcome;
                    while (_waiting.TryDequeue(out TransferItem? skipped))
                    {
                        skipped.Finish(TransferState.NotStarted);
                    }
                }

                if (!_waiting.TryDequeue(out item))
                {
                    _running = false;
                    break;
                }
            }

            outcome = RunOne(item, stop);
        }

        QueueSummary summary;
        lock (_gate)
        {
            summary = QueueSummary.Of(outcome, _items);
        }

        log.Info($"Queue run ended: {summary.Outcome}, {summary.Done} done, {summary.Refused} refused, {summary.Failed} failed, {summary.NotStarted} not started.");
        Finished?.Invoke(this, new QueueFinishedEventArgs(summary));
    }

    // Catching everything is deliberate: this is the top of a background thread, and any error must
    // stop the queue and be reported rather than end the app (fail closed, ADR 0004).
    private QueueOutcome RunOne(TransferItem item, CancellationToken stop)
    {
        item.Start();
        var progress = new ItemProgress(item);
        try
        {
            session.Use(item.DeviceId, (storage, capability) => item.Work!(operations(storage, capability), progress, stop));
            item.Finish(TransferState.Done);
            return QueueOutcome.Completed;
        }
        catch (TransferRefusedException ex)
        {
            log.Info($"Refused '{item.Title}': {ex.Message}");
            item.Finish(TransferState.Refused, ex.Message);
            return QueueOutcome.Completed;
        }
        catch (OperationCanceledException)
        {
            item.Finish(TransferState.Failed, StoppedPartWay);
            return QueueOutcome.StoppedByUser;
        }
        catch (DeviceException ex)
        {
            log.Failure($"'{item.Title}' failed.", ex);
            item.Finish(TransferState.Failed, DeviceFailed);
            return QueueOutcome.StoppedByFailure;
        }
#pragma warning disable CA1031 // See the comment above the method.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            log.Failure($"'{item.Title}' failed unexpectedly.", ex);
            item.Finish(TransferState.Failed, UnexpectedFailure);
            return QueueOutcome.StoppedByFailure;
        }
    }

    private sealed class ItemProgress(TransferItem item) : IProgress<double>
    {
        public void Report(double value) => item.Report(value);
    }
}
