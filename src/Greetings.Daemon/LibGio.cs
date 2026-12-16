// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class LibGio
{
    internal const string Library = "libgio-2.0.so.0";

    internal const string ObjectLibrary = "libgobject-2.0.so.0";

    internal const string GlibLibrary = "libglib-2.0.so.0";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void MethodCall(IntPtr connection, IntPtr sender, IntPtr path, IntPtr iface, IntPtr method, IntPtr parameters, IntPtr invocation, IntPtr data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int NewConnection(IntPtr server, IntPtr connection, IntPtr data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int Authorize(IntPtr observer, IntPtr stream, IntPtr credentials, IntPtr data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void ConnectionClosed(IntPtr connection, int remotePeerVanished, IntPtr error, IntPtr data);

    internal static string Text(IntPtr value) =>
        value == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(value) ?? string.Empty;

    internal static string ErrorMessage(IntPtr error) =>
        error == IntPtr.Zero ? string.Empty : Text(Marshal.ReadIntPtr(error, 8));

    internal static void FreeError(IntPtr error)
    {
        if (error != IntPtr.Zero)
        {
            g_error_free(error);
        }
    }

    [DllImport(Library, EntryPoint = "g_dbus_auth_observer_new")]
    internal static extern IntPtr AuthObserverNew();

    [DllImport(Library, EntryPoint = "g_credentials_get_unix_user")]
    internal static extern uint CredentialsUnixUser(IntPtr credentials, out IntPtr error);

    [DllImport(Library, EntryPoint = "g_dbus_server_new_sync")]
    internal static extern IntPtr ServerNew(string address, uint flags, string guid, IntPtr observer, IntPtr cancellable, out IntPtr error);

    [DllImport(Library, EntryPoint = "g_dbus_server_get_client_address")]
    internal static extern IntPtr ServerClientAddress(IntPtr server);

    [DllImport(Library, EntryPoint = "g_dbus_server_start")]
    internal static extern void ServerStart(IntPtr server);

    [DllImport(Library, EntryPoint = "g_dbus_server_stop")]
    internal static extern void ServerStop(IntPtr server);

    [DllImport(Library, EntryPoint = "g_dbus_node_info_new_for_xml")]
    internal static extern IntPtr NodeInfoNew(string xml, out IntPtr error);

    [DllImport(Library, EntryPoint = "g_dbus_node_info_unref")]
    internal static extern void NodeInfoUnref(IntPtr node);

    [DllImport(Library, EntryPoint = "g_dbus_connection_get_peer_credentials")]
    internal static extern IntPtr ConnectionPeerCredentials(IntPtr connection);

    [DllImport(Library, EntryPoint = "g_dbus_connection_close")]
    internal static extern void ConnectionClose(IntPtr connection, IntPtr cancellable, IntPtr callback, IntPtr userData);

    [DllImport(Library, EntryPoint = "g_dbus_connection_register_object")]
    internal static extern int ConnectionRegisterObject(IntPtr connection, string path, IntPtr interfaceInfo, IntPtr vtable, IntPtr userData, IntPtr destroy, out IntPtr error);

    [DllImport(Library, EntryPoint = "g_dbus_method_invocation_return_value")]
    internal static extern void InvocationReturnValue(IntPtr invocation, IntPtr parameters);

    [DllImport(Library, EntryPoint = "g_dbus_method_invocation_return_dbus_error")]
    internal static extern void InvocationReturnError(IntPtr invocation, string name, string message);

    [DllImport(Library, EntryPoint = "g_dbus_connection_emit_signal")]
    internal static extern int ConnectionEmitSignal(IntPtr connection, string? destination, string path, string interfaceName, string signalName, IntPtr parameters, out IntPtr error);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_new_string")]
    internal static extern IntPtr VariantNewString(string value);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_new_tuple")]
    internal static extern IntPtr VariantNewTuple(IntPtr[] children, nuint count);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_get_child_value")]
    internal static extern IntPtr VariantGetChild(IntPtr value, nuint index);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_get_string")]
    internal static extern IntPtr VariantGetString(IntPtr value, IntPtr length);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_n_children")]
    internal static extern nuint VariantChildCount(IntPtr value);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_ref")]
    internal static extern IntPtr VariantRef(IntPtr value);

    [DllImport(GlibLibrary, EntryPoint = "g_variant_unref")]
    internal static extern void VariantUnref(IntPtr value);

    [DllImport("libc", EntryPoint = "strcmp")]
    internal static extern int Compare(IntPtr left, IntPtr right);

    [DllImport(ObjectLibrary, EntryPoint = "g_signal_connect_data")]
    internal static extern nuint SignalConnect(IntPtr instance, string signal, IntPtr handler, IntPtr data, IntPtr destroy, uint flags);

    [DllImport(ObjectLibrary, EntryPoint = "g_object_ref")]
    internal static extern IntPtr ObjectRef(IntPtr obj);

    [DllImport(ObjectLibrary, EntryPoint = "g_object_unref")]
    internal static extern void ObjectUnref(IntPtr obj);

    [DllImport(GlibLibrary, EntryPoint = "g_error_free")]
    private static extern void g_error_free(IntPtr error);

    [DllImport(GlibLibrary, EntryPoint = "g_main_loop_new")]
    internal static extern IntPtr MainLoopNew(IntPtr context, int running);

    [DllImport(GlibLibrary, EntryPoint = "g_main_loop_run")]
    internal static extern void MainLoopRun(IntPtr loop);

    [DllImport(GlibLibrary, EntryPoint = "g_main_loop_quit")]
    internal static extern void MainLoopQuit(IntPtr loop);

    [DllImport(GlibLibrary, EntryPoint = "g_main_loop_unref")]
    internal static extern void MainLoopUnref(IntPtr loop);
}
