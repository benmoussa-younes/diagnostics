// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Engine;

namespace Diagnostics.Core.Tests.Fakes;

internal sealed class FakeClock : IDiagnosticsClock
{
    private readonly object _gate = new();
    private readonly List<PendingDelay> _pending = [];

    public FakeClock(DateTimeOffset? start = null)
    {
        UtcNow = start ?? new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    }

    public DateTimeOffset UtcNow { get; private set; }

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new PendingDelay(UtcNow + delay, completion);

        lock (_gate)
        {
            _pending.Add(pending);
        }

        if (cancellationToken.CanBeCanceled)
        {
            pending.Registration = cancellationToken.Register(() =>
            {
                lock (_gate)
                {
                    _pending.Remove(pending);
                }

                completion.TrySetCanceled(cancellationToken);
            });
        }

        return completion.Task;
    }

    public void Advance(TimeSpan delta)
    {
        List<PendingDelay> due;

        lock (_gate)
        {
            UtcNow = UtcNow.Add(delta);
            due = _pending.Where(item => item.Due <= UtcNow).ToList();

            foreach (var item in due)
            {
                _pending.Remove(item);
            }
        }

        foreach (var item in due)
        {
            item.Registration.Dispose();
            item.Completion.TrySetResult();
        }
    }

    private sealed class PendingDelay(DateTimeOffset due, TaskCompletionSource completion)
    {
        public DateTimeOffset Due { get; } = due;

        public TaskCompletionSource Completion { get; } = completion;

        public CancellationTokenRegistration Registration { get; set; }
    }
}
