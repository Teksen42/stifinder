using System.Runtime.InteropServices;

namespace Stifinder.Core.Indexing;

internal static partial class PowerStatus
{
    private const byte OnBattery = 0;
    private const byte LowPercent = 20;

    /// <summary>True when the computer runs on its battery and less than a fifth is left.</summary>
    public static bool IsBatteryLow() =>
        GetSystemPowerStatus(out var status) && status.Line == OnBattery && status.Percent < LowPercent; // 255 means there is no battery

    [StructLayout(LayoutKind.Sequential)]
    private struct Status
    {
        public byte Line;
        public byte Flag;
        public byte Percent;
        public byte Saver;
        public uint LifeTime;
        public uint FullLifeTime;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out Status status);
}
