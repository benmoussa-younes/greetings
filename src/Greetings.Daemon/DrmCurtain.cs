// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed unsafe class DrmCurtain : IDisposable
{
    private const int ProtRead = 1;

    private const int ProtWrite = 2;

    private const int MapShared = 1;

    private const uint Connected = 1;

    private const uint PreferredMode = 8;

    private const uint Backdrop = 0x00041F16;

    private int _descriptor;
    private uint _handle;
    private uint _fbId;
    private ulong _mappedLength;
    private nint _mapped;
    private uint _connectorId;
    private uint _crtcId;
    private ModeInfo _mode;

    internal static void DrainEvents(int descriptor)
    {
        var context = new EventContext { Version = 4 };
        var poll = new PollFd { Fd = descriptor, Events = PollIn };
        for (var guard = 0; guard < 1024; guard++)
        {
            poll.Revents = 0;
            if (Poll(ref poll, 1, 0) <= 0)
            {
                return;
            }

            if (HandleEvent(descriptor, ref context) != 0)
            {
                return;
            }
        }
    }

    public bool Show(int descriptor)
    {
        if (_fbId == 0 || _descriptor != descriptor)
        {
            DisposeResources();
            if (!TryCreate(descriptor))
            {
                return false;
            }
        }

        if (TrySetCrtc())
        {
            return true;
        }

        DisposeResources();
        return TryCreate(descriptor) && TrySetCrtc();
    }

    public void Dispose()
    {
        DisposeResources();
    }

    private bool TryCreate(int descriptor)
    {
        var resources = DrmGetResources(descriptor);
        if (resources is null)
        {
            return false;
        }

        try
        {
            uint connectorId = 0;
            uint encoderId = 0;
            ModeInfo mode = default;
            var found = false;
            for (var index = 0; index < resources->CountConnectors; index++)
            {
                var connector = DrmGetConnector(descriptor, resources->Connectors[index]);
                if (connector is null)
                {
                    continue;
                }

                try
                {
                    if (connector->Connection != Connected ||
                        connector->CountModes <= 0 ||
                        connector->Modes is null)
                    {
                        continue;
                    }

                    connectorId = connector->ConnectorId;
                    encoderId = connector->EncoderId;
                    mode = connector->Modes[0];
                    for (var modeIndex = 0; modeIndex < connector->CountModes; modeIndex++)
                    {
                        if (((uint)connector->Modes[modeIndex].Type & PreferredMode) != 0)
                        {
                            mode = connector->Modes[modeIndex];
                            break;
                        }
                    }

                    found = true;
                    break;
                }
                finally
                {
                    DrmFreeConnector(connector);
                }
            }

            if (!found || mode.HDisplay == 0 || mode.VDisplay == 0)
            {
                return false;
            }

            var crtcId = 0u;
            if (encoderId != 0)
            {
                var encoder = DrmGetEncoder(descriptor, encoderId);
                if (encoder is not null)
                {
                    crtcId = encoder->CrtcId;
                    DrmFreeEncoder(encoder);
                }
            }

            if (crtcId == 0)
            {
                for (var index = 0; index < resources->CountCrtcs; index++)
                {
                    var crtc = DrmGetCrtc(descriptor, resources->Crtcs[index]);
                    if (crtc is null)
                    {
                        continue;
                    }

                    if (crtc->ModeValid != 0)
                    {
                        crtcId = crtc->CrtcId;
                        DrmFreeCrtc(crtc);
                        break;
                    }

                    DrmFreeCrtc(crtc);
                }
            }

            if (crtcId == 0 && resources->CountCrtcs > 0)
            {
                crtcId = resources->Crtcs[0];
            }

            if (crtcId == 0)
            {
                return false;
            }

            if (DrmCreateDumbBuffer(
                    descriptor,
                    mode.HDisplay,
                    mode.VDisplay,
                    32,
                    0,
                    out var handle,
                    out var pitch,
                    out var size) != 0)
            {
                return false;
            }

            var mapped = (nint)0;
            var created = false;
            try
            {
                if (DrmMapDumbBuffer(descriptor, handle, out var offset) != 0 ||
                    (mapped = Mmap(0, size, ProtRead | ProtWrite, MapShared, descriptor, (long)offset)) == -1)
                {
                    return false;
                }

                var pixels = (uint*)mapped;
                var rowWords = (int)(pitch / sizeof(uint));
                for (var y = 0; y < mode.VDisplay; y++)
                {
                    var row = pixels + (y * rowWords);
                    for (var x = 0; x < mode.HDisplay; x++)
                    {
                        row[x] = Backdrop;
                    }
                }

                if (DrmAddFb(
                        descriptor,
                        mode.HDisplay,
                        mode.VDisplay,
                        24,
                        32,
                        pitch,
                        handle,
                        out var fbId) != 0)
                {
                    return false;
                }

                _descriptor = descriptor;
                _handle = handle;
                _fbId = fbId;
                _mappedLength = size;
                _mapped = mapped;
                _connectorId = connectorId;
                _crtcId = crtcId;
                _mode = mode;
                created = true;
                return true;
            }
            finally
            {
                if (!created)
                {
                    if (mapped != 0)
                    {
                        _ = Munmap(mapped, size);
                    }

                    _ = DrmDestroyDumbBuffer(descriptor, handle);
                }
            }
        }
        finally
        {
            DrmFreeResources(resources);
        }
    }

    private bool TrySetCrtc()
    {
        var mode = _mode;
        var connector = _connectorId;
        return DrmSetCrtc(_descriptor, _crtcId, _fbId, 0, 0, &connector, 1, &mode) == 0;
    }

    private void DisposeResources()
    {
        if (_mapped != 0)
        {
            _ = Munmap(_mapped, _mappedLength);
            _mapped = 0;
        }

        if (_fbId != 0 && _descriptor > 0)
        {
            DrmRmFb(_descriptor, _fbId);
        }

        if (_handle != 0 && _descriptor > 0)
        {
            _ = DrmDestroyDumbBuffer(_descriptor, _handle);
        }

        _descriptor = 0;
        _handle = 0;
        _fbId = 0;
        _mappedLength = 0;
        _connectorId = 0;
        _crtcId = 0;
        _mode = default;
    }

    private const short PollIn = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Fd;
        public short Events;
        public short Revents;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventContext
    {
        public int Version;
        public nint VBlankHandler;
        public nint PageFlipHandler;
        public nint PageFlipHandler2;
        public nint SequenceHandler;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ModeInfo
    {
        public uint Clock;
        public ushort HDisplay;
        public ushort HSyncStart;
        public ushort HSyncEnd;
        public ushort HTotal;
        public ushort HSkew;
        public ushort VDisplay;
        public ushort VSyncStart;
        public ushort VSyncEnd;
        public ushort VTotal;
        public ushort VScan;
        public uint VRefresh;
        public uint Flags;
        public uint Type;
        public fixed byte Name[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Resources
    {
        public int CountFbs;
        public uint* Fbs;
        public int CountCrtcs;
        public uint* Crtcs;
        public int CountConnectors;
        public uint* Connectors;
        public int CountEncoders;
        public uint* Encoders;
        public uint MinWidth;
        public uint MaxWidth;
        public uint MinHeight;
        public uint MaxHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Connector
    {
        public uint ConnectorId;
        public uint EncoderId;
        public uint ConnectorType;
        public uint ConnectorTypeId;
        public uint Connection;
        public uint MmWidth;
        public uint MmHeight;
        public uint Subpixel;
        public int CountModes;
        public ModeInfo* Modes;
        public int CountProps;
        public uint* Props;
        public ulong* PropValues;
        public int CountEncoders;
        public uint* Encoders;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Encoder
    {
        public uint EncoderId;
        public uint EncoderType;
        public uint CrtcId;
        public uint PossibleCrtcs;
        public uint PossibleClones;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Crtc
    {
        public uint CrtcId;
        public uint BufferId;
        public uint X;
        public uint Y;
        public uint Width;
        public uint Height;
        public int ModeValid;
        public ModeInfo Mode;
        public int GammaSize;
    }

    [DllImport("libdrm.so.2", EntryPoint = "drmHandleEvent", SetLastError = true)]
    private static extern int HandleEvent(int descriptor, ref EventContext context);

    [DllImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static extern int Poll(ref PollFd descriptors, nuint count, int timeout);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeGetResources", SetLastError = true)]
    private static extern Resources* DrmGetResources(int descriptor);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeFreeResources")]
    private static extern void DrmFreeResources(Resources* resources);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeGetConnector", SetLastError = true)]
    private static extern Connector* DrmGetConnector(int descriptor, uint connector);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeFreeConnector")]
    private static extern void DrmFreeConnector(Connector* connector);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeGetEncoder", SetLastError = true)]
    private static extern Encoder* DrmGetEncoder(int descriptor, uint encoder);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeFreeEncoder")]
    private static extern void DrmFreeEncoder(Encoder* encoder);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeGetCrtc", SetLastError = true)]
    private static extern Crtc* DrmGetCrtc(int descriptor, uint crtc);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeFreeCrtc")]
    private static extern void DrmFreeCrtc(Crtc* crtc);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeCreateDumbBuffer", SetLastError = true)]
    private static extern int DrmCreateDumbBuffer(
        int descriptor,
        uint width,
        uint height,
        uint bpp,
        uint flags,
        out uint handle,
        out uint pitch,
        out ulong size);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeMapDumbBuffer", SetLastError = true)]
    private static extern int DrmMapDumbBuffer(int descriptor, uint handle, out ulong offset);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeDestroyDumbBuffer", SetLastError = true)]
    private static extern int DrmDestroyDumbBuffer(int descriptor, uint handle);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeAddFB", SetLastError = true)]
    private static extern int DrmAddFb(
        int descriptor,
        uint width,
        uint height,
        byte depth,
        byte bpp,
        uint pitch,
        uint handle,
        out uint bufferId);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeRmFB")]
    private static extern void DrmRmFb(int descriptor, uint bufferId);

    [DllImport("libdrm.so.2", EntryPoint = "drmModeSetCrtc", SetLastError = true)]
    private static extern int DrmSetCrtc(
        int descriptor,
        uint crtcId,
        uint bufferId,
        uint x,
        uint y,
        uint* connectors,
        int connectorCount,
        ModeInfo* mode);

    [DllImport("libc", EntryPoint = "mmap", SetLastError = true)]
    private static extern nint Mmap(
        nint address,
        ulong length,
        int protection,
        int flags,
        int descriptor,
        long offset);

    [DllImport("libc", EntryPoint = "munmap")]
    private static extern int Munmap(nint address, ulong length);
}
