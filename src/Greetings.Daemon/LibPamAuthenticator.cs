// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class LibPamAuthenticator : IPamAuthenticator
{
    internal const string ServiceName = "greetings";

    private const int Success = 0;

    private const int PromptEchoOff = 1;

    private const int PromptEchoOn = 2;

    private const int EstablishCredential = 0x0002;

    public Result<IPamSession> Authenticate(string user, string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);
        ArgumentNullException.ThrowIfNull(secret);

        var conversation = GCHandle.Alloc(new Conversation { User = user, Secret = secret });
        var handle = new PamCall { Conversation = new PamConversation { Callback = HandlerPointer, AppData = GCHandle.ToIntPtr(conversation) } };
        var started = PamStart(ServiceName, user, ref handle.Conversation, out var pam);
        if (started != Success)
        {
            conversation.Free();
            return Refused("the PAM service could not be started", started);
        }

        var authenticated = PamAuthenticate(pam, 0);
        if (authenticated != Success)
        {
            _ = PamEnd(pam, authenticated);
            conversation.Free();
            return Refused("Authentication failed", authenticated);
        }

        var accounted = PamAccountManagement(pam, 0);
        if (accounted != Success)
        {
            _ = PamEnd(pam, accounted);
            conversation.Free();
            return Refused("this account cannot log in now", accounted);
        }

        var credentials = PamSetCredential(pam, EstablishCredential);
        if (credentials != Success)
        {
            _ = PamEnd(pam, credentials);
            conversation.Free();
            return Refused("the session credentials were refused", credentials);
        }

        return Result<IPamSession>.Success(new LibPamSession(pam, conversation));
    }

    private static Result<IPamSession> Refused(string message, int status) =>
        Result<IPamSession>.Failure(new CoreError("pam.refused", $"{message} ({status})."));

    private static int Converse(int count, IntPtr messages, IntPtr responses, IntPtr application)
    {
        if (count <= 0 || messages == IntPtr.Zero || responses == IntPtr.Zero || application == IntPtr.Zero)
        {
            return 19;
        }

        var conversation = (Conversation)GCHandle.FromIntPtr(application).Target!;
        var size = Marshal.SizeOf<PamResponse>();
        var array = Marshal.AllocHGlobal(size * count);
        for (var index = 0; index < count; index++)
        {
            var message = Marshal.PtrToStructure<PamMessage>(Marshal.ReadIntPtr(messages, index * IntPtr.Size));
            var answer = message.Style switch
            {
                PromptEchoOff => conversation.Secret,
                PromptEchoOn => conversation.User,
                _ => null,
            };

            var response = new PamResponse
            {
                Response = answer is null ? IntPtr.Zero : Marshal.StringToHGlobalAnsi(answer),
                Code = 0,
            };
            Marshal.StructureToPtr(response, array + (index * size), false);
        }

        Marshal.WriteIntPtr(responses, array);
        return Success;
    }

    private static readonly ConversationHandler Callback = Converse;

    private static readonly IntPtr HandlerPointer = Marshal.GetFunctionPointerForDelegate(Callback);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ConversationHandler(int count, IntPtr messages, IntPtr responses, IntPtr application);

    private sealed record Conversation
    {
        internal required string User { get; init; }

        internal required string Secret { get; init; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PamMessage
    {
        public int Style;

        public IntPtr Text;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PamResponse
    {
        public IntPtr Response;

        public int Code;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PamConversation
    {
        public IntPtr Callback;

        public IntPtr AppData;
    }

    private sealed class PamCall
    {
        internal PamConversation Conversation;
    }

    [DllImport("libpam.so.0", EntryPoint = "pam_start")]
    private static extern int PamStart(string service, string user, ref PamConversation conversation, out IntPtr handle);

    [DllImport("libpam.so.0", EntryPoint = "pam_end")]
    private static extern int PamEnd(IntPtr handle, int status);

    [DllImport("libpam.so.0", EntryPoint = "pam_authenticate")]
    private static extern int PamAuthenticate(IntPtr handle, int flags);

    [DllImport("libpam.so.0", EntryPoint = "pam_acct_mgmt")]
    private static extern int PamAccountManagement(IntPtr handle, int flags);

    [DllImport("libpam.so.0", EntryPoint = "pam_setcred")]
    private static extern int PamSetCredential(IntPtr handle, int flags);

    private sealed class LibPamSession(nint handle, GCHandle conversation) : IPamSession
    {
        private const int DeleteCredential = 0x0004;

        private const int TerminalItem = 3;

        private int _closed;

        private IReadOnlyList<string> _environment = [];

        public IReadOnlyList<string> Environment => _environment;

        public Result<bool> Open(string terminal)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(terminal);

            foreach (var variable in new[]
            {
                Terminal(terminal),
                "XDG_SEAT=seat0",
                "XDG_SESSION_TYPE=wayland",
                "XDG_SESSION_CLASS=user",
                "XDG_SESSION_DESKTOP=gnome",
            })
            {
                var put = PamEnvironment(handle, variable);
                if (put != Success)
                {
                    return Refused("the terminal could not be given to PAM", put);
                }
            }

            var item = PamSetItem(handle, TerminalItem, terminal);
            if (item != Success)
            {
                return Refused("the terminal could not be given to PAM", item);
            }

            var opened = PamOpenSession(handle, 0);
            if (opened != Success)
            {
                return Refused("the session could not be opened", opened);
            }

            _environment = ReadEnvironment(handle);
            return Result<bool>.Success(true);
        }

        public Result<bool> Close()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0)
            {
                return Result<bool>.Success(true);
            }

            var closed = PamCloseSession(handle, 0);
            return closed == Success
                ? Result<bool>.Success(true)
                : Refused("the session could not be closed", closed);
        }

        public void Dispose()
        {
            _ = PamSetCredential(handle, DeleteCredential);
            _ = PamEnd(handle, Success);
            conversation.Free();
        }

        private static string Terminal(string terminal) =>
            terminal.StartsWith("/dev/", StringComparison.Ordinal)
                ? $"XDG_VTNR={terminal["/dev/tty".Length..]}"
                : $"XDG_VTNR={terminal}";

        private static List<string> ReadEnvironment(IntPtr handle)
        {
            var list = PamEnvironmentList(handle);
            if (list == IntPtr.Zero)
            {
                return [];
            }

            var variables = new List<string>();
            try
            {
                for (var index = 0; ; index++)
                {
                    var entry = Marshal.ReadIntPtr(list, index * IntPtr.Size);
                    if (entry == IntPtr.Zero)
                    {
                        break;
                    }

                    variables.Add(Marshal.PtrToStringAnsi(entry) ?? string.Empty);
                    Free(entry);
                }
            }
            finally
            {
                Free(list);
            }

            return variables;
        }

        private static Result<bool> Refused(string message, int status) =>
            Result<bool>.Failure(new CoreError("pam.session", $"{message} ({status})."));
    }

    [DllImport("libpam.so.0", EntryPoint = "pam_putenv")]
    private static extern int PamEnvironment(IntPtr handle, string variable);

    [DllImport("libpam.so.0", EntryPoint = "pam_open_session")]
    private static extern int PamOpenSession(IntPtr handle, int flags);

    [DllImport("libpam.so.0", EntryPoint = "pam_close_session")]
    private static extern int PamCloseSession(IntPtr handle, int flags);

    [DllImport("libpam.so.0", EntryPoint = "pam_set_item")]
    private static extern int PamSetItem(IntPtr handle, int itemType, string item);

    [DllImport("libpam.so.0", EntryPoint = "pam_getenvlist")]
    private static extern IntPtr PamEnvironmentList(IntPtr handle);

    [DllImport("libc", EntryPoint = "free")]
    private static extern void Free(IntPtr pointer);
}
