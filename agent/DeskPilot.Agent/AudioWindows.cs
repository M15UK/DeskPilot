#if WINDOWS
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
#endif

namespace DeskPilot.Agent;

public static partial class AudioMixer
{
#if WINDOWS
    const int Render = 0; // eRender
    const int Multimedia = 1; // eMultimedia
    const int DeviceStateActive = 1;
    const int ClsctxAll = 23;
    const int SessionExpired = 2; // AudioSessionStateExpired
    const int StgmRead = 0;
    const ushort VtLpwstr = 31;
    const int SOk = 0;

    // Console, multimedia and communications: switching moves all three, as the sound settings in Windows do.
    static readonly int[] Roles = [0, 1, 2];
    static readonly PropertyKey FriendlyName = new() { FormatId = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };

    static AudioState? ReadWindows()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                var apps = new Dictionary<string, AppVolume>();
                ForEachApp(enumerator, (key, name, volume) =>
                {
                    volume.GetMasterVolume(out var level);
                    volume.GetMute(out var muted);
                    apps.TryAdd(key, new AppVolume(key, name, Percent(level), muted));
                });
                return new(apps.Values.Take(AudioState.MaxApps).ToList(), Outputs(enumerator));
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            // A speaker or headset is being plugged in or out right now. Ask again next time.
            return null;
        }
    }

    static string? RunWindows(AudioCommand command)
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                return command.Output is { } output ? SetOutput(enumerator, output) : SetApp(enumerator, command);
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return "Windows didn't take that change. Try again.";
        }
    }

    static string? SetApp(IMMDeviceEnumerator enumerator, AudioCommand command)
    {
        var context = Guid.Empty;
        var found = false;
        // An app can have several sounds, like a browser's tabs: they all follow.
        ForEachApp(enumerator, (key, _, volume) =>
        {
            if (key != command.App)
            {
                return;
            }
            found = true;
            if (command.Volume is { } percent)
            {
                volume.SetMasterVolume(percent / 100f, ref context);
            }
            if (command.Muted is { } muted)
            {
                volume.SetMute(muted, ref context);
            }
        });
        return found ? null : "That app isn't making sound any more.";
    }

    static string? SetOutput(IMMDeviceEnumerator enumerator, string id)
    {
        if (!Outputs(enumerator).Any(output => output.Id == id))
        {
            return "That speaker or headset isn't connected any more.";
        }
        // Windows has no public way to pick the output. This is the one its own sound settings use, and EarTrumpet,
        // SoundSwitch and AudioDeviceCmdlets use it too.
        var policy = (IPolicyConfig)new PolicyConfigClient();
        try
        {
            foreach (var role in Roles)
            {
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id, role));
            }
            return null;
        }
        finally
        {
            Marshal.ReleaseComObject(policy);
        }
    }

    static List<AudioOutput> Outputs(IMMDeviceEnumerator enumerator)
    {
        var current = CurrentOutputId(enumerator);
        enumerator.EnumAudioEndpoints(Render, DeviceStateActive, out var devices);
        try
        {
            devices.GetCount(out var count);
            var outputs = new List<AudioOutput>();
            for (uint i = 0; i < count && outputs.Count < AudioState.MaxOutputs; i++)
            {
                devices.Item(i, out var device);
                try
                {
                    device.GetId(out var id);
                    outputs.Add(new(id, Name(device) ?? id, id == current));
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            return outputs;
        }
        finally
        {
            Marshal.ReleaseComObject(devices);
        }
    }

    static string? CurrentOutputId(IMMDeviceEnumerator enumerator)
    {
        if (enumerator.GetDefaultAudioEndpoint(Render, Multimedia, out var device) != SOk)
        {
            return null; // nothing to play through
        }
        try
        {
            device.GetId(out var id);
            return id;
        }
        finally
        {
            Marshal.ReleaseComObject(device);
        }
    }

    static string? Name(IMMDevice device)
    {
        device.OpenPropertyStore(StgmRead, out var store);
        try
        {
            var key = FriendlyName;
            store.GetValue(ref key, out var value);
            try
            {
                return value.Type == VtLpwstr ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    /// <summary>Calls <paramref name="each"/> for each sound an app makes on the output that plays now.</summary>
    static void ForEachApp(IMMDeviceEnumerator enumerator, Action<string, string, ISimpleAudioVolume> each)
    {
        if (enumerator.GetDefaultAudioEndpoint(Render, Multimedia, out var device) != SOk)
        {
            return;
        }
        try
        {
            var iid = typeof(IAudioSessionManager2).GUID;
            device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out var activated);
            var manager = (IAudioSessionManager2)activated;
            try
            {
                manager.GetSessionEnumerator(out var sessions);
                try
                {
                    sessions.GetCount(out var count);
                    for (var i = 0; i < count; i++)
                    {
                        sessions.GetSession(i, out var session);
                        try
                        {
                            var control = (IAudioSessionControl2)session;
                            control.GetState(out var state);
                            if (state != SessionExpired && Describe(control) is { } app)
                            {
                                each(app.Key, app.Name, (ISimpleAudioVolume)session);
                            }
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(session);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(sessions);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(manager);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(device);
        }
    }

    static (string Key, string Name)? Describe(IAudioSessionControl2 control)
    {
        if (control.IsSystemSoundsSession() == SOk)
        {
            return ("system", "System sounds");
        }
        control.GetProcessId(out var processId);
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return (AppKey(process.ProcessName), DisplayName(process));
        }
        catch (ArgumentException)
        {
            return null; // the app just closed
        }
    }

    // "Brave Browser" reads better than "brave", but some programs, like games running as administrator, won't say.
    static string DisplayName(Process process)
    {
        try
        {
            if (process.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } description)
            {
                return description;
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
        }
        return process.ProcessName;
    }

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid FormatId;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant
    {
        public ushort Type;
        ushort reserved1;
        ushort reserved2;
        ushort reserved3;
        public IntPtr Pointer;
        IntPtr rest;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator
    {
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClient
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        void GetCount(out uint count);

        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int context, IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object activated);

        void OpenPropertyStore(int access, out IPropertyStore store);

        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);

        void GetAt(uint index, out PropertyKey key);

        void GetValue(ref PropertyKey key, out PropVariant value);
    }

    // IAudioSessionManager's two methods come first; DeskPilot doesn't call them.
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl();

        void GetSimpleAudioVolume();

        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);

        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    // IAudioSessionControl's nine methods come first, in Windows' order; DeskPilot only calls GetState of them.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int state);

        void GetDisplayName();

        void SetDisplayName();

        void GetIconPath();

        void SetIconPath();

        void GetGroupingParam();

        void SetGroupingParam();

        void RegisterAudioSessionNotification();

        void UnregisterAudioSessionNotification();

        void GetSessionIdentifier();

        void GetSessionInstanceIdentifier();

        void GetProcessId(out uint processId);

        [PreserveSig]
        int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);

        void GetMasterVolume(out float level);

        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);

        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    // Not in Windows' public headers. The first ten methods are never called here; only their places count.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void GetMixFormat();

        void GetDeviceFormat();

        void ResetDeviceFormat();

        void SetDeviceFormat();

        void GetProcessingPeriod();

        void SetProcessingPeriod();

        void GetShareMode();

        void SetShareMode();

        void GetPropertyValue();

        void SetPropertyValue();

        [PreserveSig]
        int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
    }
#else
    static AudioState? ReadWindows() => null;

    static string? RunWindows(AudioCommand command) => null;
#endif
}
