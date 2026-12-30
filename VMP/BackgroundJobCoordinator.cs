using System;
using System.Threading;
using System.Threading.Tasks;

namespace VMP;

/// <summary>
/// Coordinates one background analysis job at a time. Intended for future thumbnail,
/// chapter-inspection, and intro/credits analysis work; it does not start jobs by itself.
/// </summary>
public sealed class BackgroundJobCoordinator : IDisposable
{
    private readonly SemaphoreSlim _singleJobGate = new(1, 1);
    private readonly object _sync = new();
    private CancellationTokenSource? _activeCancellation;
    private bool _disposed;

    public bool IsRunning
    {
        get
        {
            lock (_sync)
                return _activeCancellation is not null;
        }
    }

    public void CancelCurrent()
    {
        lock (_sync)
            _activeCancellation?.Cancel();
    }

    public async Task<TResult> RunAsync<TResult>(
        Func<CancellationToken, IProgress<double>, Task<TResult>> work,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _singleJobGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        CancellationTokenSource? linkedCancellation = null;
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (_sync)
                _activeCancellation = linkedCancellation;

            var safeProgress = new Progress<double>(value =>
            {
                if (progress is not null)
                    progress.Report(Math.Clamp(value, 0d, 1d));
            });

            linkedCancellation.Token.ThrowIfCancellationRequested();
            return await Task.Run(
                () => work(linkedCancellation.Token, safeProgress),
                linkedCancellation.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_activeCancellation, linkedCancellation))
                    _activeCancellation = null;
            }

            linkedCancellation?.Dispose();
            _singleJobGate.Release();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            _activeCancellation?.Cancel();
        }
    }
}
