namespace Clipwell.Core;

/// <summary>
/// Serial background queue for all disk work. Encoding a history that holds
/// multi-megabyte text items after every capture would stall the UI thread,
/// which reads as system-wide lag while copying.
/// </summary>
public sealed class SerialQueue
{
    private readonly object _gate = new();
    private readonly Action<string>? _log;
    private Task _tail = Task.CompletedTask;

    public SerialQueue(Action<string>? log = null) => _log = log;

    public Task Enqueue(Action work)
    {
        lock (_gate)
        {
            _tail = _tail.ContinueWith(_ =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    // One failed write must not poison the queue.
                    _log?.Invoke($"background work failed: {ex}");
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            return _tail;
        }
    }

    /// <summary>Block until everything queued so far has run.</summary>
    public void Drain()
    {
        Task tail;
        lock (_gate) tail = _tail;
        try
        {
            tail.Wait(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex)
        {
            _log?.Invoke($"drain failed: {ex}");
        }
    }
}
