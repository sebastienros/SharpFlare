#if SHARPFLARE_WASI
using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SharpFlare.Interop;

internal enum WasiReturnKind : int
{
    Error = -1,
    Void = 0,
    Bool = 1,
    Int32 = 2,
    Float64 = 3,
    NullableFloat64 = 4,
    Handle = 5,
    String = 6,
    Bytes = 7,
    StringArray = 8,
    HandleArray = 9,
}

internal enum WasiCallbackKind : byte
{
    OneShotHandle = 1,
    WsMessage = 2,
    WsClose = 3,
    WsError = 4,
}

[StructLayout(LayoutKind.Explicit, Size = 16)]
internal struct WasiReturnSlot
{
    [FieldOffset(0)] public int Kind;
    [FieldOffset(4)] public int Aux;
    [FieldOffset(8)] public double F64;
    [FieldOffset(8)] public int Ptr;
}

internal struct WasiArgPacker : IDisposable
{
    private byte[]? _rented;
    private int _pos;
    private byte _count;

    private Span<byte> EnsureSpan(int needed)
    {
        if (_rented is null)
        {
            var initial = Math.Max(256, needed + 1);
            _rented = ArrayPool<byte>.Shared.Rent(initial);
            _pos = 1; // byte 0 holds argument count
        }
        else if (_pos + needed > _rented.Length)
        {
            var next = ArrayPool<byte>.Shared.Rent(Math.Max(_rented.Length * 2, _pos + needed));
            _rented.AsSpan(0, _pos).CopyTo(next);
            ArrayPool<byte>.Shared.Return(_rented);
            _rented = next;
        }
        return _rented.AsSpan(_pos, needed);
    }

    public void AddNull()
    {
        var span = EnsureSpan(1);
        span[0] = 0;
        _pos += 1;
        _count++;
    }

    public void AddBool(bool value)
    {
        var span = EnsureSpan(2);
        span[0] = 1;
        span[1] = value ? (byte)1 : (byte)0;
        _pos += 2;
        _count++;
    }

    public void AddInt32(int value)
    {
        var span = EnsureSpan(5);
        span[0] = 2;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), value);
        _pos += 5;
        _count++;
    }

    public void AddNullableInt32(int? value)
    {
        if (value.HasValue) AddInt32(value.GetValueOrDefault());
        else AddNull();
    }

    public void AddFloat64(double value)
    {
        var span = EnsureSpan(9);
        span[0] = 3;
        BinaryPrimitives.WriteDoubleLittleEndian(span.Slice(1, 8), value);
        _pos += 9;
        _count++;
    }

    public void AddHandle(WasiJsHandle? handle)
    {
        if (handle is null)
        {
            AddNull();
            return;
        }
        var span = EnsureSpan(5);
        span[0] = 4;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), handle.Id);
        _pos += 5;
        _count++;
    }

    public void AddString(string? value)
    {
        if (value is null)
        {
            AddNull();
            return;
        }
        var maxBytes = Encoding.UTF8.GetMaxByteCount(value.Length);
        var span = EnsureSpan(5 + maxBytes);
        span[0] = 5;
        var written = Encoding.UTF8.GetBytes(value.AsSpan(), span.Slice(5));
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), written);
        _pos += 5 + written;
        _count++;
    }

    public void AddBytes(byte[]? value)
    {
        if (value is null)
        {
            AddNull();
            return;
        }
        var span = EnsureSpan(5 + value.Length);
        span[0] = 6;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), value.Length);
        value.AsSpan().CopyTo(span.Slice(5));
        _pos += 5 + value.Length;
        _count++;
    }

    public void AddStringArray(string[]? values)
    {
        if (values is null)
        {
            AddNull();
            return;
        }
        var header = EnsureSpan(5);
        header[0] = 7;
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(1, 4), values.Length);
        _pos += 5;

        foreach (var item in values)
        {
            var str = item ?? string.Empty;
            var maxBytes = Encoding.UTF8.GetMaxByteCount(str.Length);
            var span = EnsureSpan(4 + maxBytes);
            var written = Encoding.UTF8.GetBytes(str.AsSpan(), span.Slice(4));
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(0, 4), written);
            _pos += 4 + written;
        }
        _count++;
    }

    public void AddHandleArray(WasiJsHandle[] values)
    {
        var span = EnsureSpan(5 + values.Length * 4);
        span[0] = 8;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), values.Length);
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(5 + i * 4, 4), values[i].Id);
        }
        _pos += 5 + values.Length * 4;
        _count++;
    }

    public void AddFloat64Array(double[] values)
    {
        var span = EnsureSpan(5 + values.Length * 8);
        span[0] = 9;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), values.Length);
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(span.Slice(5 + i * 8, 8), values[i]);
        }
        _pos += 5 + values.Length * 8;
        _count++;
    }

    public void AddCallback(int callbackId, WasiCallbackKind kind)
    {
        var span = EnsureSpan(6);
        span[0] = 10;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(1, 4), callbackId);
        span[5] = (byte)kind;
        _pos += 6;
        _count++;
    }

    public readonly ReadOnlySpan<byte> Finish()
    {
        if (_rented is null)
        {
            return ReadOnlySpan<byte>.Empty;
        }
        _rented[0] = _count;
        return _rented.AsSpan(0, _pos);
    }

    public void Dispose()
    {
        var buf = _rented;
        _rented = null;
        if (buf is not null)
        {
            ArrayPool<byte>.Shared.Return(buf);
        }
    }
}

internal static unsafe class WasiHostRuntime
{
    internal const string HostModule = "sharpflare.host";

    [DllImport(HostModule, EntryPoint = "invoke_sync")]
    [WasmImportLinkage]
    private static extern void HostInvokeSync(
        byte* methodPtr,
        int methodLen,
        int expectedReturnKind,
        byte* argsPtr,
        int argsLen,
        WasiReturnSlot* retSlot);

    [DllImport(HostModule, EntryPoint = "invoke_async")]
    [WasmImportLinkage]
    private static extern void HostInvokeAsync(
        byte* methodPtr,
        int methodLen,
        int expectedReturnKind,
        byte* argsPtr,
        int argsLen,
        int promiseId);

    [DllImport(HostModule, EntryPoint = "release_handle")]
    [WasmImportLinkage]
    private static extern void HostReleaseHandle(int handleId);

    [DllImport(HostModule, EntryPoint = "resolve_export")]
    [WasmImportLinkage]
    internal static extern void HostResolveExport(int callId, int handleId);

    [DllImport(HostModule, EntryPoint = "reject_export")]
    [WasmImportLinkage]
    private static extern void HostRejectExport(int callId, byte* messagePtr, int messageLen);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "PollWasiEventLoopUntilResolvedVoid")]
    private static extern void PollWasiEventLoopUntilResolvedVoid(Thread? thread, Task mainTask);

    private abstract class PendingPromise
    {
        public abstract WasiReturnKind ExpectedKind { get; }
        public abstract void Complete(ref WasiReturnSlot slot);
    }

    private sealed class PendingVoidPromise : PendingPromise
    {
        public readonly TaskCompletionSource Tcs = new();
        public override WasiReturnKind ExpectedKind => WasiReturnKind.Void;

        public override void Complete(ref WasiReturnSlot slot)
        {
            try
            {
                ThrowIfError(ref slot);
                Tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                Tcs.TrySetException(ex);
            }
        }
    }

    private sealed class PendingTypedPromise<T>(WasiReturnKind expectedKind) : PendingPromise
    {
        public readonly TaskCompletionSource<T> Tcs = new();
        public override WasiReturnKind ExpectedKind { get; } = expectedKind;

        public override void Complete(ref WasiReturnSlot slot)
        {
            try
            {
                var result = DecodeReturnValue<T>(ExpectedKind, ref slot);
                Tcs.TrySetResult(result);
            }
            catch (Exception ex)
            {
                Tcs.TrySetException(ex);
            }
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentQueue<int> FinalizedHandles = new();
    private static readonly Dictionary<int, PendingPromise> PendingPromises = new();
    private static readonly Dictionary<int, Delegate> Callbacks = new();
    private static int _nextPromiseId = 1;
    private static int _nextCallbackId = 1;
    private static bool _pumping;

    public static void EnqueueFinalizedHandle(int handleId)
    {
        if (handleId > 0)
        {
            FinalizedHandles.Enqueue(handleId);
        }
    }

    private static void DrainFinalizedHandles()
    {
        while (FinalizedHandles.TryDequeue(out var id))
        {
            HostReleaseHandle(id);
        }
    }

    public static void ReleaseHandle(int handleId)
    {
        if (handleId > 0)
        {
            HostReleaseHandle(handleId);
        }
        DrainFinalizedHandles();
    }

    public static void RejectExport(int callId, Exception ex)
    {
        var text = ex.ToString();
        var bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* ptr = bytes)
        {
            HostRejectExport(callId, ptr, bytes.Length);
        }
    }

    public static int RegisterCallback(Delegate callback)
    {
        var id = _nextCallbackId++;
        Callbacks[id] = callback;
        return id;
    }

    public static void DrainEventLoop()
    {
        if (_pumping)
        {
            return;
        }
        _pumping = true;
        try
        {
            for (var i = 0; i < 4 && ThreadPool.PendingWorkItemCount > 0; i++)
            {
                var marker = new TaskCompletionSource();
                ThreadPool.UnsafeQueueUserWorkItem(
                    static state => ((TaskCompletionSource)state!).SetResult(),
                    marker,
                    preferLocal: false);
                PollWasiEventLoopUntilResolvedVoid(null, marker.Task);
            }
            DrainFinalizedHandles();
        }
        finally
        {
            _pumping = false;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "sharpflare_alloc")]
    public static int AllocUnmanaged(int byteLength)
    {
        if (byteLength <= 0)
        {
            return 0;
        }
        return (int)(nint)NativeMemory.Alloc((nuint)byteLength);
    }

    [UnmanagedCallersOnly(EntryPoint = "sharpflare_free")]
    public static void FreeUnmanaged(int ptr)
    {
        if (ptr != 0)
        {
            NativeMemory.Free((void*)(nint)ptr);
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "sharpflare_pump")]
    public static void PumpExport() => DrainEventLoop();

    [UnmanagedCallersOnly(EntryPoint = "sharpflare_complete_promise")]
    public static void CompletePromiseExport(int promiseId, int kind, int aux, int ptr, double f64)
    {
        var slot = new WasiReturnSlot
        {
            Kind = kind,
            Aux = aux,
        };
        if (kind is (int)WasiReturnKind.Float64 or (int)WasiReturnKind.NullableFloat64)
        {
            slot.F64 = f64;
        }
        else
        {
            slot.Ptr = ptr;
        }

        try
        {
            if (PendingPromises.Remove(promiseId, out var pending))
            {
                pending.Complete(ref slot);
            }
            else if (slot.Ptr != 0 && (kind is (int)WasiReturnKind.Error or (int)WasiReturnKind.String or (int)WasiReturnKind.Bytes or (int)WasiReturnKind.StringArray or (int)WasiReturnKind.HandleArray))
            {
                NativeMemory.Free((void*)(nint)slot.Ptr);
            }
        }
        finally
        {
            DrainEventLoop();
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "sharpflare_invoke_callback")]
    public static void InvokeCallbackExport(
        int callbackId,
        int kind,
        int intArg,
        int boolArg,
        byte* textPtr,
        int textLen,
        byte* bytesPtr,
        int bytesLen)
    {
        try
        {
            if (!Callbacks.TryGetValue(callbackId, out var del))
            {
                return;
            }

            switch ((WasiCallbackKind)kind)
            {
                case WasiCallbackKind.OneShotHandle:
                    Callbacks.Remove(callbackId);
                    ((Action<WasiJsHandle>)del)(new WasiJsHandle(intArg));
                    break;

                case WasiCallbackKind.WsMessage:
                {
                    var text = textLen < 0 ? null : (textLen == 0 ? string.Empty : Encoding.UTF8.GetString(textPtr, textLen));
                    byte[]? bytes = null;
                    if (bytesLen >= 0)
                    {
                        bytes = bytesLen == 0 ? [] : new ReadOnlySpan<byte>(bytesPtr, bytesLen).ToArray();
                    }
                    ((Action<string?, byte[]?>)del)(text, bytes);
                    break;
                }

                case WasiCallbackKind.WsClose:
                {
                    var reason = textLen <= 0 ? string.Empty : Encoding.UTF8.GetString(textPtr, textLen);
                    ((Action<int, string, bool>)del)(intArg, reason, boolArg != 0);
                    break;
                }

                case WasiCallbackKind.WsError:
                {
                    var err = textLen <= 0 ? "WebSocket error" : Encoding.UTF8.GetString(textPtr, textLen);
                    ((Action<string>)del)(err);
                    break;
                }
            }
        }
        finally
        {
            DrainEventLoop();
        }
    }

    public static void InvokeSyncVoid(ReadOnlySpan<byte> method, in WasiArgPacker args)
    {
        var packed = args.Finish();
        WasiReturnSlot slot = default;
        fixed (byte* mPtr = method)
        fixed (byte* aPtr = packed)
        {
            HostInvokeSync(mPtr, method.Length, (int)WasiReturnKind.Void, aPtr, packed.Length, &slot);
        }
        ThrowIfError(ref slot);
    }

    public static T InvokeSync<T>(ReadOnlySpan<byte> method, WasiReturnKind expectedKind, in WasiArgPacker args)
    {
        var packed = args.Finish();
        WasiReturnSlot slot = default;
        fixed (byte* mPtr = method)
        fixed (byte* aPtr = packed)
        {
            HostInvokeSync(mPtr, method.Length, (int)expectedKind, aPtr, packed.Length, &slot);
        }
        return DecodeReturnValue<T>(expectedKind, ref slot);
    }

    public static Task InvokeAsyncVoid(ReadOnlySpan<byte> method, in WasiArgPacker args)
    {
        var packed = args.Finish();
        var id = _nextPromiseId++;
        var pending = new PendingVoidPromise();
        PendingPromises[id] = pending;
        fixed (byte* mPtr = method)
        fixed (byte* aPtr = packed)
        {
            HostInvokeAsync(mPtr, method.Length, (int)WasiReturnKind.Void, aPtr, packed.Length, id);
        }
        return pending.Tcs.Task;
    }

    public static Task<T> InvokeAsync<T>(ReadOnlySpan<byte> method, WasiReturnKind expectedKind, in WasiArgPacker args)
    {
        var packed = args.Finish();
        var id = _nextPromiseId++;
        var pending = new PendingTypedPromise<T>(expectedKind);
        PendingPromises[id] = pending;
        fixed (byte* mPtr = method)
        fixed (byte* aPtr = packed)
        {
            HostInvokeAsync(mPtr, method.Length, (int)expectedKind, aPtr, packed.Length, id);
        }
        return pending.Tcs.Task;
    }

    private static void ThrowIfError(ref WasiReturnSlot slot)
    {
        if (slot.Kind != (int)WasiReturnKind.Error)
        {
            return;
        }

        var ptr = slot.Ptr;
        var len = slot.Aux;
        slot.Ptr = 0;
        try
        {
            var message = ptr != 0 && len > 0
                ? Encoding.UTF8.GetString((byte*)(nint)ptr, len)
                : "JavaScript host operation failed.";
            throw new SharpFlareException(message);
        }
        finally
        {
            if (ptr != 0)
            {
                NativeMemory.Free((void*)(nint)ptr);
            }
        }
    }

    private static T DecodeReturnValue<T>(WasiReturnKind expectedKind, ref WasiReturnSlot slot)
    {
        ThrowIfError(ref slot);

        switch (expectedKind)
        {
            case WasiReturnKind.Bool:
            {
                var v = slot.Aux != 0;
                return Unsafe.As<bool, T>(ref v);
            }
            case WasiReturnKind.Int32:
            {
                var v = slot.Aux;
                return Unsafe.As<int, T>(ref v);
            }
            case WasiReturnKind.Float64:
            {
                var v = slot.F64;
                return Unsafe.As<double, T>(ref v);
            }
            case WasiReturnKind.NullableFloat64:
            {
                double? v = slot.Aux != 0 ? slot.F64 : null;
                return Unsafe.As<double?, T>(ref v);
            }
            case WasiReturnKind.Handle:
            {
                var v = WasiJsHandle.FromNullableId(slot.Aux);
                return Unsafe.As<WasiJsHandle?, T>(ref v)!;
            }
            case WasiReturnKind.String:
            {
                var ptr = slot.Ptr;
                var len = slot.Aux;
                slot.Ptr = 0;
                try
                {
                    string? v = len < 0
                        ? null
                        : (len == 0 ? string.Empty : Encoding.UTF8.GetString((byte*)(nint)ptr, len));
                    return Unsafe.As<string?, T>(ref v)!;
                }
                finally
                {
                    if (ptr != 0)
                    {
                        NativeMemory.Free((void*)(nint)ptr);
                    }
                }
            }
            case WasiReturnKind.Bytes:
            {
                var ptr = slot.Ptr;
                var len = slot.Aux;
                slot.Ptr = 0;
                try
                {
                    byte[]? v = len < 0
                        ? null
                        : (len == 0 ? [] : new ReadOnlySpan<byte>((void*)(nint)ptr, len).ToArray());
                    return Unsafe.As<byte[]?, T>(ref v)!;
                }
                finally
                {
                    if (ptr != 0)
                    {
                        NativeMemory.Free((void*)(nint)ptr);
                    }
                }
            }
            case WasiReturnKind.StringArray:
            {
                var ptr = slot.Ptr;
                var count = slot.Aux;
                slot.Ptr = 0;
                try
                {
                    if (count <= 0 || ptr == 0)
                    {
                        string[] empty = [];
                        return Unsafe.As<string[], T>(ref empty);
                    }

                    var result = new string[count];
                    var cursor = (byte*)(nint)ptr;
                    for (var i = 0; i < count; i++)
                    {
                        var strLen = BinaryPrimitives.ReadInt32LittleEndian(new ReadOnlySpan<byte>(cursor, 4));
                        cursor += 4;
                        result[i] = strLen <= 0 ? string.Empty : Encoding.UTF8.GetString(cursor, strLen);
                        cursor += strLen;
                    }
                    return Unsafe.As<string[], T>(ref result);
                }
                finally
                {
                    if (ptr != 0)
                    {
                        NativeMemory.Free((void*)(nint)ptr);
                    }
                }
            }
            case WasiReturnKind.HandleArray:
            {
                var ptr = slot.Ptr;
                var count = slot.Aux;
                slot.Ptr = 0;
                try
                {
                    if (count <= 0 || ptr == 0)
                    {
                        WasiJsHandle[] empty = [];
                        return Unsafe.As<WasiJsHandle[], T>(ref empty);
                    }

                    var result = new WasiJsHandle[count];
                    var cursor = (byte*)(nint)ptr;
                    for (var i = 0; i < count; i++)
                    {
                        var id = BinaryPrimitives.ReadInt32LittleEndian(new ReadOnlySpan<byte>(cursor + i * 4, 4));
                        result[i] = new WasiJsHandle(id);
                    }
                    return Unsafe.As<WasiJsHandle[], T>(ref result);
                }
                finally
                {
                    if (ptr != 0)
                    {
                        NativeMemory.Free((void*)(nint)ptr);
                    }
                }
            }
            default:
                throw new InvalidOperationException($"Unsupported WASI return kind '{expectedKind}'.");
        }
    }
}
#endif
