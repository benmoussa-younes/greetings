// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Greetings.Core.Models;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class SystemQuickControl(
    string backlightRoot = "/sys/class/backlight",
    Func<int?>? audioRead = null,
    Func<int, int?>? audioSet = null) : IQuickControlBackend
{
    private readonly Func<int?> _audioRead = audioRead ?? Audio.Read;

    private readonly Func<int, int?> _audioSet = audioSet ?? Audio.Set;

    public QuickStatus Read() => new(Brightness.Read(backlightRoot), _audioRead());

    public QuickStatus SetBrightness(int percent) => new(Brightness.Set(backlightRoot, percent), _audioRead());

    public QuickStatus SetAudio(int percent) => new(Brightness.Read(backlightRoot), _audioSet(percent));
}

internal static class Brightness
{
    public static int? Read(string root)
    {
        return TryReadDevice(root, out var current, out var maximum, out _)
            ? Percent(current, maximum)
            : null;
    }

    public static int? Set(string root, int percent)
    {
        if (!TryReadDevice(root, out _, out var maximum, out var brightnessPath))
        {
            return null;
        }

        var clamped = Math.Clamp(percent, QuickStatus.MinimumBrightnessPercent, 100);
        var target = (long)Math.Round(clamped * maximum / 100.0, MidpointRounding.AwayFromZero);
        try
        {
            File.WriteAllText(brightnessPath, target.ToString(CultureInfo.InvariantCulture));
            return Read(root);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static int? Percent(long current, long maximum) =>
        maximum > 0
            ? Math.Clamp(
                (int)Math.Round(Math.Clamp(current, 0, maximum) * 100.0 / maximum, MidpointRounding.AwayFromZero),
                QuickStatus.MinimumBrightnessPercent,
                100)
            : null;

    private static bool TryReadDevice(string root, out long current, out long maximum, out string brightnessPath)
    {
        current = 0;
        maximum = 0;
        brightnessPath = string.Empty;
        try
        {
            if (!Directory.Exists(root))
            {
                return false;
            }

            var directories = Directory.GetDirectories(root);
            Array.Sort(directories, StringComparer.Ordinal);
            foreach (var directory in directories)
            {
                var brightness = Path.Combine(directory, "brightness");
                var maxPath = Path.Combine(directory, "max_brightness");
                if (!File.Exists(brightness) || !File.Exists(maxPath))
                {
                    continue;
                }

                if (!long.TryParse(File.ReadAllText(brightness).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                    || !long.TryParse(File.ReadAllText(maxPath).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit)
                    || limit <= 0)
                {
                    continue;
                }

                current = value;
                maximum = limit;
                brightnessPath = brightness;
                return true;
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

[SupportedOSPlatform("linux")]
internal static class Audio
{
    private static readonly string[] Names = ["Master", "PCM"];

    public static int? Read() => TryRead(out var percent) ? percent : null;

    public static int? Set(int percent)
    {
        if (!TryOpen(out var mixer, out var element, out var minimum, out var maximum))
        {
            return null;
        }

        try
        {
            var clamped = Math.Clamp(percent, 0, 100);
            var target = minimum + (long)Math.Round(clamped * (maximum - minimum) / 100.0, MidpointRounding.AwayFromZero);
            return snd_mixer_selem_set_playback_volume_all(element, target) == 0
                ? Read()
                : null;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            _ = snd_mixer_close(mixer);
        }
    }

    private static bool TryRead(out int percent)
    {
        percent = 0;
        if (!TryOpen(out var mixer, out var element, out var minimum, out var maximum))
        {
            return false;
        }

        try
        {
            return snd_mixer_selem_get_playback_volume(element, 0, out var value) == 0
                && TryPercent(value, minimum, maximum, out percent);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
        finally
        {
            _ = snd_mixer_close(mixer);
        }
    }

    private static bool TryOpen(out IntPtr mixer, out IntPtr element, out long minimum, out long maximum)
    {
        mixer = IntPtr.Zero;
        element = IntPtr.Zero;
        minimum = 0;
        maximum = 0;
        try
        {
            if (snd_mixer_open(out mixer, 0) < 0 || mixer == IntPtr.Zero)
            {
                return false;
            }

            var attached = snd_mixer_attach(mixer, "default") == 0
                || snd_mixer_attach(mixer, "hw:0") == 0;
            if (!attached
                || snd_mixer_selem_register(mixer, IntPtr.Zero, IntPtr.Zero) < 0
                || snd_mixer_load(mixer) < 0)
            {
                Close(mixer);
                mixer = IntPtr.Zero;
                return false;
            }

            foreach (var name in Names)
            {
                if (snd_mixer_selem_id_malloc(out var id) != 0 || id == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    snd_mixer_selem_id_set_name(id, name);
                    snd_mixer_selem_id_set_index(id, 0);
                    var candidate = snd_mixer_find_selem(mixer, id);
                    if (candidate == IntPtr.Zero || snd_mixer_selem_has_playback_volume(candidate) <= 0)
                    {
                        continue;
                    }

                    if (snd_mixer_selem_get_playback_volume_range(candidate, out minimum, out maximum) != 0 || maximum <= minimum)
                    {
                        continue;
                    }

                    element = candidate;
                    return true;
                }
                finally
                {
                    snd_mixer_selem_id_free(id);
                }
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        Close(mixer);
        mixer = IntPtr.Zero;
        return false;
    }

    private static void Close(IntPtr mixer)
    {
        if (mixer != IntPtr.Zero)
        {
            _ = snd_mixer_close(mixer);
        }
    }

    private static bool TryPercent(long value, long minimum, long maximum, out int percent)
    {
        percent = 0;
        if (maximum <= minimum)
        {
            return false;
        }

        percent = (int)Math.Round((Math.Clamp(value, minimum, maximum) - minimum) * 100.0 / (maximum - minimum), MidpointRounding.AwayFromZero);
        return true;
    }

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_open")]
    private static extern int snd_mixer_open(out IntPtr mixer, int mode);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_attach")]
    private static extern int snd_mixer_attach(IntPtr mixer, string name);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_register")]
    private static extern int snd_mixer_selem_register(IntPtr mixer, IntPtr options, IntPtr classPointer);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_load")]
    private static extern int snd_mixer_load(IntPtr mixer);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_close")]
    private static extern int snd_mixer_close(IntPtr mixer);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_id_malloc")]
    private static extern int snd_mixer_selem_id_malloc(out IntPtr id);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_id_free")]
    private static extern void snd_mixer_selem_id_free(IntPtr id);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_id_set_name")]
    private static extern void snd_mixer_selem_id_set_name(IntPtr id, string name);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_id_set_index")]
    private static extern void snd_mixer_selem_id_set_index(IntPtr id, uint index);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_find_selem")]
    private static extern IntPtr snd_mixer_find_selem(IntPtr mixer, IntPtr id);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_has_playback_volume")]
    private static extern int snd_mixer_selem_has_playback_volume(IntPtr element);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_get_playback_volume_range")]
    private static extern int snd_mixer_selem_get_playback_volume_range(IntPtr element, out long minimum, out long maximum);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_get_playback_volume")]
    private static extern int snd_mixer_selem_get_playback_volume(IntPtr element, int channel, out long value);

    [DllImport("libasound.so.2", EntryPoint = "snd_mixer_selem_set_playback_volume_all")]
    private static extern int snd_mixer_selem_set_playback_volume_all(IntPtr element, long value);
}
