// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Core.Results;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class WorkerSessionHost : IWorkerSessionFactory
{
    private readonly string _sessionCommand;

    internal WorkerSessionHost(string sessionCommand)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionCommand);
        _sessionCommand = sessionCommand;
    }

    public Result<IWorkerSession> Create(string user)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);

        var pair = WorkerSpawn.SocketPair();
        if (pair.TryGetError(out var pairError))
        {
            return Result<IWorkerSession>.Failure(pairError);
        }

        var spawned = WorkerSpawn.Spawn(
            "/proc/self/exe",
            ["--session-worker", "3", user, _sessionCommand],
            pair.Value.Child,
            3);
        _ = Close(pair.Value.Child);
        if (spawned.TryGetError(out var spawnError))
        {
            _ = Close(pair.Value.Parent);
            return Result<IWorkerSession>.Failure(spawnError);
        }

        return Result<IWorkerSession>.Success(new WorkerChannel(spawned.Value, pair.Value.Parent));
    }

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int descriptor);

    [DllImport("libc", EntryPoint = "waitpid")]
    private static extern int WaitFor(int process, out int status, int options);

    [DllImport("libc", EntryPoint = "shutdown")]
    private static extern int Shutdown(int descriptor, int how);

    [DllImport("libc", EntryPoint = "kill")]
    private static extern int Kill(int process, int signal);

    internal sealed class WorkerChannel : IWorkerSession
    {
        private readonly int _process;
        private readonly int _descriptor;
        private readonly object _gate = new object();
        private readonly FileStream _stream;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private int _closed;
        private int _cancelled;
        private int _exitStatus = -1;

        internal WorkerChannel(int process, int descriptor)
        {
            _process = process;
            _descriptor = descriptor;
            _stream = new FileStream(new SafeFileHandle((nint)descriptor, ownsHandle: true), FileAccess.ReadWrite, bufferSize: 4096);
            _reader = new StreamReader(_stream, Encoding.UTF8);
            _writer = new StreamWriter(_stream, Encoding.UTF8) { AutoFlush = true };
        }

        public Result<bool> Authenticate(string secret)
        {
            lock (_gate)
            {
                if (Volatile.Read(ref _closed) != 0)
                {
                    return Closed();
                }

                try
                {
                    _writer.WriteLine($"auth {Convert.ToBase64String(Encoding.UTF8.GetBytes(secret))}");
                    return Read();
                }
                catch (Exception exception) when (exception is IOException or ObjectDisposedException)
                {
                    return Closed();
                }
            }
        }

        public Result<bool> Prepare(string terminal)
        {
            lock (_gate)
            {
                if (Volatile.Read(ref _closed) != 0)
                {
                    return Closed();
                }

                try
                {
                    _writer.WriteLine($"open {terminal}");
                    return Read();
                }
                catch (Exception exception) when (exception is IOException or ObjectDisposedException)
                {
                    return Closed();
                }
            }
        }

        public Result<bool> Start(string terminal, IReadOnlyList<string> command, IReadOnlyList<string> environment)
        {
            if (!SessionWorker.TryEncodeStart(terminal, command, environment, out var line))
            {
                return Result<bool>.Failure(new CoreError("worker.refused", "the session choice could not be read"));
            }

            lock (_gate)
            {
                if (Volatile.Read(ref _closed) != 0)
                {
                    return Closed();
                }

                try
                {
                    _writer.WriteLine(line);
                    var reply = _reader.ReadLine();
                    return reply is null
                        ? Result<bool>.Success(true)
                        : Refused(reply);
                }
                catch (Exception exception) when (exception is IOException or ObjectDisposedException)
                {
                    return Closed();
                }
            }
        }

        public int WaitForExit()
        {
            Close();
            return _exitStatus;
        }

        public void Cancel()
        {
            if (Interlocked.Exchange(ref _cancelled, 1) != 0)
            {
                return;
            }

            if (_descriptor >= 0)
            {
                _ = Shutdown(_descriptor, 2);
            }

            var deadline = Environment.TickCount64 + 2000;
            var waited = 0;
            while (Environment.TickCount64 < deadline)
            {
                waited = WaitFor(_process, out _, 1);
                if (waited != 0)
                {
                    break;
                }

                Thread.Sleep(10);
            }

            if (waited == 0)
            {
                _ = Kill(_process, 9);
                _ = WaitFor(_process, out _, 0);
            }

            Dispose();
        }

        public void Dispose() => Close();

        private void Close()
        {
            lock (_gate)
            {
                if (Interlocked.Exchange(ref _closed, 1) != 0)
                {
                    return;
                }

                _writer.Dispose();
                _reader.Dispose();
                _stream.Dispose();
            }

            var reaped = WaitFor(_process, out var status, 0);
            _exitStatus = reaped < 0 ? -1 : status;
        }

        private Result<bool> Read()
        {
            var reply = _reader.ReadLine();
            if (reply is null)
            {
                return Closed();
            }

            return reply == "ok" ? Result<bool>.Success(true) : Refused(reply);
        }

        private static Result<bool> Closed() =>
            Result<bool>.Failure(new CoreError("worker.closed", "the session worker closed its channel."));

        private static Result<bool> Refused(string reply)
        {
            var message = reply.StartsWith("fail ", StringComparison.Ordinal) ? reply["fail ".Length..] : reply;
            try
            {
                message = Encoding.UTF8.GetString(Convert.FromBase64String(message));
            }
            catch (FormatException)
            {
            }

            return Result<bool>.Failure(new CoreError("worker.refused", message));
        }
    }
}
