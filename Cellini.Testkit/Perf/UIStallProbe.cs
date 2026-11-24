using System.Diagnostics;
using Cellini.GUILib.Threading;

namespace Cellini.Testkit.Perf;

/// <summary>
/// Measures how long the UI thread is blocked: posts a job every few milliseconds from a background thread and records how late it runs.
/// The longest delay is about the worst input lag a user would have seen.
/// </summary>
public sealed class UIStallProbe : IDisposable
{
    public UIStallProbe(IUIDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _thread = new Thread(Probe) { IsBackground = true, Name = "UI stall probe" };
        _thread.Start();
    }

    /// <summary>
    /// Stops probing
    /// </summary>
    /// <returns>The longest time a probe job waited for the UI thread</returns>
    public TimeSpan Stop()
    {
        _isStopped = true;
        _jobRan.Set();
        _thread.Join();
        return TimeSpan.FromTicks(Interlocked.Read(ref _longestStallTicks));
    }

    public void Dispose()
    {
        // Keeps the event undisposed, as a late probe job may still set it
        if (!_isStopped)
            Stop();
    }

    private void Probe()
    {
        while (!_isStopped)
        {
            var postedTimestamp = Stopwatch.GetTimestamp();
            _dispatcher.Post(() =>
            {
                RecordStall(Stopwatch.GetElapsedTime(postedTimestamp));
                _jobRan.Set();
            });
            // A stall that lasts until the measurement ends is still counted, as stopping waits for the job no longer
            while (!_isStopped && !_jobRan.Wait(ProbeInterval))
                RecordStall(Stopwatch.GetElapsedTime(postedTimestamp));
            _jobRan.Reset();
            Thread.Sleep(ProbeInterval);
        }
    }

    private void RecordStall(TimeSpan stall)
    {
        var ticks = stall.Ticks;
        var longest = Interlocked.Read(ref _longestStallTicks);
        while (ticks > longest)
        {
            var previous = Interlocked.CompareExchange(ref _longestStallTicks, ticks, longest);
            if (previous == longest)
                return;
            longest = previous;
        }
    }

    private readonly IUIDispatcher _dispatcher;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _jobRan = new();
    private volatile bool _isStopped;
    private long _longestStallTicks;

    private static readonly TimeSpan ProbeInterval = TimeSpan.FromMilliseconds(5);
}
