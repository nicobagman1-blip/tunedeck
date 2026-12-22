using System.Globalization;

namespace TuneDeck.Core.Transfers;

/// <summary>Why the queue stopped running.</summary>
public enum QueueOutcome
{
    /// <summary>Every waiting item was tried.</summary>
    Completed,

    /// <summary>The user stopped it.</summary>
    StoppedByUser,

    /// <summary>An item failed (unplug or unexpected error); the rest did not start.</summary>
    StoppedByFailure,
}

/// <summary>What the queue did, shown when it stops (ADR 0004: done, failed, not started).</summary>
/// <param name="Outcome">Why it stopped.</param>
/// <param name="Done">Items finished.</param>
/// <param name="Refused">Items refused before any change.</param>
/// <param name="Failed">Items that failed part-way.</param>
/// <param name="NotStarted">Items never started.</param>
public sealed record QueueSummary(QueueOutcome Outcome, int Done, int Refused, int Failed, int NotStarted)
{
    /// <summary>Counts the items' states.</summary>
    /// <param name="outcome">Why the queue stopped.</param>
    /// <param name="items">The items to count.</param>
    public static QueueSummary Of(QueueOutcome outcome, IEnumerable<TransferItem> items)
    {
        List<TransferItem> list = items.ToList();
        return new QueueSummary(
            outcome,
            list.Count(i => i.State == TransferState.Done),
            list.Count(i => i.State == TransferState.Refused),
            list.Count(i => i.State == TransferState.Failed),
            list.Count(i => i.State == TransferState.NotStarted));
    }

    /// <summary>One sentence for the queue panel.</summary>
    public string Text
    {
        get
        {
            string[] parts =
            [
                .. Part(Done, "done"),
                .. Part(Refused, "refused"),
                .. Part(Failed, "failed"),
                .. Part(NotStarted, "not started"),
            ];
            string counts = parts.Length == 0 ? "nothing to do." : string.Join(", ", parts) + ".";
            return Outcome switch
            {
                QueueOutcome.Completed => "Finished: " + counts,
                QueueOutcome.StoppedByUser => "Stopped: " + counts,
                _ => "The queue stopped after an error. " + counts + " Nothing is retried automatically.",
            };
        }
    }

    // Zero counts are left out, so a normal run reads "Finished: 3 done."
    private static string[] Part(int count, string what) =>
        count == 0 ? [] : [string.Create(CultureInfo.CurrentCulture, $"{count} {what}")];
}
