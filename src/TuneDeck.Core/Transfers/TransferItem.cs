using System.ComponentModel;

namespace TuneDeck.Core.Transfers;

/// <summary>Where a queue item stands.</summary>
public enum TransferState
{
    /// <summary>Queued, not yet started.</summary>
    Waiting,

    /// <summary>Being done now.</summary>
    Running,

    /// <summary>Finished.</summary>
    Done,

    /// <summary>Refused before anything was changed; see the message.</summary>
    Refused,

    /// <summary>Failed part-way; the queue stopped.</summary>
    Failed,

    /// <summary>Never started because the queue stopped first.</summary>
    NotStarted,
}

/// <summary>
/// One change in the transfer queue (Q13). State and progress change on the queue's thread and are
/// announced through <see cref="PropertyChanged"/>.
/// </summary>
public sealed class TransferItem : INotifyPropertyChanged
{
    private TransferState _state;
    private double _progress;
    private string? _message;

    private TransferItem(string title, string deviceId, Action<PlayerOperations, IProgress<double>, CancellationToken>? work, TransferState state, string? message)
    {
        Title = title;
        DeviceId = deviceId;
        Work = work;
        _state = state;
        _message = message;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What the item does, such as "Add Song.mp3 to \MUSIC\Artist".</summary>
    public string Title { get; }

    /// <summary>The player the change is for.</summary>
    public string DeviceId { get; }

    /// <summary>Where the item stands.</summary>
    public TransferState State { get => _state; private set => Set(ref _state, value, nameof(State)); }

    /// <summary>Fraction done, from 0 to 1.</summary>
    public double Progress { get => _progress; private set => Set(ref _progress, value, nameof(Progress)); }

    /// <summary>Why it was refused or failed; null otherwise.</summary>
    public string? Message { get => _message; private set => Set(ref _message, value, nameof(Message)); }

    /// <summary>True once the item will not change any more.</summary>
    public bool IsFinished => State is not (TransferState.Waiting or TransferState.Running);

    internal Action<PlayerOperations, IProgress<double>, CancellationToken>? Work { get; }

    /// <summary>An item that will run when its turn comes.</summary>
    /// <param name="title">What it does.</param>
    /// <param name="deviceId">The player it is for.</param>
    /// <param name="work">The change.</param>
    public static TransferItem Planned(string title, string deviceId, Action<PlayerOperations, IProgress<double>, CancellationToken> work) =>
        new(title, deviceId, work, TransferState.Waiting, null);

    /// <summary>An item refused while planning; it is shown but never runs.</summary>
    /// <param name="title">What it would have done.</param>
    /// <param name="deviceId">The player it was for.</param>
    /// <param name="reason">Why it was refused.</param>
    public static TransferItem Refusal(string title, string deviceId, string reason) =>
        new(title, deviceId, null, TransferState.Refused, reason);

    internal void Start() => State = TransferState.Running;

    internal void Report(double fraction) => Progress = Math.Clamp(fraction, 0, 1);

    internal void Finish(TransferState state, string? message = null)
    {
        if (state == TransferState.Done)
        {
            Progress = 1;
        }

        Message = message;
        State = state;
    }

    private void Set<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        if (name == nameof(State))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFinished)));
        }
    }
}
