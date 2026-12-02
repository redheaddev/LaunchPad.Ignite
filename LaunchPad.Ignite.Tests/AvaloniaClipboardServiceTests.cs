using LaunchPad.Ignite.App.Services.Clipboard;

namespace LaunchPad.Ignite.Tests;

public sealed class AvaloniaClipboardServiceTests
{
    [Fact]
    public async Task ClipboardExpiryClearsWhenClipboardStillHoldsTheCopiedValue()
    {
        var clipboard = new FakeClipboardAccess { ReadValue = "secret" };
        var timeProvider = new ManualTimeProvider();
        var service = new AvaloniaClipboardService(() => clipboard, timeProvider);

        await service.CopyWithExpiryAsync("secret", TimeSpan.FromMilliseconds(20));

        await timeProvider.TimerCreated.Task.WaitAsync(TimeSpan.FromSeconds(3));
        timeProvider.Advance(TimeSpan.FromMilliseconds(20));
        await clipboard.Cleared.Task.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.Equal(1, clipboard.ClearCount);
    }

    [Fact]
    public async Task ClipboardExpiryLeavesClipboardAloneWhenItChanged()
    {
        var clipboard = new FakeClipboardAccess { ReadValue = "something else" };
        var timeProvider = new ManualTimeProvider();
        var service = new AvaloniaClipboardService(() => clipboard, timeProvider);

        await service.CopyWithExpiryAsync("secret", TimeSpan.FromMilliseconds(20));

        await timeProvider.TimerCreated.Task.WaitAsync(TimeSpan.FromSeconds(3));
        timeProvider.Advance(TimeSpan.FromMilliseconds(20));
        await clipboard.Read.Task.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.Equal(0, clipboard.ClearCount);
    }

    private sealed class FakeClipboardAccess : IClipboardAccess
    {
        public string? ReadValue { get; init; }

        public int ClearCount { get; private set; }

        public TaskCompletionSource Cleared { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Read { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task SetTextAsync(string value) => Task.CompletedTask;

        public Task<string?> GetTextAsync()
        {
            Read.TrySetResult();
            return Task.FromResult(ReadValue);
        }

        public Task ClearAsync()
        {
            ClearCount++;
            Cleared.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _utcNow = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public TaskCompletionSource TimerCreated { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, dueTime, period);
            _timers.Add(timer);
            TimerCreated.TrySetResult();
            return timer;
        }

        public void Advance(TimeSpan amount)
        {
            _utcNow += amount;
            foreach (var timer in _timers.ToArray())
            {
                timer.FireIfDue(_utcNow);
            }
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly ManualTimeProvider _timeProvider;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private DateTimeOffset? _dueTime;
            private TimeSpan _period;
            private bool _disposed;

            public ManualTimer(
                ManualTimeProvider timeProvider,
                TimerCallback callback,
                object? state,
                TimeSpan dueTime,
                TimeSpan period)
            {
                _timeProvider = timeProvider;
                _callback = callback;
                _state = state;
                Change(dueTime, period);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (_disposed)
                {
                    return false;
                }

                _dueTime = dueTime == Timeout.InfiniteTimeSpan
                    ? null
                    : _timeProvider.GetUtcNow() + dueTime;
                _period = period;
                return true;
            }

            public void Dispose()
            {
                _disposed = true;
                _dueTime = null;
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }

            public void FireIfDue(DateTimeOffset now)
            {
                if (_disposed || _dueTime is not { } dueTime || dueTime > now)
                {
                    return;
                }

                _dueTime = _period == Timeout.InfiniteTimeSpan ? null : now + _period;
                _callback(_state);
            }
        }
    }
}
