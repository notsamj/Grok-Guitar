using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GrokGuitar
{
    internal sealed class Microphone : IDisposable
    {
        private const int BlockSamples = 960;
        private static readonly int HeaderSize = Marshal.SizeOf<Header>();
        private readonly Queue<Buffer> buffers = new Queue<Buffer>();
        private readonly short[] samples = new short[BlockSamples];
        private IntPtr handle;

        public static IEnumerable<(uint Id, string Name)> Inputs()
        {
            yield return (uint.MaxValue, "Default microphone");
            for (uint id = 0; id < waveInGetNumDevs(); id++)
                if (waveInGetDevCaps(id, out Capabilities caps, Marshal.SizeOf<Capabilities>()) == 0)
                    yield return (id, caps.Name);
        }

        public Microphone(uint device)
        {
            var format = new Format
            {
                Tag = 1, Channels = 1, Rate = PitchDetector.SampleRate,
                BytesPerSecond = PitchDetector.SampleRate * 2, Alignment = 2, Bits = 16
            };
            Check(waveInOpen(out handle, device, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            try
            {
                for (int i = 0; i < 8; i++)
                {
                    var buffer = new Buffer();
                    buffers.Enqueue(buffer);
                    Check(waveInPrepareHeader(handle, buffer.Pointer, HeaderSize));
                    buffer.Prepared = true;
                    Check(waveInAddBuffer(handle, buffer.Pointer, HeaderSize));
                }
                Check(waveInStart(handle));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Read(Action<short[], int> consume)
        {
            for (int i = 0; i < buffers.Count; i++)
            {
                Buffer buffer = buffers.Peek();
                Header header = Marshal.PtrToStructure<Header>(buffer.Pointer);
                if ((header.Flags & 1) == 0)
                    break;
                int count = (int)(header.Recorded / 2);
                Marshal.Copy(header.Data, samples, 0, count);
                Check(waveInAddBuffer(handle, buffer.Pointer, HeaderSize));
                buffers.Enqueue(buffers.Dequeue());
                consume(samples, count);
            }
        }

        public void Dispose()
        {
            if (handle == IntPtr.Zero)
                return;
            waveInReset(handle);
            while (buffers.Count > 0)
            {
                Buffer buffer = buffers.Dequeue();
                if (buffer.Prepared)
                    waveInUnprepareHeader(handle, buffer.Pointer, HeaderSize);
                Marshal.FreeHGlobal(buffer.Pointer);
                Marshal.FreeHGlobal(buffer.Data);
            }
            waveInClose(handle);
            handle = IntPtr.Zero;
        }

        private static void Check(int result)
        {
            if (result != 0)
                throw new InvalidOperationException($"Windows audio error {result}. Check your microphone connection and permissions.");
        }

        private sealed class Buffer
        {
            public readonly IntPtr Pointer = Marshal.AllocHGlobal(HeaderSize);
            public readonly IntPtr Data = Marshal.AllocHGlobal(BlockSamples * 2);
            public bool Prepared;

            public Buffer() => Marshal.StructureToPtr(new Header { Data = Data, Length = BlockSamples * 2 }, Pointer, false);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct Format
        {
            public ushort Tag, Channels;
            public uint Rate, BytesPerSecond;
            public ushort Alignment, Bits, ExtraSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public IntPtr Data;
            public uint Length, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Capabilities
        {
            public ushort Manufacturer, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
        }

        [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int waveInGetDevCaps(uint id, out Capabilities caps, int size);
        [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr handle, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr handle);
        [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr handle);
    }
}
