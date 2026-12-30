using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>
/// Thin wrapper over AISpeech's control library (AispeechSDK.dll), which ships inside Lenovo
/// Vantage's SmartNoiseCancelledAddin. The library is a client of the AISpeech service
/// (AISControlService.exe, service "AISpeechService"), reached over a local RPC endpoint.
/// Signatures were recovered from the exported functions (cdecl, x64). Endpoint ids are ANSI
/// strings such as "{0.0.1.00000000}.{guid}"; null means the default capture device.
/// </summary>
internal sealed unsafe class AispeechSdk : IDisposable
{
    public const string DllName = "AispeechSDK.dll";
    public const string VantageAddinFolder = @"C:\ProgramData\Lenovo\Vantage\Addins\SmartNoiseCancelledAddin";

    private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;

    private readonly IntPtr _module;

    private readonly delegate* unmanaged[Cdecl]<byte> _init;
    private readonly delegate* unmanaged[Cdecl]<byte> _deinit;
    private readonly delegate* unmanaged[Cdecl]<byte> _algorithmSupport;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _getCurrentMode;
    private readonly delegate* unmanaged[Cdecl]<int, byte*, int> _setEffectMode;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _getMicAbility;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _querySpacialSupport;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _queryVoiceIdStatus;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _removeVoiceId;
    private readonly delegate* unmanaged[Cdecl]<char*, byte*, int> _wSetVoiceId;
    private readonly delegate* unmanaged[Cdecl]<byte*, byte*, int> _setVoiceId;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _queryDownLinkStatus;
    private readonly delegate* unmanaged[Cdecl]<int, byte*, int> _setDownLinkStatus;
    private readonly delegate* unmanaged[Cdecl]<int> _queryRawModeStatus;

    public string LoadedFrom { get; }

    private AispeechSdk(IntPtr module, string path)
    {
        _module = module;
        LoadedFrom = path;

        _init = (delegate* unmanaged[Cdecl]<byte>)Export("Init_Audio_Control");
        _deinit = (delegate* unmanaged[Cdecl]<byte>)Export("Deinit_Audio_Control");
        _algorithmSupport = (delegate* unmanaged[Cdecl]<byte>)Export("AlgorithmSupport");
        _getCurrentMode = (delegate* unmanaged[Cdecl]<byte*, int>)Export("GetCurrentMode");
        _setEffectMode = (delegate* unmanaged[Cdecl]<int, byte*, int>)Export("SetEffectMode");
        _getMicAbility = (delegate* unmanaged[Cdecl]<byte*, int>)Export("GetMicAbilityByEndpoint");
        _querySpacialSupport = (delegate* unmanaged[Cdecl]<byte*, int>)Export("QuerySpacialSupport");
        _queryVoiceIdStatus = (delegate* unmanaged[Cdecl]<byte*, int>)Export("QueryVoiceIDStatus");
        _removeVoiceId = (delegate* unmanaged[Cdecl]<byte*, int>)Export("RemoveVoiceID");
        _wSetVoiceId = (delegate* unmanaged[Cdecl]<char*, byte*, int>)Export("WSetVoiceID");
        _setVoiceId = (delegate* unmanaged[Cdecl]<byte*, byte*, int>)Export("SetVoiceID");
        _queryDownLinkStatus = (delegate* unmanaged[Cdecl]<byte*, int>)Export("QueryDownLinkStatus");
        _setDownLinkStatus = (delegate* unmanaged[Cdecl]<int, byte*, int>)Export("SetDownLinkStatus");
        _queryRawModeStatus = (delegate* unmanaged[Cdecl]<int>)Export("QueryRawModeStatus");
    }

    /// <summary>
    /// Finds AispeechSDK.dll: the newest Vantage add-in version first, then a local cached copy.
    /// When the Vantage copy is used, it is copied to <paramref name="cacheFolder"/> so the
    /// feature keeps working if Vantage removes or updates the add-in.
    /// </summary>
    public static string? Locate(string cacheFolder)
    {
        string? vantageCopy = null;
        try
        {
            if (Directory.Exists(VantageAddinFolder))
            {
                vantageCopy = Directory.EnumerateDirectories(VantageAddinFolder)
                    .Select(d => (Dir: d, Version: Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version(0, 0)))
                    .OrderByDescending(x => x.Version)
                    .Select(x => Path.Combine(x.Dir, DllName))
                    .FirstOrDefault(File.Exists);
            }
        }
        catch
        {
            // Unreadable folder; fall back to the cached copy.
        }

        var cached = Path.Combine(cacheFolder, DllName);

        if (vantageCopy is not null)
        {
            try
            {
                Directory.CreateDirectory(cacheFolder);
                var src = new FileInfo(vantageCopy);
                var dst = new FileInfo(cached);
                if (!dst.Exists || dst.Length != src.Length || dst.LastWriteTimeUtc != src.LastWriteTimeUtc)
                    File.Copy(vantageCopy, cached, true);
            }
            catch
            {
                // The cache is best effort.
            }

            return vantageCopy;
        }

        return File.Exists(cached) ? cached : null;
    }

    public static AispeechSdk Load(string path)
    {
        var module = LoadLibraryExW(path, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (module == IntPtr.Zero)
            throw new DllNotFoundException($"Could not load {path} (error {Marshal.GetLastWin32Error()}).");

        return new AispeechSdk(module, path);
    }

    private IntPtr Export(string name)
    {
        // Missing exports stay null; each call checks before invoking.
        NativeLibrary.TryGetExport(_module, name, out var address);
        return address;
    }

    public bool Init() => _init != null && _init() != 0;

    public bool Deinit() => _deinit != null && _deinit() != 0;

    public bool AlgorithmSupport() => _algorithmSupport != null && _algorithmSupport() != 0;

    public int GetCurrentMode(string? endpoint)
    {
        if (_getCurrentMode == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _getCurrentMode(ep);
    }

    public int SetEffectMode(int mode, string? endpoint)
    {
        if (_setEffectMode == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _setEffectMode(mode, ep);
    }

    public int GetMicAbility(string? endpoint)
    {
        if (_getMicAbility == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _getMicAbility(ep);
    }

    public int QuerySpacialSupport(string? endpoint)
    {
        if (_querySpacialSupport == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _querySpacialSupport(ep);
    }

    public int QueryVoiceIdStatus(string? endpoint)
    {
        if (_queryVoiceIdStatus == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _queryVoiceIdStatus(ep);
    }

    public int RemoveVoiceId(string? endpoint)
    {
        if (_removeVoiceId == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _removeVoiceId(ep);
    }

    public int QueryDownLinkStatus(string? endpoint)
    {
        if (_queryDownLinkStatus == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _queryDownLinkStatus(ep);
    }

    public int SetDownLinkStatus(bool enabled, string? endpoint)
    {
        if (_setDownLinkStatus == null) return -1;
        fixed (byte* ep = Ansi(endpoint)) return _setDownLinkStatus(enabled ? 1 : 0, ep);
    }

    public int QueryRawModeStatus() => _queryRawModeStatus == null ? -1 : _queryRawModeStatus();

    public bool HasVoiceIdEnrollment => _wSetVoiceId != null || _setVoiceId != null;

    /// <summary>Hands a recorded voice sample (WAV file) to the service for Voice ID enrollment.</summary>
    public int SetVoiceIdFromFile(string wavPath, string? endpoint)
    {
        var result = -1;

        if (_wSetVoiceId != null)
        {
            fixed (char* w = wavPath)
            fixed (byte* ep = Ansi(endpoint))
                result = _wSetVoiceId(w, ep);

            if (result >= 0)
                return result;
        }

        if (_setVoiceId != null)
        {
            fixed (byte* p = Encoding.Default.GetBytes(wavPath + "\0"))
            fixed (byte* ep = Ansi(endpoint))
                result = _setVoiceId(p, ep);
        }

        return result;
    }

    private static byte[]? Ansi(string? value) => value is null ? null : Encoding.ASCII.GetBytes(value + "\0");

    public void Dispose()
    {
        // The module stays loaded for the process lifetime: the SDK keeps an RPC binding and
        // a callback thread, and unloading it underneath them is unsafe.
    }

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryExW(string lpLibFileName, IntPtr hFile, uint dwFlags);
}
