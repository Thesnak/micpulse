// HID access to the Lark A1 receiver: feature report 5, 64 bytes.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MicPulse
{
    public sealed class MicStatus
    {
        public bool[] Online = new bool[2];
        public int[] Battery = new int[2];
        public bool[] Muted = new bool[2];
        public bool NoiseOn; public int NoiseLevel;
        public bool Stereo; public int Eq;
        public int VoiceLevel;
        public bool ReverbOn; public int ReverbLevel;
        public bool LightOn, AutoOffNever, Performance;
    }

    public sealed class Receiver : IDisposable
    {
        const byte CmdMode = 1, CmdVoice = 3, CmdReverb = 5, CmdEq = 7, CmdNoise = 19, CmdMute = 22, CmdStatus = 31, CmdLight = 33, CmdAutoOff = 39, CmdSignal = 63;

        [StructLayout(LayoutKind.Sequential)] struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct Caps
        {
            public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest;
        }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps caps);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hwnd, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, int index, ref InterfaceData data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, int size, out int required, IntPtr devInfo);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint create, uint flags, IntPtr template);

        readonly SafeFileHandle handle;
        readonly object gate = new object();
        Receiver(SafeFileHandle h) { handle = h; }
        public void Dispose() { handle.Dispose(); }

        public static Receiver Open()
        {
            Guid guid; HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
            try
            {
                var data = new InterfaceData(); data.Size = Marshal.SizeOf(typeof(InterfaceData));
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
                {
                    int need;
                    SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    IntPtr detail = Marshal.AllocHGlobal(need);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref data, detail, need, out need, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (path.ToLowerInvariant().IndexOf("vid_3547&pid_0407") < 0) continue;
                        SafeFileHandle h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h.IsInvalid) continue;
                        IntPtr pp; Caps caps = new Caps();
                        if (HidD_GetPreparsedData(h, out pp)) { HidP_GetCaps(pp, out caps); HidD_FreePreparsedData(pp); }
                        if (caps.UsagePage == 0xFF12) return new Receiver(h);
                        h.Dispose();
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
                return null;
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        byte[] Exchange(byte cmd, params byte[] payload)
        {
            lock (gate)
            {
                var req = new byte[64];
                req[0] = 5; req[1] = 3; req[2] = 0xAA; req[3] = 0xDD; req[4] = cmd;
                req[6] = (byte)payload.Length;
                payload.CopyTo(req, 7);
                req[7 + payload.Length] = 0xEF;
                if (!HidD_SetFeature(handle, req, req.Length)) return null;
                Thread.Sleep(50);
                var res = new byte[64]; res[0] = 5;
                if (!HidD_GetFeature(handle, res, res.Length)) return null;
                int len = (res[5] << 8) | res[6];
                if (res[1] != 3 || res[2] != 0xBB || res[3] != 0xDD || res[4] != cmd || len > 56) return null;
                var body = new byte[len]; Array.Copy(res, 7, body, 0, len);
                return body;
            }
        }

        public MicStatus GetStatus()
        {
            byte[] d = Exchange(CmdStatus);
            if (d == null || d.Length < 17) return null;
            var s = new MicStatus();
            for (int i = 0; i < 2; i++) { s.Online[i] = d[i] == 1; s.Battery[i] = Math.Min((int)d[2 + i], 100); s.Muted[i] = d[4 + i] == 1; }
            s.NoiseOn = d[6] == 1; s.NoiseLevel = d[7]; s.Stereo = d[9] == 1; s.Eq = d[12];
            s.VoiceLevel = d[8]; s.AutoOffNever = d[10] == 1; s.LightOn = d[11] == 0;
            s.ReverbOn = d[13] == 1; s.ReverbLevel = d[14]; s.Performance = d[16] == 1;
            return s;
        }

        bool Ack(byte cmd, params byte[] payload) { byte[] r = Exchange(cmd, payload); return r != null && r.Length > 0 && r[0] == 0; }
        public bool SetNoise(bool on, int level) { return Ack(CmdNoise, (byte)(on ? 1 : 0), (byte)level); }
        public bool SetMute(int tx, bool mute) { return Ack(CmdMute, (byte)tx, (byte)(mute ? 1 : 0)); }
        public bool SetStereo(bool stereo) { return Ack(CmdMode, (byte)(stereo ? 1 : 0)); }
        // Firmware of the receiver (0) or a mic (1, 2), as "1.0.3.5"; null if unavailable.
        public string GetFirmware(int which)
        {
            byte[] d = Exchange(13, (byte)which);
            if (d == null || d.Length < 2) return null;
            var parts = new string[d.Length - 1];
            for (int i = 1; i < d.Length; i++) parts[i - 1] = d[i].ToString();
            return string.Join(".", parts);
        }

        public string GetSerial()
        {
            byte[] d = Exchange(18, 0);
            if (d == null || d.Length < 2) return null;
            string s = System.Text.Encoding.ASCII.GetString(d, 1, d.Length - 1).Trim('\0', ' ');
            return s.Length == 0 ? null : s;
        }

        public bool SetEq(int preset) { return Ack(CmdEq, (byte)preset); }
        public bool SetVoiceLevel(int level) { return Ack(CmdVoice, (byte)level); }
        public bool SetReverb(bool on, int level) { return Ack(CmdReverb, (byte)(on ? 1 : 0), (byte)level); }
        public bool SetLight(bool on) { return Ack(CmdLight, (byte)(on ? 0 : 1)); }      // the device value is inverted
        public bool SetAutoOff(bool never) { return Ack(CmdAutoOff, (byte)(never ? 1 : 0)); }
        public bool SetPerformance(bool performance) { return Ack(CmdSignal, (byte)(performance ? 1 : 0)); }
    }
}
