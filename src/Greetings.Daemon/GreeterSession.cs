// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.Core.Greetd;

namespace Greetings.Daemon;

internal sealed class GreeterSession
{
    private string _user = string.Empty;
    private IWorkerSession? _worker;
    private IReadOnlyList<string> _command = [];
    private IReadOnlyList<string> _environment = [];
    private bool _started;
    private bool _authenticated;

    internal string User => _user;

    internal bool IsStarted => _started;

    internal IReadOnlyList<string> StartCommand => _command;

    internal IReadOnlyList<string> StartEnvironment => _environment;

    internal Result<byte[]> Handle(GreetdRequest request, IWorkerSessionFactory factory)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(factory);

        return request.Kind switch
        {
            GreetdRequestKind.CreateSession => Create(request, factory),
            GreetdRequestKind.AuthResponse => Answer(request),
            GreetdRequestKind.StartSession => Start(request),
            GreetdRequestKind.CancelSession => Cancel(),
            _ => GreetdRequestCodec.EncodeError("the greeter sent a request this daemon does not know"),
        };
    }

    internal bool TryTake([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IWorkerSession? worker, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? user)
    {
        worker = _started ? _worker : null;
        user = _started && _user.Length > 0 ? _user : null;
        if (worker is not null)
        {
            _worker = null;
        }

        return worker is not null && user is not null;
    }

    internal void Release()
    {
        if (!_started)
        {
            _worker?.Cancel();
        }

        _worker = null;
    }

    internal Result<bool> Prepare(string terminal)
    {
        if (_worker is null || !_authenticated)
        {
            return Result<bool>.Failure(new CoreError("greetd", "no account was authenticated"));
        }

        var prepared = _worker.Prepare(terminal);
        if (prepared.TryGetError(out var error))
        {
            _worker.Cancel();
            _worker = null;
            _started = false;
            _authenticated = false;
            return Result<bool>.Failure(error);
        }

        return prepared;
    }

    private Result<byte[]> Create(GreetdRequest request, IWorkerSessionFactory factory)
    {
        if (request.User.Length == 0)
        {
            return GreetdRequestCodec.EncodeError("the account is empty");
        }

        _worker?.Dispose();
        _worker = null;
        _user = string.Empty;
        _command = [];
        _environment = [];
        _started = false;
        _authenticated = false;
        var created = factory.Create(request.User);
        if (created.TryGetError(out var error))
        {
            return GreetdRequestCodec.EncodeError(error.Message);
        }

        _user = request.User;
        _worker = created.Value;
        _authenticated = false;
        return GreetdRequestCodec.EncodeAuthMessage("Password: ");
    }

    private Result<byte[]> Answer(GreetdRequest request)
    {
        if (_worker is null)
        {
            return GreetdRequestCodec.EncodeError("no session was created");
        }

        var authenticated = _worker.Authenticate(request.Response);
        if (authenticated.TryGetError(out var error))
        {
            _worker.Cancel();
            _worker = null;
            _authenticated = false;
            return GreetdRequestCodec.EncodeAuthenticationError(error.Message);
        }

        _authenticated = true;
        return GreetdRequestCodec.EncodeSuccess();
    }

    private Result<byte[]> Start(GreetdRequest request)
    {
        if (_worker is null || !_authenticated)
        {
            return GreetdRequestCodec.EncodeError("no account was authenticated");
        }

        if (!SessionWorker.IsValidSelection(request.Command, request.Environment))
        {
            return GreetdRequestCodec.EncodeError("the session choice could not be read");
        }

        _command = request.Command.ToArray();
        _environment = request.Environment.ToArray();
        _started = true;
        return GreetdRequestCodec.EncodeSuccess();
    }

    private Result<byte[]> Cancel()
    {
        _worker?.Cancel();
        _worker = null;
        _command = [];
        _environment = [];
        _started = false;
        _authenticated = false;
        return GreetdRequestCodec.EncodeSuccess();
    }
}
