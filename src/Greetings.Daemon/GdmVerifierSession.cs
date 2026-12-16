// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class GdmVerifierSession
{
    private readonly string _user;
    private readonly IWorkerSessionFactory _factory;
    private readonly Action<string, string[]> _emit;
    private readonly Action<string>? _onVerified;
    private readonly Func<bool> _sleepPending;
    private readonly object _gate = new object();
    private volatile bool _closed;
    private readonly Dictionary<string, Conversation> _conversations = new Dictionary<string, Conversation>(StringComparer.Ordinal);

    internal GdmVerifierSession(string user, IWorkerSessionFactory factory, Action<string, string[]> emit, Action<string>? onVerified = null, Func<bool>? sleepPending = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(user);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(emit);

        _user = user;
        _factory = factory;
        _emit = emit;
        _onVerified = onVerified;
        _sleepPending = sleepPending ?? (static () => false);
    }

    internal string User => _user;

    internal void Close()
    {
        lock (_gate)
        {
            _closed = true;
        }

        Cancel();
    }

    internal bool Matches(string user) => user == _user;

    internal void Begin(string service)
    {
        ArgumentNullException.ThrowIfNull(service);

        IWorkerSession? previous;
        lock (_gate)
        {
            _conversations.TryGetValue(service, out var existing);
            previous = existing?.Worker;
            _conversations[service] = new Conversation();
        }

        if (previous is not null)
        {
            _ = Task.Run(previous.Cancel);
        }

        Console.Error.WriteLine($"greetingsd: the lock verifier begins ({service}).");
        Send("ConversationStarted", service);
        Send("SecretInfoQuery", service, "Password: ");
    }

    internal void Answer(string service, string answer)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(answer);

        Conversation? conversation;
        lock (_gate)
        {
            if (_conversations.TryGetValue(service, out var found) && !found.Busy)
            {
                found.Busy = true;
                conversation = found;
            }
            else
            {
                conversation = null;
            }
        }

        if (conversation is null)
        {
            Send("Problem", service, "the verifier is not in a conversation for this service");
            Send("VerificationFailed", service);
            return;
        }

        var created = _factory.Create(_user);
        if (created.TryGetError(out var error))
        {
            var current = false;
            lock (_gate)
            {
                if (_conversations.TryGetValue(service, out var found) && ReferenceEquals(found, conversation))
                {
                    conversation.Busy = false;
                    current = true;
                }
            }

            if (current)
            {
                Send("Problem", service, error.Message);
                Send("VerificationFailed", service);
            }

            return;
        }

        var worker = created.Value;
        var accepted = false;
        lock (_gate)
        {
            if (_conversations.TryGetValue(service, out var found) && ReferenceEquals(found, conversation))
            {
                conversation.Worker = worker;
                accepted = true;
            }
        }

        if (!accepted)
        {
            _ = Task.Run(worker.Cancel);
            return;
        }

        _ = Task.Run(() => Verify(service, answer, worker, conversation));
    }

    internal void Cancel()
    {
        List<(string Service, IWorkerSession Worker)> workers = [];
        lock (_gate)
        {
            foreach (var pair in _conversations)
            {
                if (pair.Value.Worker is { } worker)
                {
                    workers.Add((pair.Key, worker));
                }
            }

            _conversations.Clear();
        }

        foreach (var (service, worker) in workers)
        {
            _ = Task.Run(worker.Cancel);
            Send("ConversationStopped", service);
        }
    }

    private void Verify(string service, string answer, IWorkerSession worker, Conversation conversation)
    {
        Result<bool> authenticated;
        try
        {
            authenticated = worker.Authenticate(answer);
        }
        catch (Exception exception)
        {
            authenticated = Result<bool>.Failure(new CoreError("verifier.auth", exception.Message));
        }

        var current = false;
        lock (_gate)
        {
            if (_conversations.TryGetValue(service, out var found) && ReferenceEquals(found, conversation))
            {
                current = true;
                conversation.Worker = null;
                conversation.Busy = false;
            }
        }

        _ = Task.Run(worker.Cancel);

        if (!current)
        {
            return;
        }

        if (authenticated.TryGetError(out var failure))
        {
            Console.Error.WriteLine("greetingsd: the lock verifier failed.");
            Send("Problem", service, failure.Message);
            Send("VerificationFailed", service);
            return;
        }

        var sleepPending = true;
        try
        {
            sleepPending = _sleepPending();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: could not check the sleep state ({exception.GetType().Name}).");
        }

        if (sleepPending)
        {
            Console.Error.WriteLine("greetingsd: the system is preparing for sleep; the session stays locked.");
            Send("Problem", service, "The system is preparing for sleep.");
            Send("VerificationFailed", service);
            return;
        }

        Console.Error.WriteLine("greetingsd: the lock verifier completed.");
        Send("VerificationComplete", service);
        try
        {
            _onVerified?.Invoke(_user);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: the session was not unlocked ({exception.GetType().Name}).");
        }
    }

    private void Send(string signal, params string[] arguments)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _emit(signal, arguments);
        }
    }

    private sealed class Conversation
    {
        internal IWorkerSession? Worker { get; set; }

        internal bool Busy { get; set; }
    }
}
