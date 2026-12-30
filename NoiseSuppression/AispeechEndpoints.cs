using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace LenovoLegionToolkit.Plugin.NoiseSuppression;

internal sealed record CaptureEndpoint(string Id, string Name, bool IsActive);

/// <summary>
/// Finds the capture endpoints (microphones) that have the AISpeech audio effect attached, by
/// reading the Windows audio endpoint registry. Read-only.
/// </summary>
internal static class AispeechEndpoints
{
    private const string CaptureKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";
    private const string NameProperty = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string DeviceDescProperty = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
    private const uint DEVICE_STATE_ACTIVE = 0x1;

    public static IReadOnlyList<CaptureEndpoint> Find()
    {
        var result = new List<CaptureEndpoint>();

        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var capture = hklm.OpenSubKey(CaptureKey);
            if (capture is null)
                return result;

            foreach (var guid in capture.GetSubKeyNames())
            {
                using var endpoint = capture.OpenSubKey(guid);
                using var fx = endpoint?.OpenSubKey("FxProperties");
                if (endpoint is null || fx is null)
                    continue;

                var hasAispeech = fx.GetValueNames()
                    .Select(n => fx.GetValue(n))
                    .OfType<string>()
                    .Any(v => v.Contains("AISPEECHAPO", StringComparison.OrdinalIgnoreCase));
                if (!hasAispeech)
                    continue;

                var state = Convert.ToUInt32(endpoint.GetValue("DeviceState") ?? 0u);
                using var props = endpoint.OpenSubKey("Properties");
                var name = props?.GetValue(NameProperty) as string ?? "Microphone";
                var desc = props?.GetValue(DeviceDescProperty) as string;
                var display = string.IsNullOrEmpty(desc) ? name : $"{name} ({desc})";

                result.Add(new CaptureEndpoint($"{{0.0.1.00000000}}.{guid}", display, (state & 0x0FFFFFFF) == DEVICE_STATE_ACTIVE));
            }
        }
        catch
        {
            // No access or unexpected layout: report nothing, the SDK can still use the default device.
        }

        // Active endpoints first, built-in array before jack inputs.
        return result
            .OrderByDescending(e => e.IsActive)
            .ThenByDescending(e => e.Name.Contains("Array", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
