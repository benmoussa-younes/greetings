// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.Core.Adapters;
using Greetings.Core.Models;

namespace Greetings.Core.Tests.Adapters;

public sealed class SystemStatusReaderTests
{
    [Fact]
    public async Task A_battery_that_is_present_is_attached_to_the_status()
    {
        var reader = new SystemStatusReader(
            new FakeProcSource(Status(uptime: TimeSpan.FromHours(2))),
            new FakeBatteryReader(new BatteryStatus(BatteryState.Discharging, 42)));

        var status = await reader.ReadAsync();

        Assert.Equal(TimeSpan.FromHours(2), status.Uptime);
        Assert.NotNull(status.Battery);
        Assert.Equal(42, status.Battery.WholePercentage);
        Assert.False(status.Battery.IsCharging);
    }

    [Fact]
    public async Task A_host_without_a_battery_reports_no_battery()
    {
        var reader = new SystemStatusReader(
            new FakeProcSource(Status()),
            new FakeBatteryReader(new BatteryStatus(BatteryState.Unknown, 0)));

        var status = await reader.ReadAsync();

        Assert.Null(status.Battery);
    }

    [Fact]
    public async Task An_unavailable_battery_is_not_an_exception_and_not_a_battery()
    {
        var reader = new SystemStatusReader(
            new FakeProcSource(Status()),
            new FakeBatteryReader(new CoreError(StatusErrorCodes.BatteryUnavailable, "no bus")));

        var status = await reader.ReadAsync();

        Assert.Null(status.Battery);
    }

    [Fact]
    public async Task An_unreadable_kernel_status_still_produces_a_status()
    {
        var reader = new SystemStatusReader(
            new FakeProcSource(new CoreError(StatusErrorCodes.Unreadable, "no proc")),
            new FakeBatteryReader(new BatteryStatus(BatteryState.Charging, 80)));

        var status = await reader.ReadAsync();

        Assert.Null(status.Uptime);
        Assert.Null(status.MemoryUsedBytes);
        Assert.Equal(BatteryState.Charging, status.Battery!.State);
        Assert.True(status.Battery.IsCharging);
    }

    [Fact]
    public async Task The_status_reader_honours_cancellation_before_the_slow_read()
    {
        var reader = new SystemStatusReader(new FakeProcSource(Status()), new FakeBatteryReader(new BatteryStatus(BatteryState.Full, 100)));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await reader.ReadAsync(cancelled.Token));
    }

    private static SystemStatus Status(TimeSpan? uptime = null) =>
        new(uptime, 0.5, 0.4, 0.3, 1024 * 1024, 4 * 1024 * 1024, null);

    private sealed class FakeProcSource : IProcStatusSource
    {
        private readonly Result<SystemStatus> _status;

        internal FakeProcSource(SystemStatus status) => _status = Result<SystemStatus>.Success(status);

        internal FakeProcSource(CoreError error) => _status = Result<SystemStatus>.Failure(error);

        public Result<SystemStatus> Read() => _status;
    }

    private sealed class FakeBatteryReader : IBatteryReader
    {
        private readonly Result<BatteryStatus> _reading;

        internal FakeBatteryReader(BatteryStatus reading) => _reading = Result<BatteryStatus>.Success(reading);

        internal FakeBatteryReader(CoreError error) => _reading = Result<BatteryStatus>.Failure(error);

        public ValueTask<Result<BatteryStatus>> ReadAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(_reading);
        }
    }
}
