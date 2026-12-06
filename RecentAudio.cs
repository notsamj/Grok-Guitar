using System;
using System.IO;
using System.Text;

namespace GrokGuitar
{
    internal sealed class RecentAudio
    {
        public const int Seconds = 5;
        private readonly short[] ring = new short[PitchDetector.SampleRate * Seconds];
        private int next;
        public int Count { get; private set; }

        public void Clear()
        {
            Count = 0;
            next = 0;
        }

        public void Append(short[] samples, int count)
        {
            int first = Math.Min(count, ring.Length - next);
            Array.Copy(samples, 0, ring, next, first);
            Array.Copy(samples, first, ring, 0, count - first);
            next = (next + count) % ring.Length;
            Count = Math.Min(Count + count, ring.Length);
        }

        public MemoryStream CreateWave()
        {
            var stream = new MemoryStream(44 + Count * 2);
            using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + Count * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(PitchDetector.SampleRate);
            writer.Write(PitchDetector.SampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(Count * 2);
            int oldest = (next + ring.Length - Count) % ring.Length;
            for (int i = 0; i < Count; i++)
                writer.Write(ring[(oldest + i) % ring.Length]);
            stream.Position = 0;
            return stream;
        }
    }
}
