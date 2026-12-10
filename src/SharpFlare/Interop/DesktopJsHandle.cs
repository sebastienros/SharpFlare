#if !NETWASM && !SHARPFLARE_WASI
namespace SharpFlare.Interop;

internal sealed class DesktopJsHandle : IDisposable
{
    private readonly Action? _onDispose;

    public object Target { get; }
    public bool IsDisposed { get; private set; }

    public DesktopJsHandle(object target, Action? onDispose = null)
    {
        Target = target ?? throw new ArgumentNullException(nameof(target));
        _onDispose = onDispose;
    }

    public T As<T>() where T : class
        => Target as T ?? throw new InvalidOperationException($"Expected desktop handle target of type '{typeof(T).Name}', found '{Target.GetType().Name}'.");

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        _onDispose?.Invoke();
    }
}
#endif
