using System.Diagnostics;

namespace AutoCamBrightness.Ui;

/// <summary>
/// Shared background worker that applies screen brightness changes throttled (~50 ms, latest value wins)
/// and supports live preview with restoring the pre-drag screen brightness.
/// </summary>
internal sealed class BrightnessPreview : IDisposable
{
    private const int ThrottleMs = 50;

    private readonly object _lock = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;

    private int? _pendingBrightness;
    private bool _needCaptureRestore;
    private int? _fallbackRestore;
    private int? _savedRestore;
    private bool _clearSavedOnApply;

    public BrightnessPreview()
    {
        _thread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "BrightnessApplyWorker"
        };
        _thread.Start();
    }

    public void Enqueue(int value)
    {
        int clamped = Math.Clamp(value, 0, 100);
        lock (_lock)
        {
            _needCaptureRestore = false;
            _fallbackRestore = null;
            _savedRestore = null;
            _clearSavedOnApply = false;
            _pendingBrightness = clamped;
        }
        _signal.Set();
    }

    public void BeginPreview(int? fallbackBrightness)
    {
        lock (_lock)
        {
            _clearSavedOnApply = false;
            if (!_savedRestore.HasValue)
            {
                _needCaptureRestore = true;
                _fallbackRestore = fallbackBrightness.HasValue
                    ? Math.Clamp(fallbackBrightness.Value, 0, 100)
                    : null;
            }
        }
    }

    public void UpdatePreview(int value)
    {
        int clamped = Math.Clamp(value, 0, 100);
        lock (_lock)
        {
            _clearSavedOnApply = false;
            _pendingBrightness = clamped;
        }
        _signal.Set();
    }

    public void EndPreview()
    {
        bool shouldSignal = false;
        lock (_lock)
        {
            if (_needCaptureRestore && !_savedRestore.HasValue)
            {
                _needCaptureRestore = false;
                _fallbackRestore = null;
                _pendingBrightness = null;
                return;
            }

            _needCaptureRestore = false;
            if (_savedRestore.HasValue)
            {
                _pendingBrightness = _savedRestore.Value;
                _clearSavedOnApply = true;
                shouldSignal = true;
            }
        }
        if (shouldSignal)
        {
            _signal.Set();
        }
    }

    private void WorkerLoop()
    {
        long lastApplyTimestamp = 0;

        while (!_cts.IsCancellationRequested)
        {
            _signal.WaitOne();
            if (_cts.IsCancellationRequested) break;

            while (!_cts.IsCancellationRequested)
            {
                int? nextVal;
                bool captureRestore;
                int? fallback;
                bool clearAfter;

                lock (_lock)
                {
                    nextVal = _pendingBrightness;
                    _pendingBrightness = null;
                    captureRestore = _needCaptureRestore;
                    fallback = _fallbackRestore;
                    clearAfter = _clearSavedOnApply;
                }

                if (!nextVal.HasValue) break;

                if (captureRestore)
                {
                    int? captured = BrightnessController.TryGetBrightness(out int actual, out _)
                        ? Math.Clamp(actual, 0, 100)
                        : fallback;
                    lock (_lock)
                    {
                        if (!_needCaptureRestore)
                        {
                            continue;
                        }
                        _savedRestore = captured;
                        _needCaptureRestore = false;
                        _fallbackRestore = null;
                        if (_pendingBrightness.HasValue)
                        {
                            nextVal = _pendingBrightness;
                            _pendingBrightness = null;
                            clearAfter = _clearSavedOnApply;
                        }
                    }
                }

                if (lastApplyTimestamp != 0)
                {
                    double elapsedMs = Stopwatch.GetElapsedTime(lastApplyTimestamp).TotalMilliseconds;
                    int waitMs = (int)Math.Ceiling(ThrottleMs - elapsedMs);
                    if (waitMs > 0)
                    {
                        Thread.Sleep(waitMs);
                        lock (_lock)
                        {
                            if (_pendingBrightness.HasValue)
                            {
                                nextVal = _pendingBrightness;
                                _pendingBrightness = null;
                                clearAfter = _clearSavedOnApply;
                            }
                        }
                    }
                }

                BrightnessController.TrySetBrightness(nextVal.Value, null, smooth: false, out _);
                lastApplyTimestamp = Stopwatch.GetTimestamp();

                if (clearAfter)
                {
                    lock (_lock)
                    {
                        if (_clearSavedOnApply && !_pendingBrightness.HasValue)
                        {
                            _savedRestore = null;
                            _clearSavedOnApply = false;
                        }
                    }
                }
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _signal.Set();
        _cts.Dispose();
        _signal.Dispose();
    }
}
