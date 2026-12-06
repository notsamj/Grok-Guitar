using System;

namespace GrokGuitar
{
    internal sealed class PitchDetector
    {
        public const int SampleRate = 48000;
        private const int Decimation = 4;
        private const int Rate = SampleRate / Decimation;
        private const int MinimumLag = Rate / 500;
        private const int MaximumLag = Rate / 55;
        private const int ComparisonLength = 768;
        public const int FrameSize = (ComparisonLength + MaximumLag) * Decimation;

        private readonly double[] signal = new double[FrameSize / Decimation];
        private readonly double[] difference = new double[MaximumLag + 1];

        public double? Detect(short[] frame)
        {
            double mean = 0;
            for (int i = 0; i < signal.Length; i++)
            {
                int offset = i * Decimation;
                signal[i] = (frame[offset] + frame[offset + 1] + frame[offset + 2] + frame[offset + 3]) / 4.0;
                mean += signal[i];
            }
            mean /= signal.Length;
            double energy = 0;
            foreach (double sample in signal)
                energy += (sample - mean) * (sample - mean);
            if (energy / signal.Length < 45 * 45)
                return null;

            // YIN cumulative mean normalized difference.
            double cumulative = 0;
            difference[0] = 1;
            for (int lag = 1; lag <= MaximumLag; lag++)
            {
                double sum = 0;
                for (int i = 0; i < ComparisonLength; i++)
                {
                    double delta = signal[i] - signal[i + lag];
                    sum += delta * delta;
                }
                cumulative += sum;
                difference[lag] = cumulative > 0 ? sum * lag / cumulative : 1;
            }

            for (int lag = MinimumLag; lag < MaximumLag; lag++)
            {
                if (difference[lag] >= 0.14)
                    continue;
                while (lag < MaximumLag && difference[lag + 1] < difference[lag])
                    lag++;
                if (lag == MaximumLag)
                    return null;
                double left = difference[lag - 1];
                double center = difference[lag];
                double right = difference[lag + 1];
                double curvature = left - 2 * center + right;
                double correction = curvature > 0 ? (left - right) / (2 * curvature) : 0;
                return Rate / (lag + correction);
            }
            return null;
        }
    }
}
