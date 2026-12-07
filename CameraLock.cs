namespace AutoCamBrightness;

/// <summary>
/// Cross-process lock ensuring only one AutoCamBrightness measurement accesses the camera at a time.
/// </summary>
internal static class CameraLock
{
    private const string MutexName = @"Local\AutoCamBrightness_Camera";

    public static IDisposable? TryAcquire(int timeoutMs)
    {
        var mutex = new Mutex(initiallyOwned: false, name: MutexName);
        try
        {
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(timeoutMs);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                mutex.Dispose();
                return null;
            }

            return new Releaser(mutex);
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    private sealed class Releaser : IDisposable
    {
        private Mutex? _mutex;

        public Releaser(Mutex mutex) => _mutex = mutex;

        public void Dispose()
        {
            Mutex? m = Interlocked.Exchange(ref _mutex, null);
            if (m is null)
            {
                return;
            }

            try
            {
                m.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Ignore if mutex ownership was already lost
            }
            finally
            {
                m.Dispose();
            }
        }
    }
}
