// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public sealed class ProcStatusSource : IProcStatusSource
{
    public const string UptimePath = "/proc/uptime";

    public const string LoadPath = "/proc/loadavg";

    public const string MemoryPath = "/proc/meminfo";

    private readonly TextFileStore _store = new(65_536);

    public Result<SystemStatus> Read()
    {
        var uptime = ReadText(UptimePath);
        var load = ReadText(LoadPath);
        var memory = ReadText(MemoryPath);

        if (uptime is null && load is null && memory is null)
        {
            return Result<SystemStatus>.Failure(new CoreError(
                StatusErrorCodes.Unreadable,
                "The kernel status files could not be read."));
        }

        var (loadOne, loadFive, loadFifteen) = load is null ? (null, null, null) : ProcStatusParser.ParseLoad(load);
        var (total, available) = memory is null ? (null, null) : ProcStatusParser.ParseMemory(memory);
        long? used = total is not null && available is not null ? Math.Max(0, total.Value - available.Value) : null;

        return Result<SystemStatus>.Success(new SystemStatus(
            uptime is null ? null : ProcStatusParser.ParseUptime(uptime),
            loadOne,
            loadFive,
            loadFifteen,
            used,
            total,
            null));
    }

    private string? ReadText(string path)
    {
        var read = _store.Read(path);
        return read.TryGetValue(out var document) ? document.Text : null;
    }
}
