// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Adapters;

public sealed record DeviceGrant(int Card, int Vt, IReadOnlyList<string> Devices)
{
    public const string Signature = "greetings-devices/2";

    public string Encode() =>
        $"{Signature} card={Card} vt={Vt} devices={string.Join('|', Devices)}";

    public static Result<DeviceGrant> Decode(string header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return Invalid("the header is empty");
        }

        var fields = header.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 4 || fields[0] != Signature)
        {
            return Invalid("the header is not a device grant");
        }

        if (!TryField(fields[1], "card", out var card) ||
            !TryField(fields[2], "vt", out var vt) ||
            !TryDevices(fields[3], out var devices))
        {
            return Invalid("a field is missing or malformed");
        }

        return Result<DeviceGrant>.Success(new DeviceGrant(card, vt, devices));
    }

    private static bool TryField(string field, string name, out int value)
    {
        value = 0;
        return field.StartsWith(name + "=", StringComparison.Ordinal) &&
            int.TryParse(field[(name.Length + 1)..], out value) &&
            value >= 0;
    }

    private static bool TryDevices(string field, out IReadOnlyList<string> devices)
    {
        devices = [];
        if (!field.StartsWith("devices=", StringComparison.Ordinal))
        {
            return false;
        }

        var body = field["devices=".Length..];
        if (body.Length == 0)
        {
            return true;
        }

        var parsed = new List<string>();
        foreach (var path in body.Split('|'))
        {
            if (!path.StartsWith('/') || path.Contains(' ', StringComparison.Ordinal) || parsed.Count >= 64)
            {
                return false;
            }

            parsed.Add(path);
        }

        devices = parsed;
        return true;
    }

    private static Result<DeviceGrant> Invalid(string message) =>
        Result<DeviceGrant>.Failure(new CoreError("devices.grant", message));
}
