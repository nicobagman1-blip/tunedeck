using TuneDeck.Core.Logging;

namespace TuneDeck.Core.Tests.Fakes;

public sealed class ListLog : IAppLog
{
    public List<string> Lines { get; } = [];

    public void Info(string message) => Lines.Add("INFO " + message);

    public void Failure(string message, Exception? exception = null) => Lines.Add("ERROR " + message);
}
