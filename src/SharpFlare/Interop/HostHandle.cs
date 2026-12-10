#if NETWASM
global using HostHandle = System.Runtime.InteropServices.JavaScript.JSObject;
#else
global using HostHandle = SharpFlare.Interop.DesktopJsHandle;
#endif
