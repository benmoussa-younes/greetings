// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.App.Input;

internal readonly record struct TouchpadAction(double DeltaX, double DeltaY, bool Tap);

internal sealed class TouchpadTracker(double rangeX, double rangeY)
{
    private readonly object _lock = new object();

    private const ushort EventSync = 0x00;

    private const ushort EventAbsolute = 0x03;

    private const ushort Slot = 0x2F;

    private const ushort TrackingId = 0x39;

    private const ushort PositionX = 0x35;

    private const ushort PositionY = 0x36;

    private const long TapMilliseconds = 250;

    private const double TapTravel = 0.03;

    private int _slot;

    private bool _touching;

    private bool _hasX;

    private bool _hasY;

    private bool _hasPrevious;

    private bool _pendingTap;

    private double _x;

    private double _y;

    private double _previousX;

    private double _previousY;

    private double _travel;

    private long _downAt;

    internal void Reset()
    {
        lock (_lock)
        {
            _slot = 0;
            _touching = false;
            _hasX = false;
            _hasY = false;
            _hasPrevious = false;
            _pendingTap = false;
            _x = 0;
            _y = 0;
            _previousX = 0;
            _previousY = 0;
            _travel = 0;
            _downAt = 0;
        }
    }

    internal TouchpadAction? Feed(ushort type, ushort code, int value, long nowMilliseconds)
    {
        lock (_lock)
        {
            if (type == EventAbsolute)
            {
                Absorb(code, value, nowMilliseconds);
                return null;
            }

            return type == EventSync && code == 0 ? Report() : null;
        }
    }

    private void Absorb(ushort code, int value, long nowMilliseconds)
    {
        if (code == Slot)
        {
            _slot = value;
            return;
        }

        if (_slot != 0)
        {
            return;
        }

        switch (code)
        {
            case TrackingId when value >= 0:
                _touching = true;
                _hasPrevious = false;
                _travel = 0;
                _downAt = nowMilliseconds;
                break;
            case TrackingId:
                _pendingTap = _touching && nowMilliseconds - _downAt <= TapMilliseconds && _travel <= TapTravel;
                _touching = false;
                _hasPrevious = false;
                break;
            case PositionX:
                _x = value;
                _hasX = true;
                break;
            case PositionY:
                _y = value;
                _hasY = true;
                break;
        }
    }

    private TouchpadAction? Report()
    {
        var tap = _pendingTap;
        _pendingTap = false;
        var deltaX = 0.0;
        var deltaY = 0.0;
        if (_touching && _hasX && _hasY)
        {
            if (_hasPrevious)
            {
                deltaX = (_x - _previousX) / rangeX;
                deltaY = (_y - _previousY) / rangeY;
                _travel += Math.Abs(deltaX) + Math.Abs(deltaY);
            }

            _previousX = _x;
            _previousY = _y;
            _hasPrevious = true;
        }

        return deltaX != 0 || deltaY != 0 || tap ? new TouchpadAction(deltaX, deltaY, tap) : null;
    }
}
