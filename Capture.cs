using System;
using System.Runtime.InteropServices;

// Only inspect session status for the requested process. Never open the audio stream.
internal static class Capture
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Enumerator {}
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Devices {
        void EnumAudioEndpoints(int flow, uint state, out Collection devices);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Collection {
        void GetCount(out uint count);
        void Item(uint index, out Device device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        void GetSessionEnumerator(out Sessions list);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Sessions {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Session {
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
        void GetProcessId(out int pid);
    }
    static void Release(object obj) { if (obj != null) Marshal.ReleaseComObject(obj); }
    internal static bool Active(int target)
    {
        Devices devices = null;
        Collection list = null;
        try {
            devices = (Devices)new Enumerator();
            devices.EnumAudioEndpoints(1, 1, out list);
            uint count;
            list.GetCount(out count);
            for (uint i = 0; i < count; ++i) {
                Device input = null;
                object manager = null;
                Sessions sessions = null;
                try {
                    list.Item(i, out input);
                    Guid id = typeof(Manager).GUID;
                    input.Activate(ref id, 23, IntPtr.Zero, out manager);
                    ((Manager)manager).GetSessionEnumerator(out sessions);
                    int n;
                    sessions.GetCount(out n);
                    for (int j = 0; j < n; j++) {
                        object item = null;
                        try {
                            sessions.GetSession(j, out item);
                            int pid, state;
                            ((Session)item).GetProcessId(out pid);
                            if (pid != target) continue;
                            ((Session)item).GetState(out state);
                            if (state == 1) return true;
                        } finally { Release(item); }
                    }
                } catch (COMException) { }
                finally { Release(sessions); Release(manager); Release(input); }
            }
        } catch (COMException) { }
        catch (InvalidCastException) { }
        finally { Release(list); Release(devices); }
        return false;
    }
}
