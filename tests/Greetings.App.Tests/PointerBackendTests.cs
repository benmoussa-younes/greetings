// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Greetings.App.Input;

namespace Greetings.App.Tests;

public sealed class PointerBackendTests
{
    [Fact]
    public void A_relative_motion_moves_the_cursor()
    {
        var sink = new RecordingSink();
        var backend = new PointerBackend([], () => sink, action => action());

        backend.Dispatch(Event(0x02, 0x00, 5), 0);
        backend.Dispatch(Event(0x02, 0x01, -3), 0);

        Assert.Equal([new Point(5, 0), new Point(0, -3)], sink.Moves);
    }

    [Fact]
    public void A_left_button_press_and_release_reach_the_pointer_sink()
    {
        var sink = new RecordingSink();
        var backend = new PointerBackend([], () => sink, action => action());

        backend.Dispatch(Event(0x01, 0x110, 1), 0);
        backend.Dispatch(Event(0x01, 0x110, 0), 0);

        Assert.Equal(1, sink.Downs);
        Assert.Equal(1, sink.Ups);
        Assert.Equal(0, sink.Clicks);
    }

    [Fact]
    public void An_unrelated_key_does_nothing()
    {
        var sink = new RecordingSink();
        var backend = new PointerBackend([], () => sink, action => action());

        backend.Dispatch(Event(0x01, 30, 1), 0);

        Assert.Empty(sink.Moves);
        Assert.Equal(0, sink.Clicks);
    }

    [Fact]
    public void A_reset_drops_a_touch_that_was_in_progress()
    {
        var tracker = new TouchpadTracker(100, 100);
        Assert.Null(tracker.Feed(0x03, 0x39, 1, 0));
        Assert.Null(tracker.Feed(0x03, 0x35, 10, 0));
        Assert.Null(tracker.Feed(0x03, 0x36, 10, 0));
        Assert.Null(tracker.Feed(0x00, 0x00, 0, 0));
        Assert.Null(tracker.Feed(0x03, 0x35, 20, 0));
        Assert.NotNull(tracker.Feed(0x00, 0x00, 0, 0));

        tracker.Reset();

        Assert.Null(tracker.Feed(0x00, 0x00, 0, 0));
    }

    [Fact]
    public void The_event_decoder_reads_a_negative_value_in_one_load()
    {
        Assert.Equal(
            ((ushort)0x02, (ushort)0x01, -3),
            PointerBackend.Decode(Event(0x02, 0x01, -3), 0));
    }

    [Fact]
    public void The_event_timestamp_is_read_from_the_header()
    {
        var buffer = new byte[24];
        BitConverter.TryWriteBytes(buffer.AsSpan(0, 8), 12L);
        BitConverter.TryWriteBytes(buffer.AsSpan(8, 8), 345678L);

        Assert.Equal(12345, PointerBackend.TimestampMilliseconds(buffer, 0));
    }

    [Fact]
    public void The_capability_bit_is_read_at_the_code_position()
    {
        var bits = new byte[96];
        bits[30 / 8] |= (byte)(1 << (30 % 8));

        Assert.True(PointerBackend.HasBit(bits, 30));
        Assert.False(PointerBackend.HasBit(bits, 31));
        Assert.False(PointerBackend.HasBit(bits, 800));
    }

    [Fact]
    public void A_touchpad_swipe_moves_the_cursor_by_a_fraction_of_the_pad()
    {
        var sink = new RecordingSink();
        var backend = new PointerBackend([], () => sink, action => action());
        var tracker = new TouchpadTracker(1000, 500);

        Feed(backend, tracker, (0x03, 0x39, 7), (0x03, 0x35, 100), (0x03, 0x36, 100), (0x00, 0x00, 0));
        Feed(backend, tracker, (0x03, 0x35, 200), (0x03, 0x36, 150), (0x00, 0x00, 0));

        Assert.Equal([(0.1, 0.1)], sink.Fractions);
    }

    [Fact]
    public void A_short_still_touch_taps()
    {
        var tracker = new TouchpadTracker(1000, 500);

        Assert.Null(tracker.Feed(0x03, 0x39, 1, 0));
        Assert.Null(tracker.Feed(0x03, 0x35, 100, 0));
        Assert.Null(tracker.Feed(0x03, 0x36, 100, 0));
        Assert.Null(tracker.Feed(0x00, 0x00, 0, 0));
        Assert.Null(tracker.Feed(0x03, 0x39, -1, 100));

        Assert.True(tracker.Feed(0x00, 0x00, 0, 100)?.Tap);
    }

    [Fact]
    public void A_long_touch_is_not_a_tap()
    {
        var tracker = new TouchpadTracker(1000, 500);

        _ = tracker.Feed(0x03, 0x39, 1, 0);
        _ = tracker.Feed(0x03, 0x35, 100, 0);
        _ = tracker.Feed(0x03, 0x36, 100, 0);
        _ = tracker.Feed(0x00, 0x00, 0, 0);
        _ = tracker.Feed(0x03, 0x39, -1, 900);

        Assert.Null(tracker.Feed(0x00, 0x00, 0, 900));
    }

    [Fact]
    public void A_dragging_touch_is_not_a_tap()
    {
        var tracker = new TouchpadTracker(1000, 500);

        _ = tracker.Feed(0x03, 0x39, 1, 0);
        _ = tracker.Feed(0x03, 0x35, 100, 0);
        _ = tracker.Feed(0x03, 0x36, 100, 0);
        _ = tracker.Feed(0x00, 0x00, 0, 0);
        _ = tracker.Feed(0x03, 0x35, 400, 50);
        _ = tracker.Feed(0x00, 0x00, 0, 50);
        _ = tracker.Feed(0x03, 0x39, -1, 100);

        Assert.False(tracker.Feed(0x00, 0x00, 0, 100)?.Tap ?? false);
    }

    [Fact]
    public void A_new_touch_at_the_same_x_still_tracks_vertical_motion()
    {
        var tracker = new TouchpadTracker(1000, 500);
        _ = tracker.Feed(0x03, 0x39, 1, 0);
        _ = tracker.Feed(0x03, 0x35, 900, 0);
        _ = tracker.Feed(0x03, 0x36, 100, 0);
        _ = tracker.Feed(0x00, 0x00, 0, 0);
        _ = tracker.Feed(0x03, 0x39, -1, 600);
        _ = tracker.Feed(0x00, 0x00, 0, 600);

        _ = tracker.Feed(0x03, 0x39, 2, 1000);
        _ = tracker.Feed(0x03, 0x36, 100, 1000);
        _ = tracker.Feed(0x00, 0x00, 0, 1000);
        _ = tracker.Feed(0x03, 0x36, 150, 1020);
        var action = tracker.Feed(0x00, 0x00, 0, 1020);

        Assert.Equal(0.0, action?.DeltaX);
        Assert.Equal(0.1, action?.DeltaY);
        Assert.False(action?.Tap);
    }

    [Fact]
    public void A_second_finger_is_ignored()
    {
        var tracker = new TouchpadTracker(1000, 500);

        _ = tracker.Feed(0x03, 0x39, 1, 0);
        _ = tracker.Feed(0x03, 0x35, 100, 0);
        _ = tracker.Feed(0x03, 0x36, 100, 0);
        _ = tracker.Feed(0x00, 0x00, 0, 0);
        _ = tracker.Feed(0x03, 0x2F, 1, 10);
        _ = tracker.Feed(0x03, 0x39, 2, 10);
        _ = tracker.Feed(0x03, 0x35, 900, 10);

        Assert.Null(tracker.Feed(0x00, 0x00, 0, 10));
    }

    private static void Feed(PointerBackend backend, TouchpadTracker tracker, params (ushort Type, ushort Code, int Value)[] events)
    {
        foreach (var (type, code, value) in events)
        {
            backend.Dispatch(Event(type, code, value), 0, tracker);
        }
    }

    private static byte[] Event(ushort type, ushort code, int value)
    {
        var buffer = new byte[24];
        BitConverter.TryWriteBytes(buffer.AsSpan(16, 2), type);
        BitConverter.TryWriteBytes(buffer.AsSpan(18, 2), code);
        BitConverter.TryWriteBytes(buffer.AsSpan(20, 4), value);
        return buffer;
    }

    private sealed class RecordingSink : IPointerSink
    {
        internal List<Point> Moves { get; } = [];

        internal List<(double, double)> Fractions { get; } = [];

        internal int Clicks { get; private set; }

        internal int Downs { get; private set; }

        internal int Ups { get; private set; }

        public void MoveCursor(Point delta) => Moves.Add(delta);

        public void MoveByFraction(double horizontal, double vertical) =>
            Fractions.Add((Math.Round(horizontal, 6), Math.Round(vertical, 6)));

        public void Click() => Clicks += 1;

        public void PointerDown() => Downs += 1;

        public void PointerUp() => Ups += 1;
    }
}
