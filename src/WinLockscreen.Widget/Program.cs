using System;
using System.Runtime.InteropServices;
using WinLockscreen.Widget;
using WinLockscreen.Widget.Com;

// Entry point of the widget provider. Windows starts this exe on demand (when a widget is
// pinned or the board / lock screen needs fresh content), we register our class factory,
// and we stay alive until the last widget is removed.

[DllImport("kernel32.dll")]
static extern IntPtr GetConsoleWindow();

[DllImport("ole32.dll")]
static extern int CoRegisterClassObject(
    [MarshalAs(UnmanagedType.LPStruct)] Guid rclsid,
    [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
    uint dwClsContext,
    uint flags,
    out uint lpdwRegister);

[DllImport("ole32.dll")]
static extern int CoRevokeClassObject(uint dwRegister);

const uint CLSCTX_LOCAL_SERVER = 0x4;
const uint REGCLS_MULTIPLEUSE = 0x1;

// Must match <com:Class Id="..."> and <CreateInstance ClassId="..."> in Package.appxmanifest.
var clsid = Guid.Parse("F45D9146-A3E8-48F3-8D5F-9DF91CB73C9E");

WinRT.ComWrappersSupport.InitializeComWrappers();
var factory = new WidgetProviderFactory<WidgetProvider>();
Marshal.ThrowExceptionForHR(CoRegisterClassObject(clsid, factory, CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, out var cookie));

try
{
    if (GetConsoleWindow() != IntPtr.Zero)
    {
        // Only when started from a console (debugging).
        Console.WriteLine("Widget provider registered. Press ENTER to exit.");
        Console.ReadLine();
    }
    else
    {
        WidgetProvider.EmptyWidgetListEvent.WaitOne();
    }
}
finally
{
    CoRevokeClassObject(cookie);
    GC.KeepAlive(factory);
}
