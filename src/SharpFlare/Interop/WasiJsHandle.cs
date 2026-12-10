#if SHARPFLARE_WASI
using System.Threading;

namespace SharpFlare.Interop;

/// <summary>
/// Wraps an integer slot into the JavaScript host handle table for .NET 12 NativeAOT WASI builds.
/// Disposing (or finalization) releases the underlying JS reference in the host table so V8 can garbage-collect it.
/// </summary>
internal sealed class WasiJsHandle : IDisposable
{
    private int _disposed;

    public int Id { get; }

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public WasiJsHandle(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "WASI JS handle ID must be positive.");
        }
        Id = id;
    }

    ~WasiJsHandle()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            WasiHostRuntime.EnqueueFinalizedHandle(Id);
        }
    }

    public static WasiJsHandle? FromNullableId(int id)
        => id > 0 ? new WasiJsHandle(id) : null;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }
        GC.SuppressFinalize(this);
        WasiHostRuntime.ReleaseHandle(Id);
    }
}
#endif
