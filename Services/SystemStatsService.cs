using System.Runtime.InteropServices;

namespace FileNest.Services;

/// <summary>Online = internet works. NoInternet = on a network, but no internet. Offline = no network.</summary>
public enum InternetState { Unknown, Online, NoInternet, Offline }

/// <summary>Reads live CPU, memory and internet status straight from Windows (no extra packages needed).</summary>
public sealed class SystemStatsService
{
    private ulong _prevIdle, _prevKernel, _prevUser;
    private bool _hasPrev;

    /// <summary>CPU use in percent since the previous call (0 on the first call).</summary>
    public int ReadCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        ulong i = ToUlong(idle), k = ToUlong(kernel), u = ToUlong(user);

        var result = 0;
        if (_hasPrev)
        {
            // "kernel" time already includes idle time, so busy = kernel + user - idle.
            var total = (k - _prevKernel) + (u - _prevUser);
            var idleDelta = i - _prevIdle;
            if (total > 0) result = (int)Math.Round(100.0 * (total - idleDelta) / total);
        }
        (_prevIdle, _prevKernel, _prevUser, _hasPrev) = (i, k, u, true);
        return Math.Clamp(result, 0, 100);
    }

    /// <summary>Memory use in percent, plus used / total in GB.</summary>
    public (int Percent, double UsedGb, double TotalGb) ReadMemory()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref status)) return (0, 0, 0);

        const double gb = 1024.0 * 1024 * 1024;
        var total = status.ullTotalPhys / gb;
        var used = (status.ullTotalPhys - status.ullAvailPhys) / gb;
        return ((int)status.dwMemoryLoad, used, total);
    }

    private static readonly Guid NetworkListManagerId = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
    private dynamic? _networks;

    /// <summary>
    /// Asks Windows (the same check behind its own network icon) whether the PC can reach the internet.
    /// FileNest sends nothing over the network itself.
    /// </summary>
    public InternetState ReadInternet()
    {
        try
        {
            _networks ??= Activator.CreateInstance(Type.GetTypeFromCLSID(NetworkListManagerId)!)!;
            if ((bool)_networks.IsConnectedToInternet) return InternetState.Online;
            return (bool)_networks.IsConnected ? InternetState.NoInternet : InternetState.Offline;
        }
        catch { return InternetState.Unknown; }
    }

    private static ulong ToUlong(FILETIME t) => ((ulong)t.High << 32) | t.Low;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public uint Low; public uint High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
}
