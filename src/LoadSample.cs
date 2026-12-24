using LibreHardwareMonitor.Hardware;

namespace ResetExplode;

/// <summary>Uso e temperaturas da CPU, GPU e memórias mostrados no overlay.</summary>
public sealed record LoadSample(
    float? GpuLoad, float? CpuTotal, float? CpuMaxCore, double? VramPct, float? RamPct, float? GpuTemp, float? CpuTemp)
{
    /// <summary>Lê os sensores atuais (LibreHardwareMonitor + NVML) da GPU principal e da CPU.</summary>
    public static LoadSample Read(SensorMonitor m, GpuInfo? gpu)
    {
        var rows = m.Rows;
        float? gpuLoad = null, gpuTemp = null;
        double? vramPct = null;
        if (gpu != null)
        {
            gpuLoad = rows.FirstOrDefault(r => r.Hardware == gpu.Name && r.Type == SensorType.Load && r.Name == "GPU Core")?.RawValue;
            var temps = rows.Where(r => r.Hardware == gpu.Name && r.Type == SensorType.Temperature).ToList();
            gpuTemp = (temps.FirstOrDefault(r => r.Name == "GPU Core") ?? temps.FirstOrDefault())?.RawValue;

            if (gpu.NvmlHandle != IntPtr.Zero && Nvml.MemoryInfo(gpu.NvmlHandle) is Nvml.Memory mem && mem.Total > 0)
                vramPct = 100.0 * mem.Used / mem.Total;
            else
            {
                var used = rows.FirstOrDefault(r => r.Hardware == gpu.Name && r.Name == "GPU Memory Used")?.RawValue;
                var total = rows.FirstOrDefault(r => r.Hardware == gpu.Name && r.Name == "GPU Memory Total")?.RawValue;
                if (used != null && total > 0) vramPct = 100.0 * used.Value / total.Value;
            }
        }

        var cores = rows.Where(r => r.HardwareType == HardwareType.Cpu && r.Type == SensorType.Load &&
                                    r.Name.StartsWith("CPU Core #") && !r.Name.Contains("Thread") && r.RawValue != null).ToList();
        var busiest = cores.OrderByDescending(r => r.RawValue).FirstOrDefault();
        float? ram = rows.FirstOrDefault(r => r.HardwareType == HardwareType.Memory && r.Type == SensorType.Load && r.Name == "Memory")?.RawValue;

        return new LoadSample(gpuLoad, m.CpuLoad, busiest?.RawValue, vramPct, ram, gpuTemp, m.CpuTemperature);
    }
}
