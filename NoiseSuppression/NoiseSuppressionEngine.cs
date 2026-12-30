using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LenovoLegionToolkit.Lib.Station.Core;
using LenovoLegionToolkit.Lib.Station.Logging;
using Microsoft.Win32;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

/// <summary>Microphone modes, with the values the AISpeech service and Lenovo Vantage use.</summary>
public enum MicMode
{
    Off = 0,
    Standard = 1,        // Vantage "Standard Mode" (multiple voices); the plugin default
    VoiceFocus = 2,      // Vantage "Voice Focus" (normal)
    Spatial = 3,         // Vantage "Spatial Mode" (voice recognition)
    VoiceId = 4,         // Vantage "VoiceID" (only my voice)
    FarField = 10        // Vantage "Far-Field Mode"
}

public sealed record MicModeOption(MicMode Mode, string Title, string Description, bool IsSelectable, string? Note);

public sealed class NoiseSuppressionState
{
    public bool IsAvailable { get; init; }
    public string? UnavailableReason { get; init; }
    public MicMode? CurrentMode { get; init; }
    public IReadOnlyList<MicModeOption> Modes { get; init; } = [];
    public bool IsSpeakerSupported { get; init; }
    public bool IsSpeakerEnabled { get; init; }
    public bool IsVoiceIdSupported { get; init; }
    public bool IsVoiceIdEnrolled { get; init; }
    public bool CanEnrollVoiceId { get; init; }
    public string MicrophoneName { get; init; } = "";
    public string? SdkPath { get; init; }

    public static NoiseSuppressionState Unavailable(string reason) => new() { IsAvailable = false, UnavailableReason = reason };
}

/// <summary>
/// Controls AISpeech noise suppression through the AISpeech service, the same way Lenovo Vantage does.
/// All SDK calls are serialized and run off the UI thread.
/// </summary>
public sealed class NoiseSuppressionEngine : IAsyncDisposable
{
    public const string SettingMicMode = "MicMode";
    public const string SettingReapplyOnStartup = "ReapplyOnStartup";
    public const string SettingShowOnDashboard = "ShowOnDashboard";
    public const MicMode DefaultMode = MicMode.Standard;
    public static readonly TimeSpan VoiceSampleLength = TimeSpan.FromSeconds(20);

    private const int VoiceIdEnrolled = 1;
    private const int VoiceIdNotEnrolled = 2;

    private readonly IExtensionContext _context;
    private readonly IExtensionLogger _log;
    private readonly string _storagePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private AispeechSdk? _sdk;
    private string? _loadError;

    public event EventHandler? StateChanged;

    public NoiseSuppressionEngine(IExtensionContext context, string storagePath)
    {
        _context = context;
        _log = context.Logger;
        _storagePath = storagePath;
    }

    public static IReadOnlyDictionary<MicMode, (string Title, string Description)> ModeText { get; } = new Dictionary<MicMode, (string, string)>
    {
        [MicMode.Standard] = ("Standard Mode", "360° voice pickup with noise suppression, for meetings with several people. Default."),
        [MicMode.VoiceFocus] = ("Voice Focus", "Picks up only voices in front of the laptop and suppresses noise and voices outside that angle."),
        [MicMode.Spatial] = ("Spatial Mode", "360° pickup of every speaker with spatial detail. Recommended for content creation."),
        [MicMode.VoiceId] = ("VoiceID", "Picks up only your enrolled voice and suppresses noise and other voices."),
        [MicMode.FarField] = ("Far-Field Mode", "Picks up voices up to 4 m away without volume drop."),
        [MicMode.Off] = ("Off Mode", "No voice effects. Captures the original 360° sound."),
    };

    /// <summary>Applies the saved mode, or the default (Standard) on first run.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            var saved = await _context.GetSettingAsync<int?>(SettingMicMode).ConfigureAwait(false);
            var reapply = await _context.GetSettingAsync<bool?>(SettingReapplyOnStartup).ConfigureAwait(false) ?? true;
            var state = await GetStateAsync().ConfigureAwait(false);

            if (!state.IsAvailable)
            {
                _log.Trace($"[NoiseSuppression] Not available: {state.UnavailableReason}");
                return;
            }

            var desired = saved is { } s && Enum.IsDefined(typeof(MicMode), s) ? (MicMode)s : DefaultMode;
            var isFirstRun = saved is null;

            if (!isFirstRun && !reapply)
                return;

            if (state.CurrentMode == desired)
            {
                if (isFirstRun)
                    await _context.SetSettingAsync(SettingMicMode, (int)desired).ConfigureAwait(false);
                return;
            }

            var option = state.Modes.FirstOrDefault(m => m.Mode == desired);
            if (option is null || !option.IsSelectable)
            {
                _log.Trace($"[NoiseSuppression] Saved mode {desired} is not available on this microphone; leaving {state.CurrentMode}.");
                return;
            }

            _log.Trace($"[NoiseSuppression] Applying {(isFirstRun ? "default" : "saved")} mode {desired} (was {state.CurrentMode}).");
            await SetMicModeAsync(desired).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Error("[NoiseSuppression] Startup apply failed", ex);
        }
    }

    public async Task<bool> GetReapplyOnStartupAsync() =>
        await _context.GetSettingAsync<bool?>(SettingReapplyOnStartup).ConfigureAwait(false) ?? true;

    public Task SetReapplyOnStartupAsync(bool value) => _context.SetSettingAsync(SettingReapplyOnStartup, value);

    public Task<NoiseSuppressionState> GetStateAsync() => RunAsync(sdk =>
    {
        var endpoints = AispeechEndpoints.Find();
        var primary = endpoints.FirstOrDefault(e => e.IsActive) ?? endpoints.FirstOrDefault();
        var ep = primary?.Id;

        var mode = sdk.GetCurrentMode(ep);
        if (mode < 0 && ep is not null)
        {
            ep = null;
            mode = sdk.GetCurrentMode(null);
        }

        if (mode < 0)
            return NoiseSuppressionState.Unavailable("The AISpeech service did not report a microphone mode. Make sure the built-in microphone is enabled.");

        var spatial = sdk.QuerySpacialSupport(ep) == 1;
        var voiceId = sdk.QueryVoiceIdStatus(ep);
        var voiceIdSupported = voiceId is VoiceIdEnrolled or VoiceIdNotEnrolled;
        var voiceIdEnrolled = voiceId == VoiceIdEnrolled;
        var downlink = sdk.QueryDownLinkStatus(ep);

        var modes = new List<MicModeOption>
        {
            Option(MicMode.Standard, true),
            Option(MicMode.VoiceFocus, true),
        };

        if (spatial || mode == (int)MicMode.Spatial)
            modes.Add(Option(MicMode.Spatial, true));

        if (voiceIdSupported || mode == (int)MicMode.VoiceId)
            modes.Add(Option(MicMode.VoiceId, voiceIdEnrolled || mode == (int)MicMode.VoiceId,
                voiceIdEnrolled ? "Using your recorded voice." : "Record your voice first."));

        // Far-Field is offered by Vantage only on some models; show it if the service already reports it.
        if (mode == (int)MicMode.FarField)
            modes.Add(Option(MicMode.FarField, true));

        modes.Add(Option(MicMode.Off, true));

        return new NoiseSuppressionState
        {
            IsAvailable = true,
            CurrentMode = Enum.IsDefined(typeof(MicMode), mode) ? (MicMode)mode : null,
            Modes = modes,
            IsSpeakerSupported = downlink is 0 or 1,
            IsSpeakerEnabled = downlink == 1,
            IsVoiceIdSupported = voiceIdSupported,
            IsVoiceIdEnrolled = voiceIdEnrolled,
            CanEnrollVoiceId = voiceIdSupported && sdk.HasVoiceIdEnrollment,
            MicrophoneName = primary?.Name ?? "Default microphone",
            SdkPath = sdk.LoadedFrom
        };
    }, NoiseSuppressionState.Unavailable);

    public async Task<bool> SetMicModeAsync(MicMode mode)
    {
        var ok = await RunAsync(sdk =>
        {
            var targets = AispeechEndpoints.Find().Where(e => e.IsActive).Select(e => (string?)e.Id).ToList();
            if (targets.Count == 0)
                targets.Add(null);

            var success = false;
            foreach (var ep in targets)
            {
                var result = sdk.SetEffectMode((int)mode, ep);
                _log.Trace($"[NoiseSuppression] SetEffectMode({mode}={(int)mode}, {ep ?? "default"}) = {result}");
                success |= result >= 0 && sdk.GetCurrentMode(ep) == (int)mode;
            }
            return success;
        }, _ => false).ConfigureAwait(false);

        if (ok)
            await _context.SetSettingAsync(SettingMicMode, (int)mode).ConfigureAwait(false);

        RaiseStateChanged();
        return ok;
    }

    public async Task<bool> SetSpeakerAsync(bool enabled)
    {
        var ok = await RunAsync(sdk =>
        {
            var ep = PrimaryEndpoint();
            var result = sdk.SetDownLinkStatus(enabled, ep);
            _log.Trace($"[NoiseSuppression] SetDownLinkStatus({enabled}, {ep ?? "default"}) = {result}");
            return result >= 0 && sdk.QueryDownLinkStatus(ep) == (enabled ? 1 : 0);
        }, _ => false).ConfigureAwait(false);

        RaiseStateChanged();
        return ok;
    }

    public async Task<bool> RemoveVoiceIdAsync()
    {
        var ok = await RunAsync(sdk =>
        {
            var ep = PrimaryEndpoint();

            // VoiceID mode needs a voice profile: move to Standard before removing it.
            if (sdk.GetCurrentMode(ep) == (int)MicMode.VoiceId)
                sdk.SetEffectMode((int)DefaultMode, ep);

            var result = sdk.RemoveVoiceId(ep);
            _log.Trace($"[NoiseSuppression] RemoveVoiceID({ep ?? "default"}) = {result}");
            return sdk.QueryVoiceIdStatus(ep) != VoiceIdEnrolled;
        }, _ => false).ConfigureAwait(false);

        RaiseStateChanged();
        return ok;
    }

    /// <summary>
    /// Records a voice sample and hands it to the AISpeech service, like Vantage's "Record" button.
    /// Returns null on success, or an error message.
    /// </summary>
    public async Task<string?> EnrollVoiceIdAsync(IProgress<double>? progress, CancellationToken token)
    {
        var wavPath = Path.Combine(_storagePath, "voiceid-sample.wav");

        try
        {
            await VoiceRecorder.RecordAsync(wavPath, VoiceSampleLength, progress, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return "Recording cancelled.";
        }
        catch (Exception ex)
        {
            _log.Error("[NoiseSuppression] Voice recording failed", ex);
            return $"Could not record from the microphone: {ex.Message}";
        }

        var error = await RunAsync(sdk =>
        {
            var ep = PrimaryEndpoint();
            var result = sdk.SetVoiceIdFromFile(wavPath, ep);
            _log.Trace($"[NoiseSuppression] SetVoiceID(file, {ep ?? "default"}) = {result}");

            for (var i = 0; i < 20; i++)
            {
                if (sdk.QueryVoiceIdStatus(ep) == VoiceIdEnrolled)
                    return null;
                Thread.Sleep(500);
            }

            return result < 0
                ? $"The AISpeech service rejected the voice sample (code {result})."
                : "The AISpeech service did not confirm the voice profile. Try again in a quiet room, or record in Lenovo Vantage.";
        }, reason => reason).ConfigureAwait(false);

        try { File.Delete(wavPath); } catch { /* keep going */ }

        RaiseStateChanged();
        return error;
    }

    private static MicModeOption Option(MicMode mode, bool selectable, string? note = null)
    {
        var (title, desc) = ModeText[mode];
        return new MicModeOption(mode, title, desc, selectable, note);
    }

    private static string? PrimaryEndpoint()
    {
        var endpoints = AispeechEndpoints.Find();
        return (endpoints.FirstOrDefault(e => e.IsActive) ?? endpoints.FirstOrDefault())?.Id;
    }

    private void RaiseStateChanged()
    {
        try { StateChanged?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { _log.Error("[NoiseSuppression] StateChanged handler failed", ex); }
    }

    private async Task<T> RunAsync<T>(Func<AispeechSdk, T> action, Func<string, T> unavailable)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var sdk = EnsureSdk();
                if (sdk is null)
                    return unavailable(_loadError ?? "AISpeech is not available.");

                try
                {
                    return action(sdk);
                }
                catch (Exception ex)
                {
                    _log.Error("[NoiseSuppression] SDK call failed", ex);
                    return unavailable($"AISpeech call failed: {ex.Message}");
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private AispeechSdk? EnsureSdk()
    {
        if (_sdk is not null)
            return _sdk;

        if (!IsServiceInstalled())
        {
            _loadError = "The AISpeech audio driver and service are not installed. This laptop has no AISpeech noise suppression.";
            return null;
        }

        var path = AispeechSdk.Locate(Path.Combine(_storagePath, "sdk"));
        if (path is null)
        {
            _loadError = "AispeechSDK.dll was not found. Install Lenovo Vantage once (it ships the control library), then restart Legion Toolkit.";
            return null;
        }

        try
        {
            var sdk = AispeechSdk.Load(path);
            if (!sdk.Init())
            {
                _loadError = "Could not connect to the AISpeech service. Check that \"AISpeech Control Service\" is running.";
                return null;
            }

            _log.Trace($"[NoiseSuppression] AISpeech SDK loaded from {path}");
            _loadError = null;
            return _sdk = sdk;
        }
        catch (Exception ex)
        {
            _loadError = $"Could not load AispeechSDK.dll: {ex.Message}";
            _log.Error("[NoiseSuppression] SDK load failed", ex);
            return null;
        }
    }

    private static bool IsServiceInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\AISpeechService");
            return key is not null;
        }
        catch
        {
            return true; // Can't tell; let the SDK decide.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            _sdk?.Deinit();
            _sdk = null;
        }
        catch
        {
            // Shutting down.
        }
        finally
        {
            _lock.Release();
        }
    }
}
