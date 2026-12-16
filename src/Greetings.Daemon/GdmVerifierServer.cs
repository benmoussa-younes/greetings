// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed unsafe class GdmVerifierServer : IDisposable
{
    private const string SessionPath = "/org/gnome/DisplayManager/Session";

    private const string InterfaceName = "org.gnome.DisplayManager.UserVerifier";

    private const string SwitchableService = "gdm-switchable-auth";

    private const int StartBudget = 3000;

    private const int RingCapacity = 64;

    private const string Xml = """
<node>
  <interface name="org.gnome.DisplayManager.UserVerifier">
    <method name="EnableExtensions"><arg name="extensions" direction="in" type="as"/></method>
    <method name="BeginVerification"><arg name="service_name" direction="in" type="s"/></method>
    <method name="BeginVerificationForUser">
      <arg name="service_name" direction="in" type="s"/>
      <arg name="username" direction="in" type="s"/>
    </method>
    <method name="AnswerQuery">
      <arg name="service_name" direction="in" type="s"/>
      <arg name="answer" direction="in" type="s"/>
    </method>
    <method name="Cancel"/>
    <signal name="ConversationStarted"><arg name="service_name" type="s"/></signal>
    <signal name="ConversationStopped"><arg name="service_name" type="s"/></signal>
    <signal name="Info"><arg name="service_name" type="s"/><arg name="info" type="s"/></signal>
    <signal name="Problem"><arg name="service_name" type="s"/><arg name="problem" type="s"/></signal>
    <signal name="InfoQuery"><arg name="service_name" type="s"/><arg name="query" type="s"/></signal>
    <signal name="SecretInfoQuery"><arg name="service_name" type="s"/><arg name="query" type="s"/></signal>
    <signal name="Reset"/>
    <signal name="ServiceUnavailable"><arg name="service_name" type="s"/><arg name="message" type="s"/></signal>
    <signal name="VerificationFailed"><arg name="service_name" type="s"/></signal>
    <signal name="VerificationComplete"><arg name="service_name" type="s"/></signal>
  </interface>
</node>
""";

    private static readonly string[] MethodNames =
    [
        "BeginVerificationForUser",
        "BeginVerification",
        "AnswerQuery",
        "Cancel",
        "EnableExtensions",
    ];

    private readonly Func<string?> _sessionUser;
    private readonly IWorkerSessionFactory _factory;
    private readonly Action<string>? _onVerified;
    private readonly Func<bool>? _sleepPending;
    private readonly Thread _loopThread;
    private readonly Thread _worker;
    private readonly ManualResetEventSlim _ready = new ManualResetEventSlim(false);
    private readonly ManualResetEventSlim _signal = new ManualResetEventSlim(false);
    private readonly Entry[] _entries = new Entry[RingCapacity];
    private readonly object _sessionsGate = new object();
    private readonly Dictionary<IntPtr, GdmVerifierSession> _sessions = new Dictionary<IntPtr, GdmVerifierSession>();
    private readonly HashSet<IntPtr> _claimed = new HashSet<IntPtr>();
    private readonly IntPtr[] _nativeMethods = new IntPtr[MethodNames.Length];
    private readonly GCHandle _self;
    private long _head;
    private long _tail;
    private volatile bool _stopping;
    private bool _workerStarted;
    private IntPtr _node;
    private IntPtr _interfaceInfo;
    private IntPtr _vtable;
    private IntPtr _server;
    private IntPtr _loop;
    private volatile string _address = string.Empty;
    private int _disposed;

    private GdmVerifierServer(Func<string?> sessionUser, IWorkerSessionFactory factory, Action<string>? onVerified, Func<bool>? sleepPending)
    {
        _sessionUser = sessionUser;
        _factory = factory;
        _onVerified = onVerified;
        _sleepPending = sleepPending;
        _self = GCHandle.Alloc(this);
        _signal.Set();
        _signal.Reset();
        _loopThread = new Thread(Run)
        {
            IsBackground = true,
            Name = "gio-verifier",
        };
        _worker = new Thread(Work)
        {
            IsBackground = true,
            Name = "gio-verifier-worker",
        };
    }

    private enum Method
    {
        BeginForUser = 0,
        Begin = 1,
        Answer = 2,
        Cancel = 3,
        EnableExtensions = 4,
        Unknown = 5,
    }

    private enum EntryKind
    {
        Call = 0,
        Closed = 1,
    }

    internal string Address => _address;

    internal static bool IsSupportedService(string service) => service != SwitchableService;

    internal static GdmVerifierServer? TryStart(Func<string?> sessionUser, IWorkerSessionFactory factory, Action<string>? onVerified = null, Func<bool>? sleepPending = null)
    {
        ArgumentNullException.ThrowIfNull(sessionUser);
        ArgumentNullException.ThrowIfNull(factory);

        var host = new GdmVerifierServer(sessionUser, factory, onVerified, sleepPending);
        host._loopThread.Start();
        if (!host._ready.Wait(StartBudget) || host._address.Length == 0)
        {
            Console.Error.WriteLine("greetingsd: the GNOME lock verifier is unavailable; the lock screen will not authenticate.");
            host.Dispose();
            return null;
        }

        host._worker.Start();
        host._workerStarted = true;
        return host;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stopping = true;
        _signal.Set();
        for (var attempt = 0; attempt < 4 && _loopThread.IsAlive; attempt++)
        {
            var loop = Volatile.Read(ref _loop);
            if (loop != IntPtr.Zero)
            {
                LibGio.MainLoopQuit(loop);
            }

            _ = _loopThread.Join(attempt == 0 ? 1000 : 250);
        }

        if (_loopThread.IsAlive)
        {
            Console.Error.WriteLine("greetingsd: the verifier loop did not stop; its resources are left to the process.");
            return;
        }

        if (_workerStarted && !_worker.Join(2000))
        {
            Console.Error.WriteLine("greetingsd: the verifier worker did not stop; its resources are left to the process.");
            return;
        }

        if (_server != IntPtr.Zero)
        {
            LibGio.ServerStop(_server);
            LibGio.ObjectUnref(_server);
        }

        if (_node != IntPtr.Zero)
        {
            LibGio.NodeInfoUnref(_node);
        }

        foreach (var pointer in _nativeMethods)
        {
            if (pointer != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }

        if (_vtable != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_vtable);
        }

        if (_loop != IntPtr.Zero)
        {
            LibGio.MainLoopUnref(_loop);
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }

        _signal.Dispose();
        _ready.Dispose();
    }

    private static GdmVerifierServer? Resolve(IntPtr data)
    {
        if (data == IntPtr.Zero)
        {
            return null;
        }

        var handle = GCHandle.FromIntPtr(data);
        return handle.IsAllocated ? handle.Target as GdmVerifierServer : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int OnNewConnection(IntPtr server, IntPtr connection, IntPtr data)
    {
        var host = Resolve(data);
        if (host is null)
        {
            return 0;
        }

        _ = LibGio.ObjectRef(connection);
        var registered = LibGio.ConnectionRegisterObject(connection, SessionPath, host._interfaceInfo, host._vtable, data, IntPtr.Zero, out var error);
        if (registered == 0)
        {
            LibGio.FreeError(error);
            LibGio.ObjectUnref(connection);
            return 0;
        }

        lock (host._sessionsGate)
        {
            host._claimed.Add(connection);
        }

        _ = LibGio.SignalConnect(connection, "closed", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, void>)&OnConnectionClosed, data, IntPtr.Zero, 0);
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void OnCall(IntPtr connection, IntPtr sender, IntPtr path, IntPtr iface, IntPtr method, IntPtr parameters, IntPtr invocation, IntPtr data)
    {
        var host = Resolve(data);
        if (host is null)
        {
            LibGio.InvocationReturnError(invocation, "org.freedesktop.DBus.Error.Failed", "the verifier is not bound");
            return;
        }

        var kind = host.Classify(method);
        _ = LibGio.VariantRef(parameters);
        _ = LibGio.ObjectRef(invocation);
        _ = LibGio.ObjectRef(connection);
        if (!host.Enqueue(new Entry
        {
            Kind = (int)EntryKind.Call,
            Method = kind,
            Connection = connection,
            Parameters = parameters,
            Invocation = invocation,
        }))
        {
            LibGio.VariantUnref(parameters);
            LibGio.ObjectUnref(invocation);
            LibGio.ObjectUnref(connection);
            LibGio.InvocationReturnError(invocation, "org.freedesktop.DBus.Error.LimitsExceeded", "the verifier queue is full");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void OnConnectionClosed(IntPtr connection, int remotePeerVanished, IntPtr error, IntPtr data)
    {
        var host = Resolve(data);
        if (host is null)
        {
            return;
        }

        _ = LibGio.ObjectRef(connection);
        if (!host.Enqueue(new Entry
        {
            Kind = (int)EntryKind.Closed,
            Connection = connection,
        }))
        {
            host.CloseConnection(connection);
            LibGio.ObjectUnref(connection);
        }
    }

    private void Run()
    {
        try
        {
            for (var index = 0; index < MethodNames.Length; index++)
            {
                _nativeMethods[index] = Marshal.StringToCoTaskMemUTF8(MethodNames[index]);
            }

            _node = LibGio.NodeInfoNew(Xml, out var error);
            if (_node == IntPtr.Zero)
            {
                Console.Error.WriteLine($"greetingsd: the verifier interface is invalid ({LibGio.ErrorMessage(error)}).");
                LibGio.FreeError(error);
                return;
            }

            var interfaces = Marshal.ReadIntPtr(_node, 16);
            _interfaceInfo = Marshal.ReadIntPtr(interfaces, 0);

            _vtable = Marshal.AllocHGlobal(88);
            Marshal.WriteIntPtr(_vtable, 0, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&OnCall);
            for (var offset = 8; offset < 88; offset += 8)
            {
                Marshal.WriteIntPtr(_vtable, offset, IntPtr.Zero);
            }

            _server = LibGio.ServerNew($"unix:abstract=greetings-verifier-{Guid.NewGuid():N}", 0, Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero, out error);
            if (_server == IntPtr.Zero)
            {
                Console.Error.WriteLine($"greetingsd: the verifier server was not created ({LibGio.ErrorMessage(error)}).");
                LibGio.FreeError(error);
                return;
            }

            _ = LibGio.SignalConnect(_server, "new-connection", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&OnNewConnection, GCHandle.ToIntPtr(_self), IntPtr.Zero, 0);
            LibGio.ServerStart(_server);
            _address = LibGio.Text(LibGio.ServerClientAddress(_server));
            var loop = LibGio.MainLoopNew(IntPtr.Zero, 0);
            Volatile.Write(ref _loop, loop);
            _ready.Set();
            LibGio.MainLoopRun(loop);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: the verifier server stopped ({exception.GetType().Name}).");
        }
        finally
        {
            _ready.Set();
        }
    }

    private void Work()
    {
        while (true)
        {
            _signal.Wait();
            _signal.Reset();
            Drain();
            if (_stopping)
            {
                Drain();
                CloseAll();
                return;
            }
        }
    }

    private bool Enqueue(scoped in Entry entry)
    {
        var tail = Volatile.Read(ref _tail);
        if (tail - Volatile.Read(ref _head) >= RingCapacity)
        {
            return false;
        }

        _entries[(int)(tail % RingCapacity)] = entry;
        Volatile.Write(ref _tail, tail + 1);
        _signal.Set();
        return true;
    }

    private void Drain()
    {
        while (true)
        {
            var head = Volatile.Read(ref _head);
            if (head == Volatile.Read(ref _tail))
            {
                return;
            }

            var entry = _entries[(int)(head % RingCapacity)];
            try
            {
                Process(entry);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"greetingsd: the verifier call failed ({exception.GetType().Name}).");
                if (entry.Invocation != IntPtr.Zero)
                {
                    LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.Failed", "the verifier failed");
                }
            }
            finally
            {
                if (entry.Invocation != IntPtr.Zero)
                {
                    LibGio.ObjectUnref(entry.Invocation);
                }

                if (entry.Parameters != IntPtr.Zero)
                {
                    LibGio.VariantUnref(entry.Parameters);
                }

                LibGio.ObjectUnref(entry.Connection);
                Volatile.Write(ref _head, head + 1);
            }
        }
    }

    private void Process(scoped in Entry entry)
    {
        if (entry.Kind == (int)EntryKind.Closed)
        {
            CloseConnection(entry.Connection);
            return;
        }

        var method = (Method)entry.Method;
        GdmVerifierSession? session;
        lock (_sessionsGate)
        {
            _sessions.TryGetValue(entry.Connection, out session);
        }

        if (session is null)
        {
            if (!IsPeerAllowed(entry.Connection))
            {
                LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.AccessDenied", "the verifier is bound to another account");
                LibGio.ConnectionClose(entry.Connection, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                return;
            }

            if (method == Method.EnableExtensions)
            {
                LibGio.InvocationReturnValue(entry.Invocation, IntPtr.Zero);
                return;
            }

            session = CreateSession(entry.Connection);
            if (session is null)
            {
                LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.AccessDenied", "the verifier has no session");
                LibGio.ConnectionClose(entry.Connection, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                return;
            }
        }
        else if (method == Method.EnableExtensions)
        {
            LibGio.InvocationReturnValue(entry.Invocation, IntPtr.Zero);
            return;
        }

        switch (method)
        {
            case Method.BeginForUser:
                {
                    var service = Arg(entry.Parameters, 0);
                    var user = Arg(entry.Parameters, 1);
                    if (!session.Matches(user))
                    {
                        LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.AccessDenied", "the verifier is bound to another account");
                        return;
                    }

                    if (!IsSupportedService(service))
                    {
                        LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.NotSupported", "the switchable authentication service is not provided");
                        return;
                    }

                    session.Begin(service);
                    break;
                }

            case Method.Begin:
                {
                    var service = Arg(entry.Parameters, 0);
                    if (!IsSupportedService(service))
                    {
                        LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.NotSupported", "the switchable authentication service is not provided");
                        return;
                    }

                    session.Begin(service);
                    break;
                }

            case Method.Answer:
                session.Answer(Arg(entry.Parameters, 0), Arg(entry.Parameters, 1));
                break;

            case Method.Cancel:
                session.Cancel();
                break;

            default:
                LibGio.InvocationReturnError(entry.Invocation, "org.freedesktop.DBus.Error.UnknownMethod", "the method is not provided");
                return;
        }

        LibGio.InvocationReturnValue(entry.Invocation, IntPtr.Zero);
    }

    private bool IsPeerAllowed(IntPtr connection)
    {
        var credentials = LibGio.ConnectionPeerCredentials(connection);
        if (credentials == IntPtr.Zero)
        {
            return false;
        }

        var uid = LibGio.CredentialsUnixUser(credentials, out var error);
        if (error != IntPtr.Zero)
        {
            LibGio.FreeError(error);
            return false;
        }

        var user = _sessionUser();
        if (string.IsNullOrEmpty(user))
        {
            return false;
        }

        var account = Account.Lookup(user);
        return !account.TryGetError(out _) && account.Value.UserId == uid;
    }

    private GdmVerifierSession? CreateSession(IntPtr connection)
    {
        var user = _sessionUser();
        if (string.IsNullOrEmpty(user))
        {
            return null;
        }

        _ = LibGio.ObjectRef(connection);
        try
        {
            var session = new GdmVerifierSession(user, _factory, (signal, arguments) => Emit(connection, signal, arguments), _onVerified, _sleepPending);
            lock (_sessionsGate)
            {
                _sessions[connection] = session;
            }

            return session;
        }
        catch (Exception)
        {
            LibGio.ObjectUnref(connection);
            throw;
        }
    }

    private void CloseConnection(IntPtr connection)
    {
        GdmVerifierSession? session;
        lock (_sessionsGate)
        {
            _sessions.Remove(connection, out session);
            _ = _claimed.Remove(connection);
        }

        if (session is null)
        {
            LibGio.ObjectUnref(connection);
            return;
        }

        session.Close();
        LibGio.ObjectUnref(connection);
        LibGio.ObjectUnref(connection);
    }

    private void CloseAll()
    {
        KeyValuePair<IntPtr, GdmVerifierSession>[] sessions;
        IntPtr[] claimed;
        lock (_sessionsGate)
        {
            sessions = new KeyValuePair<IntPtr, GdmVerifierSession>[_sessions.Count];
            var index = 0;
            foreach (var pair in _sessions)
            {
                sessions[index++] = pair;
            }

            claimed = new IntPtr[_claimed.Count];
            var count = 0;
            foreach (var connection in _claimed)
            {
                if (!_sessions.ContainsKey(connection))
                {
                    claimed[count++] = connection;
                }
            }

            Array.Resize(ref claimed, count);
            _sessions.Clear();
            _claimed.Clear();
        }

        foreach (var pair in sessions)
        {
            pair.Value.Close();
            LibGio.ConnectionClose(pair.Key, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            LibGio.ObjectUnref(pair.Key);
            LibGio.ObjectUnref(pair.Key);
        }

        foreach (var connection in claimed)
        {
            LibGio.ConnectionClose(connection, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            LibGio.ObjectUnref(connection);
        }
    }

    private int Classify(IntPtr method)
    {
        for (var index = 0; index < _nativeMethods.Length; index++)
        {
            if (LibGio.Compare(method, _nativeMethods[index]) == 0)
            {
                return index;
            }
        }

        return (int)Method.Unknown;
    }

    private static string Arg(IntPtr parameters, nuint index)
    {
        var child = LibGio.VariantGetChild(parameters, index);
        var text = LibGio.Text(LibGio.VariantGetString(child, IntPtr.Zero));
        LibGio.VariantUnref(child);
        return text;
    }

    private static void Emit(IntPtr connection, string signal, string[] arguments)
    {
        var values = new IntPtr[arguments.Length];
        for (var index = 0; index < arguments.Length; index++)
        {
            values[index] = LibGio.VariantNewString(arguments[index]);
        }

        var tuple = LibGio.VariantNewTuple(values, (nuint)values.Length);
        var sent = LibGio.ConnectionEmitSignal(connection, null, SessionPath, InterfaceName, signal, tuple, out var error);
        if (sent == 0)
        {
            Console.Error.WriteLine($"greetingsd: the verifier signal {signal} was not sent ({LibGio.ErrorMessage(error)}).");
            LibGio.FreeError(error);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public int Kind;

        public int Method;

        public IntPtr Connection;

        public IntPtr Parameters;

        public IntPtr Invocation;
    }
}
