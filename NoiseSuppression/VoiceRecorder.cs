using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>
/// Records a mono 16 kHz 16-bit PCM WAV sample with the Windows waveIn API, for Voice ID
/// enrollment. The device is chosen by name (the built-in "Microphone Array" first).
/// </summary>
internal static class VoiceRecorder
{
    public const int SampleRate = 16000;
    private const short Channels = 1;
    private const short BitsPerSample = 16;

    public static async Task RecordAsync(string wavPath, TimeSpan duration, IProgress<double>? progress, CancellationToken token)
    {
        var deviceId = FindDevice();
        var format = new WAVEFORMATEX
        {
            wFormatTag = 1,
            nChannels = Channels,
            nSamplesPerSec = SampleRate,
            wBitsPerSample = BitsPerSample,
            nBlockAlign = (short)(Channels * BitsPerSample / 8),
            nAvgBytesPerSec = SampleRate * Channels * BitsPerSample / 8,
            cbSize = 0
        };

        var totalBytes = (int)(format.nAvgBytesPerSec * duration.TotalSeconds);
        totalBytes -= totalBytes % format.nBlockAlign;

        var buffer = Marshal.AllocHGlobal(totalBytes);
        var headerPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WAVEHDR>());
        var handle = IntPtr.Zero;

        try
        {
            Check(waveInOpen(out handle, deviceId, ref format, IntPtr.Zero, IntPtr.Zero, 0), "waveInOpen");

            var header = new WAVEHDR { lpData = buffer, dwBufferLength = (uint)totalBytes };
            Marshal.StructureToPtr(header, headerPtr, false);
            var headerSize = (uint)Marshal.SizeOf<WAVEHDR>();

            Check(waveInPrepareHeader(handle, headerPtr, headerSize), "waveInPrepareHeader");
            Check(waveInAddBuffer(handle, headerPtr, headerSize), "waveInAddBuffer");
            Check(waveInStart(handle), "waveInStart");

            var started = DateTime.UtcNow;
            while (true)
            {
                header = Marshal.PtrToStructure<WAVEHDR>(headerPtr);
                if ((header.dwFlags & WHDR_DONE) != 0)
                    break;

                if (token.IsCancellationRequested)
                {
                    waveInReset(handle);
                    token.ThrowIfCancellationRequested();
                }

                progress?.Report(Math.Min(1.0, (DateTime.UtcNow - started).TotalSeconds / duration.TotalSeconds));
                await Task.Delay(100, CancellationToken.None).ConfigureAwait(false);
            }

            waveInStop(handle);
            waveInUnprepareHeader(handle, headerPtr, headerSize);

            var recorded = (int)header.dwBytesRecorded;
            var data = new byte[recorded];
            Marshal.Copy(buffer, data, 0, recorded);
            WriteWav(wavPath, data, format);
            progress?.Report(1.0);
        }
        finally
        {
            if (handle != IntPtr.Zero)
                waveInClose(handle);
            Marshal.FreeHGlobal(headerPtr);
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static uint FindDevice()
    {
        var count = waveInGetNumDevs();
        uint? fallback = null;

        for (uint i = 0; i < count; i++)
        {
            if (waveInGetDevCapsW((UIntPtr)i, out var caps, (uint)Marshal.SizeOf<WAVEINCAPSW>()) != 0)
                continue;

            if (caps.szPname.Contains("Array", StringComparison.OrdinalIgnoreCase))
                return i;

            if (fallback is null && caps.szPname.Contains("Realtek", StringComparison.OrdinalIgnoreCase))
                fallback = i;
        }

        return fallback ?? WAVE_MAPPER;
    }

    private static void WriteWav(string path, byte[] pcm, WAVEFORMATEX format)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8);
        w.Write(36 + pcm.Length);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write(format.wFormatTag);
        w.Write(format.nChannels);
        w.Write(format.nSamplesPerSec);
        w.Write(format.nAvgBytesPerSec);
        w.Write(format.nBlockAlign);
        w.Write(format.wBitsPerSample);
        w.Write("data"u8);
        w.Write(pcm.Length);
        w.Write(pcm);
    }

    private static void Check(int result, string what)
    {
        if (result != 0)
            throw new InvalidOperationException($"{what} failed (MMRESULT {result}).");
    }

    private const uint WAVE_MAPPER = unchecked((uint)-1);
    private const uint WHDR_DONE = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public short wFormatTag;
        public short nChannels;
        public int nSamplesPerSec;
        public int nAvgBytesPerSec;
        public short nBlockAlign;
        public short wBitsPerSample;
        public short cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WAVEINCAPSW
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels;
        public ushort wReserved1;
    }

    [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int waveInGetDevCapsW(UIntPtr uDeviceID, out WAVEINCAPSW pwic, uint cbwic);
    [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr phwi, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInStop(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr hwi);
}
