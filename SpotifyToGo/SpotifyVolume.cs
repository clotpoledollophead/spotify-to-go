using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SpotifyToGo;

internal sealed record VolumeState(bool Available, double Level, bool Muted, string Message)
{
    internal static VolumeState Missing(string message = "Play a song in Spotify to make its volume available.") => new(false, 0, false, message);
    internal string Label => Muted ? "Muted" : $"{Math.Round(Level * 100):0}%";
}
internal sealed record VolumeChange(double? Level = null, double Delta = 0, bool? Muted = null);
internal sealed record VolumeActions(Action<double> SetLevel, Action<bool> SetMuted);

internal static class SpotifyVolume
{
    private static readonly object Gate = new();
    private static Task<VolumeState>? operation;
    internal static bool IsSpotifyProcess(string name) => name.Equals("Spotify", StringComparison.OrdinalIgnoreCase);
    internal static double TargetLevel(double current, VolumeChange change) => Math.Clamp(change.Level ?? current + change.Delta, 0, 1);

    internal static async Task<VolumeState> QueryAsync(VolumeChange? change = null)
    {
        Task<VolumeState> task;
        lock (Gate)
        {
            // A stalled audio driver can occupy only one worker, independently
            // of Spotify's media-session reads. Reopen endpoints on every call.
            if (operation is { IsCompleted: false }) return VolumeState.Missing("Spotify volume is busy. Try again.");
            task = operation = Task.Run(() => Query(change));
        }
        try { return await task.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (TimeoutException) { return VolumeState.Missing("Windows audio isn't responding. Try again."); }
        catch (Exception error) when (error is COMException or InvalidOperationException or InvalidComObjectException or System.ComponentModel.Win32Exception)
        { return VolumeState.Missing("Spotify volume is unavailable. Check your audio output."); }
    }

    private static VolumeState Query(VolumeChange? change)
    {
        if (change != null && (change.Level.HasValue && !double.IsFinite(change.Level.Value) || !double.IsFinite(change.Delta)))
            return VolumeState.Missing("Invalid volume request.");
        object? enumeratorObject = null;
        IDeviceCollection? devices = null;
        VolumeState? result = null;
        var resultActive = false;
        try
        {
            enumeratorObject = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!);
            var enumerator = (IDeviceEnumerator)enumeratorObject!;
            Check(enumerator.EnumAudioEndpoints(0, 1, out devices)); // Active render endpoints only.
            Check(devices.GetCount(out var deviceCount));
            for (uint d = 0; d < deviceCount; d++)
            {
                IDevice? device = null;
                object? managerObject = null;
                ISessionEnumerator? sessions = null;
                try
                {
                    Check(devices.Item(d, out device));
                    var iid = typeof(ISessionManager).GUID;
                    Check(device.Activate(ref iid, 23, IntPtr.Zero, out managerObject));
                    Check(((ISessionManager)managerObject).GetSessionEnumerator(out sessions));
                    Check(sessions.GetCount(out var count));
                    for (var i = 0; i < count; i++)
                    {
                        object? sessionObject = null;
                        try
                        {
                            Check(sessions.GetSession(i, out sessionObject));
                            var session = (ISessionControl)sessionObject;
                            Check(session.GetState(out var state));
                            if (state == 2) continue; // Expired.
                            Check(session.GetProcessId(out var pid));
                            if (pid == 0 || pid > int.MaxValue) continue;
                            using var process = Process.GetProcessById((int)pid);
                            if (!IsSpotifyProcess(process.ProcessName)) continue;
                            var volume = (ISimpleVolume)sessionObject;
                            Check(volume.GetMasterVolume(out var level));
                            Check(volume.GetMute(out var muted));
                            if (change != null)
                            {
                                var context = Guid.Empty;
                                if (change.Level.HasValue || change.Delta != 0)
                                {
                                    level = (float)TargetLevel(level, change);
                                    Check(volume.SetMasterVolume(level, ref context));
                                    if (level > 0 && (change.Level.HasValue || change.Delta > 0) && !change.Muted.HasValue)
                                        Check(volume.SetMute(false, ref context));
                                }
                                if (change.Muted.HasValue) Check(volume.SetMute(change.Muted.Value, ref context));
                                Check(volume.GetMasterVolume(out level));
                                Check(volume.GetMute(out muted));
                            }
                            if (result == null || state == 1 && !resultActive)
                            {
                                result = new(true, level, muted, "Spotify volume in Windows volume mixer");
                                resultActive = state == 1;
                            }
                        }
                        catch (Exception error) when (error is COMException or InvalidCastException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
                        finally { Release(sessionObject); }
                    }
                }
                catch (COMException) { } // An endpoint may disappear while enumerating.
                finally { Release(sessions); Release(managerObject); Release(device); }
            }
            return result ?? VolumeState.Missing();
        }
        catch (Exception error) when (error is COMException or InvalidCastException or InvalidOperationException)
        { return VolumeState.Missing("Spotify volume is unavailable. Check your audio output."); }
        finally { Release(devices); Release(enumeratorObject); }
    }
    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    private static void Release(object? value) { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }

    // ABI order and IDs from Microsoft's mmdeviceapi.h, audiopolicy.h, Audioclient.h.
    // Interfaces end after the last method used; all preceding slots are retained.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    { [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IDeviceCollection devices); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    { [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionManager
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr session, uint flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr session, uint flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out ISessionEnumerator sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid value);
        [PreserveSig] int SetGroupingParam(ref Guid value, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleVolume
    {
        [PreserveSig] int SetMasterVolume(float volume, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float volume);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
