using System.Runtime.InteropServices;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace NinjaRgb;

/// <summary>
/// Safe, read/lighting-only HID driver for the Zebronics Zeb-Max Ninja 61
/// (SinoWealth VID 0x258A, PID 0x0049, USB wired mode).
/// Only touches Report ID 0x0A (lighting mode/brightness) and Report ID 0x0B (planar per-key RGB).
/// Never writes to command (0x05), keymap (0x09), or macro (0x0C) reports.
/// </summary>
public sealed class NinjaKeyboardHid : IDisposable
{
    public const ushort VendorId = 0x258A;
    public const ushort ProductId = 0x0049;

    public const byte ReportIdConfig = 0x0A;
    public const int ConfigReportLength = 42;

    public const byte ReportIdRgb = 0x0B;
    public const int RgbReportLength = 379; // 1 byte ID + 126*3 planar RGB
    public const int LedSlotCount = 126;

    // Verified write values for buf[1] in Report ID 0x0A
    public const byte ModeCustomPerKey = 0x13;
    public const byte ModeStatic = 0x0F;
    public const byte ModeBreathing = 0x10;
    public const byte ModeRainbow = 0x01;
    public const byte ModeMulticolorPerKey = 0x16;

    private string? _configPath;
    private string? _rgbPath;
    private readonly object _ioLock = new();

    public bool IsConnected => _configPath is not null && _rgbPath is not null;

    public bool Connect()
    {
        lock (_ioLock)
        {
            _configPath = null;
            _rgbPath = null;

            HidD_GetHidGuid(out Guid hidGuid);
            IntPtr info = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
            if (info == IntPtr.Zero || info == new IntPtr(-1))
                return false;

            try
            {
                var ifData = new SP_DEVICE_INTERFACE_DATA();
                ifData.cbSize = (uint)Marshal.SizeOf(ifData);
                uint index = 0;

                while (SetupDiEnumDeviceInterfaces(info, IntPtr.Zero, ref hidGuid, index++, ref ifData))
                {
                    SetupDiGetDeviceInterfaceDetail(info, ref ifData, IntPtr.Zero, 0, out uint required, IntPtr.Zero);
                    if (required == 0)
                        continue;

                    IntPtr detailBuf = Marshal.AllocHGlobal((int)required);
                    try
                    {
                        Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(info, ref ifData, detailBuf, required, out _, IntPtr.Zero))
                            continue;

                        string path = Marshal.PtrToStringUni(detailBuf + 4) ?? string.Empty;
                        if (!path.Contains($"vid_{VendorId:x4}&pid_{ProductId:x4}", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (!path.Contains("mi_01", StringComparison.OrdinalIgnoreCase))
                            continue;

                        using SafeFileHandle handle = CreateFile(path, GenericRead | GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                        if (handle.IsInvalid)
                            continue;

                        if (!HidD_GetPreparsedData(handle, out IntPtr ppd))
                            continue;

                        try
                        {
                            HidP_GetCaps(ppd, out HIDP_CAPS caps);
                            if (caps.UsagePage != 0xFF00)
                                continue;

                            if (caps.FeatureReportByteLength == ConfigReportLength)
                                _configPath = path;
                            else if (caps.FeatureReportByteLength == RgbReportLength)
                                _rgbPath = path;
                        }
                        finally
                        {
                            HidD_FreePreparsedData(ppd);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(info);
            }

            return IsConnected;
        }
    }

    public int ReadBrightness(int fallback = 5)
    {
        lock (_ioLock)
        {
            if (_configPath is null)
                return fallback;

            using SafeFileHandle handle = OpenHandle(_configPath);
            if (handle.IsInvalid)
                return fallback;

            byte[] buf = new byte[ConfigReportLength];
            buf[0] = ReportIdConfig;
            if (!HidD_GetFeature(handle, buf, buf.Length))
                return fallback;

            return Math.Clamp((int)buf[4], 0, 5);
        }
    }

    public bool SetMode(byte writeMode, int brightness, int speed = 1, byte subMode = 0x00)
    {
        lock (_ioLock)
        {
            if (_configPath is null)
                return false;

            using SafeFileHandle handle = OpenHandle(_configPath);
            if (handle.IsInvalid)
                return false;

            byte[] buf = new byte[ConfigReportLength];
            buf[0] = ReportIdConfig;
            HidD_GetFeature(handle, buf, buf.Length); // Preserve remaining firmware fields (bytes 5..41)

            buf[0] = ReportIdConfig;
            buf[1] = writeMode;
            buf[2] = subMode;
            buf[3] = (byte)Math.Clamp(speed, 0, 4);
            buf[4] = (byte)Math.Clamp(brightness, 0, 5);

            return HidD_SetFeature(handle, buf, buf.Length);
        }
    }

    public bool ApplyCustomFrame(IReadOnlyList<KeyDefinition> keys, IReadOnlyDictionary<string, Color> keyColors, int brightness, bool ensureCustomMode)
    {
        lock (_ioLock)
        {
            if (_configPath is null || _rgbPath is null)
                return false;

            if (ensureCustomMode)
            {
                if (!SetMode(ModeCustomPerKey, brightness, speed: 1, subMode: 0x00))
                    return false;
            }

            byte[] frame = new byte[RgbReportLength];
            frame[0] = ReportIdRgb;

            // Verified planar RGB layout with +1 hardware slot offset:
            //   R plane: [1 .. 126]
            //   G plane: [127 .. 252]
            //   B plane: [253 .. 378]
            foreach (KeyDefinition key in keys)
            {
                Color color = keyColors.TryGetValue(key.Id, out Color c) ? c : Colors.Black;
                foreach (int slot in key.LedSlots)
                {
                    if (slot < 0 || slot >= LedSlotCount)
                        continue;

                    frame[1 + slot] = color.R;
                    frame[1 + LedSlotCount + slot] = color.G;
                    frame[1 + LedSlotCount * 2 + slot] = color.B;
                }
            }

            using SafeFileHandle rgbHandle = OpenHandle(_rgbPath);
            if (rgbHandle.IsInvalid)
                return false;

            return HidD_SetFeature(rgbHandle, frame, frame.Length);
        }
    }

    private static SafeFileHandle OpenHandle(string path) =>
        CreateFile(path, GenericRead | GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

    public void Dispose()
    {
        _configPath = null;
        _rgbPath = null;
    }

    #region Win32 P/Invoke

    private const uint DigcfPresent = 0x02;
    private const uint DigcfDeviceInterface = 0x10;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x01;
    private const uint FileShareWrite = 0x02;
    private const uint OpenExisting = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [DllImport("hid.dll", SetLastError = true)]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    #endregion
}
