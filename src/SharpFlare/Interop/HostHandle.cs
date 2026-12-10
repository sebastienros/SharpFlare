#if NETWASM
global using HostHandle = System.Runtime.InteropServices.JavaScript.JSObject;
#elif SHARPFLARE_WASI
global using HostHandle = SharpFlare.Interop.WasiJsHandle;
#else
global using HostHandle = SharpFlare.Interop.DesktopJsHandle;
#endif
