// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.App;

[SupportedOSPlatform("linux")]
internal static class VtConsole
{
    internal const string Text = "text";

    internal const string Graphics = "graphics";

    internal const string Unknown = "unknown";

    private const nuint SetModeRequest = 0x4B3A;

    private const nuint GetModeRequest = 0x4B3B;

    private const int TextMode = 0x00;

    private const int GraphicsMode = 0x01;

    private const int TextModeZero = 0x02;

    private const int TextModeOne = 0x03;

    internal static int Claim(string path) => SetMode(path, GraphicsMode);

    internal static int Release(string path) => SetMode(path, TextMode);

    internal static int Query(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            Console.Error.WriteLine("greetings: a virtual terminal path is required.");
            return 2;
        }

        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var descriptor = (int)handle.DangerousGetHandle();
            var mode = 0;
            if (IoctlRead(descriptor, GetModeRequest, ref mode) != 0)
            {
                Console.Error.WriteLine($"greetings: {path} refused the console query.");
                return 1;
            }

            var described = DescribeMode(mode);
            Console.WriteLine(described);
            return described == Unknown ? 1 : 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"greetings: {path} could not be opened ({exception.GetType().Name}).");
            return 1;
        }
    }

    internal static string DescribeMode(int mode) => mode switch
    {
        GraphicsMode => Graphics,
        TextMode or TextModeZero or TextModeOne => Text,
        _ => Unknown,
    };

    private static int SetMode(string path, int mode)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            Console.Error.WriteLine("greetings: a virtual terminal path is required.");
            return 2;
        }

        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            var descriptor = (int)handle.DangerousGetHandle();
            if (Ioctl(descriptor, SetModeRequest, mode) != 0)
            {
                Console.Error.WriteLine($"greetings: {path} refused the console mode.");
                return 1;
            }

            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"greetings: {path} could not be opened ({exception.GetType().Name}).");
            return 1;
        }
    }

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int Ioctl(int descriptor, nuint request, int argument);

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int IoctlRead(int descriptor, nuint request, ref int argument);
}
