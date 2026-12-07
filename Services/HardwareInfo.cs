using System.Runtime.InteropServices;

namespace MyLauncher.Services;

/// <summary>Сведения об оборудовании компьютера.</summary>
public static class HardwareInfo
{
    private const int FallbackRamGb = 8;

    private static readonly Lazy<int> TotalRam = new(DetectTotalRamGb);

    /// <summary>Общий объём физической памяти в гигабайтах (округлённый).</summary>
    public static int TotalRamGb => TotalRam.Value;

    private static int DetectTotalRamGb()
    {
        try
        {
            var status = new MemoryStatusEx
            {
                Length = (uint)Marshal.SizeOf<MemoryStatusEx>(),
            };

            if (GlobalMemoryStatusEx(ref status))
            {
                var gigabytes = status.TotalPhys / (1024d * 1024d * 1024d);
                return Math.Max(1, (int)Math.Round(gigabytes));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Не критично: используем безопасное значение по умолчанию.
        }

        return FallbackRamGb;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
