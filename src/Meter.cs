// Live input level from the receiver's microphone (winmm, polled).
using System;
using System.Runtime.InteropServices;

namespace MicPulse
{
    public sealed class Meter : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Format { public ushort Tag, Channels; public int Rate, BytesPerSec; public ushort Align, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct InCaps
        {
            public ushort Mid, Pid; public int Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public int Formats; public ushort Channels, Reserved;
        }
        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCaps(IntPtr id, out InCaps caps, int size);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int id, ref Format f, IntPtr cb, IntPtr inst, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        const int Samples = 2400, Count = 4;
        static readonly int HeaderSize = Marshal.SizeOf(typeof(Header));
        IntPtr handle;
        readonly IntPtr[] headers = new IntPtr[Count];
        int next;

        public bool IsOpen { get { return handle != IntPtr.Zero; } }

        public void Open()
        {
            if (IsOpen) return;
            int id = -1;
            for (int i = 0; i < waveInGetNumDevs(); i++)
            {
                InCaps c;
                if (waveInGetDevCaps((IntPtr)i, out c, Marshal.SizeOf(typeof(InCaps))) == 0 && c.Name.Contains("Wireless Microphone")) { id = i; break; }
            }
            if (id < 0) return;
            var f = new Format { Tag = 1, Channels = 1, Rate = 48000, BytesPerSec = 96000, Align = 2, Bits = 16 };
            if (waveInOpen(out handle, id, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { handle = IntPtr.Zero; return; }
            for (int i = 0; i < Count; i++)
            {
                headers[i] = Marshal.AllocHGlobal(HeaderSize);
                var h = new Header { Data = Marshal.AllocHGlobal(Samples * 2), Length = Samples * 2 };
                Marshal.StructureToPtr(h, headers[i], false);
                waveInPrepareHeader(handle, headers[i], HeaderSize);
                waveInAddBuffer(handle, headers[i], HeaderSize);
            }
            next = 0;
            waveInStart(handle);
        }

        // Peak in dBFS of the buffers finished since the last call; null if none.
        public double? Read()
        {
            if (!IsOpen) return null;
            double? result = null;
            for (int n = 0; n < Count; n++)
            {
                var h = (Header)Marshal.PtrToStructure(headers[next], typeof(Header));
                if ((h.Flags & 1) == 0) break;
                int peak = 1;
                for (int i = 0; i < h.Recorded / 2; i++) peak = Math.Max(peak, Math.Abs((int)Marshal.ReadInt16(h.Data, i * 2)));
                double db = 20 * Math.Log10(peak / 32768.0);
                result = result.HasValue ? Math.Max(result.Value, db) : db;
                waveInAddBuffer(handle, headers[next], HeaderSize);
                next = (next + 1) % Count;
            }
            return result;
        }

        public void Dispose()
        {
            if (!IsOpen) return;
            waveInReset(handle);
            for (int i = 0; i < Count; i++)
            {
                var h = (Header)Marshal.PtrToStructure(headers[i], typeof(Header));
                waveInUnprepareHeader(handle, headers[i], HeaderSize);
                Marshal.FreeHGlobal(h.Data); Marshal.FreeHGlobal(headers[i]);
            }
            waveInClose(handle);
            handle = IntPtr.Zero;
        }
    }
}
