using AppBar.App.Diagnostics;
using AppBar.Core.Items;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.Media.Audio.Endpoints;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace AppBar.App.Shell;

/// <summary>
/// Runs action tiles: media keys go to whatever player Windows routes them to; mute toggles the default output device or
/// microphone (Core Audio). The state is read only on demand (bar shown, after a click), so the bar keeps 0 % CPU at rest.
/// </summary>
internal static unsafe class ActionRunner
{
    /// <summary>Runs <paramref name="action"/>; false if Windows refused (no device, audio service down).</summary>
    public static bool Run(BarAction action)
    {
        switch (action.Kind)
        {
            case BarActionKind.MediaKey:
                PInvoke.keybd_event((byte)action.VirtualKey, 0, KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY, 0);
                PInvoke.keybd_event((byte)action.VirtualKey, 0, KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY | KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP, 0);
                return true;
            case BarActionKind.ToggleSpeakerMute:
                return Toggle(EDataFlow.eRender);
            case BarActionKind.ToggleMicrophoneMute:
                return Toggle(EDataFlow.eCapture);
            default:
                return false;
        }
    }

    /// <summary>Muted (active), not muted (normal) or no such device (unavailable); media keys are always normal.</summary>
    public static BarActionState StateOf(BarAction action)
    {
        bool? muted = action.Kind switch
        {
            BarActionKind.ToggleSpeakerMute => GetMute(EDataFlow.eRender, ERole.eMultimedia),
            BarActionKind.ToggleMicrophoneMute => GetMute(EDataFlow.eCapture, ERole.eMultimedia),
            _ => false,
        };
        return muted switch
        {
            null => BarActionState.Unavailable,
            true => BarActionState.Active,
            false => BarActionState.Normal,
        };
    }

    /// <summary>
    /// Flips the mute of the default device. For the microphone the default communications device (Teams, Discord…)
    /// follows the same state when it is a different device.
    /// </summary>
    private static bool Toggle(EDataFlow flow)
    {
        bool? now = GetMute(flow, ERole.eMultimedia);
        if (now is null) return false;
        bool ok = SetMute(flow, ERole.eMultimedia, !now.Value);
        if (flow == EDataFlow.eCapture) SetMute(flow, ERole.eCommunications, !now.Value);
        return ok;
    }

    private static bool? GetMute(EDataFlow flow, ERole role)
    {
        bool? result = null;
        WithEndpoint(flow, role, v =>
        {
            BOOL muted;
            v->GetMute(&muted);
            result = muted;
        });
        return result;
    }

    private static bool SetMute(EDataFlow flow, ERole role, bool mute)
    {
        bool ok = false;
        WithEndpoint(flow, role, v =>
        {
            v->SetMute(mute, null);
            ok = true;
        });
        return ok;
    }

    private delegate void EndpointAction(IAudioEndpointVolume* volume);

    private static void WithEndpoint(EDataFlow flow, ERole role, EndpointAction act)
    {
        IMMDeviceEnumerator* enumerator = null;
        IMMDevice* device = null;
        IAudioEndpointVolume* volume = null;
        try
        {
            var clsid = typeof(MMDeviceEnumerator).GUID;
            var iid = typeof(IMMDeviceEnumerator).GUID;
            if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&enumerator).Failed) return;
            enumerator->GetDefaultAudioEndpoint(flow, role, &device); // no such device: COMException
            var volIid = typeof(IAudioEndpointVolume).GUID;
            device->Activate(&volIid, CLSCTX.CLSCTX_INPROC_SERVER, null, (void**)&volume);
            act(volume);
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            Log.Info($"dźwięk ({flow}): {e.Message}");
        }
        finally
        {
            if (volume != null) volume->Release();
            if (device != null) device->Release();
            if (enumerator != null) enumerator->Release();
        }
    }
}
