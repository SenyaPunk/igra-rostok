using System;

namespace Rostok.Core
{
    /// <summary>Device hints select a safe first quality. Unknown values are not low-end evidence.</summary>
    public static class GraphicsPolicy
    {
        public static GraphicsQualityLevel InitialQuality(string gpuName, int graphicsMemoryMb, int processorMhz)
        {
            string gpu = (gpuName ?? string.Empty).ToLowerInvariant();
            bool smallGpu = gpu.Contains("mali-g5") || gpu.Contains("mali-g6") || gpu.Contains("powervr");
            int adreno = GpuNumber(gpu, "adreno");
            smallGpu |= adreno >= 500 && adreno < 640;
            bool lowMemory = graphicsMemoryMb > 0 && graphicsMemoryMb < 2048;
            bool slowCpu = processorMhz > 0 && processorMhz < 1800;
            return smallGpu || lowMemory || slowCpu ? GraphicsQualityLevel.Economy : GraphicsQualityLevel.High;
        }

        /// <summary>Also used after ResetSettings and invalid-save recovery, before writing PlayerPrefs.</summary>
        public static bool InitializeSettings(GameSettings settings, string gpuName, int graphicsMemoryMb, int processorMhz)
        {
            if (settings.GraphicsInitialized) return false;
            settings.GraphicsQuality = InitialQuality(gpuName, graphicsMemoryMb, processorMhz);
            settings.GraphicsInitialized = true;
            // Economy is already the lowest level: never sample its intentional 30 Hz cap.
            settings.GraphicsAutoCalibrated = settings.GraphicsQuality == GraphicsQualityLevel.Economy;
            return true;
        }

        static int GpuNumber(string name, string marker)
        {
            int index = name.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0) return 0;
            index += marker.Length;
            while (index < name.Length && !char.IsDigit(name[index])) index++;
            int result = 0;
            while (index < name.Length && char.IsDigit(name[index]))
            {
                result = result * 10 + name[index++] - '0';
                if (result > 10000) return 0;
            }
            return result;
        }

        public static bool ShouldLower(double seconds, int frames) => frames > 0 && seconds / frames > 0.020;
    }

    /// <summary>Time-based menu sampling; startup and foreground transitions get a fresh warmup.</summary>
    public sealed class GraphicsFrameProbe
    {
        public const double WarmupSeconds = 2.0;
        public const double SampleSeconds = 5.0;
        double _warmup;
        public double Seconds { get; private set; }
        public int Frames { get; private set; }
        public bool Complete => Seconds >= SampleSeconds;
        public bool ShouldLower => Complete && GraphicsPolicy.ShouldLower(Seconds, Frames);

        public void Reset() { _warmup = 0; Seconds = 0; Frames = 0; }

        public void Add(double deltaSeconds)
        {
            if (Complete || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0) return;
            if (_warmup < WarmupSeconds) { _warmup += deltaSeconds; return; }
            Seconds += deltaSeconds;
            Frames++;
        }
    }
}
