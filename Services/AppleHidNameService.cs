using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using BlueNamer.Models;

namespace BlueNamer.Services
{
    public sealed class AppleHidProbeResult
    {
        public AppleHidProbeResult(string devicePath, byte reportId, int reportLength, string? currentName)
        {
            DevicePath = devicePath;
            ReportId = reportId;
            ReportLength = reportLength;
            CurrentName = currentName;
        }

        public string DevicePath { get; }
        public byte ReportId { get; }
        public int ReportLength { get; }
        public string? CurrentName { get; }
    }

    /// <summary>
    /// Reads and writes the onboard device name on Apple Bluetooth HID peripherals
    /// (e.g., Magic Keyboard / Magic Mouse / Magic Trackpad) via the vendor-defined
    /// HID Feature Report (UsagePage 0xFF02, Usage 0x0055, ReportID 0x55).
    /// </summary>
    public static class AppleHidNameService
    {
        private const ushort AppleVendorUsagePage = 0xFF02;
        private const ushort DeviceNameUsage = 0x0055;
        private const byte DeviceNameReportId = 0x55;
        private const uint DigCfPresent = 0x02;
        private const uint DigCfDeviceInterface = 0x10;
        private const uint FileShareReadWrite = 0x03;
        private const uint OpenExisting = 3;
        private const int HidPFeature = 2;
        private const int CrSuccess = 0;

        public static AppleHidProbeResult? ProbeDevice(ulong bluetoothAddress)
        {
            if (bluetoothAddress == 0)
            {
                return null;
            }

            string macHex = bluetoothAddress.ToString("X12");
            HidD_GetHidGuid(out Guid hidGuid);

            IntPtr deviceInfoSet = SetupDiGetClassDevs(
                ref hidGuid,
                null,
                IntPtr.Zero,
                DigCfPresent | DigCfDeviceInterface);

            if (deviceInfoSet == IntPtr.Zero || deviceInfoSet == new IntPtr(-1))
            {
                return null;
            }

            try
            {
                var interfaceData = new SP_DEVICE_INTERFACE_DATA
                {
                    cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>()
                };

                var devInfoData = new SP_DEVINFO_DATA
                {
                    cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>()
                };

                for (uint index = 0; SetupDiEnumDeviceInterfaces(deviceInfoSet, IntPtr.Zero, ref hidGuid, index, ref interfaceData); index++)
                {
                    string? devicePath = GetDeviceInterfaceDetailPath(deviceInfoSet, ref interfaceData, ref devInfoData);
                    if (string.IsNullOrEmpty(devicePath))
                    {
                        continue;
                    }

                    // Restrict to Bluetooth HID Apple devices matching this exact Bluetooth address.
                    if (devicePath == null || devicePath.IndexOf("00001124-0000-1000-8000-00805f9b34fb", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    if (!MatchesBluetoothAddress(devInfoData.DevInst, macHex))
                    {
                        continue;
                    }

                    using var handle = CreateFile(
                        devicePath,
                        0,
                        FileShareReadWrite,
                        IntPtr.Zero,
                        OpenExisting,
                        0,
                        IntPtr.Zero);

                    if (handle.IsInvalid)
                    {
                        continue;
                    }

                    if (!TryFindNameFeatureReport(handle.DangerousGetHandle(), out byte reportId, out int reportLength))
                    {
                        continue;
                    }

                    string? currentName = TryReadFeatureName(handle.DangerousGetHandle(), reportId, reportLength);
                    return new AppleHidProbeResult(devicePath, reportId, reportLength, currentName);
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }

            return null;
        }

        public static async Task<RenameResult> WriteDeviceNameAsync(BluetoothDevice device, string newName)
        {
            if (string.IsNullOrEmpty(device.HidPath) || device.HidReportLength <= 1)
            {
                return RenameResult.Fail("HID device name interface is unavailable.");
            }

            int maxPayloadBytes = device.HidReportLength - 1;
            byte[] nameBytes = Encoding.UTF8.GetBytes(newName);
            if (nameBytes.Length > maxPayloadBytes)
            {
                return RenameResult.Fail(
                    $"Name is too long for this device ({nameBytes.Length} bytes; max {maxPayloadBytes} UTF-8 bytes).");
            }

            byte[] buffer = new byte[device.HidReportLength];
            buffer[0] = device.HidReportId;
            Buffer.BlockCopy(nameBytes, 0, buffer, 1, nameBytes.Length);

            using (var handle = CreateFile(
                device.HidPath,
                0,
                FileShareReadWrite,
                IntPtr.Zero,
                OpenExisting,
                0,
                IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    int openErr = Marshal.GetLastWin32Error();
                    return RenameResult.Fail("Unable to open Apple HID device handle.", $"Win32 error {openErr}");
                }

                if (!HidD_SetFeature(handle.DangerousGetHandle(), buffer, buffer.Length))
                {
                    int setErr = Marshal.GetLastWin32Error();
                    return RenameResult.Fail(
                        $"Failed to write HID Feature Report 0x{device.HidReportId:X2}.",
                        $"Win32 error {setErr}");
                }
            }

            // Re-open the HID handle briefly after writing to verify the hardware accepted the new name.
            await Task.Delay(250);
            string? readBack = ReReadName(device.HidPath, device.HidReportId, device.HidReportLength);
            if (string.Equals(readBack, newName, StringComparison.Ordinal))
            {
                return RenameResult.Ok(
                    $"Verified: device now reports '{readBack}' via Apple HID Feature Report 0x{device.HidReportId:X2}.");
            }

            if (readBack != null)
            {
                return RenameResult.Fail(
                    $"Write succeeded, but device still reports '{readBack}' instead of '{newName}'.");
            }

            return RenameResult.Ok(
                $"Pushed '{newName}' via Apple HID Feature Report 0x{device.HidReportId:X2}, but could not read it back to verify.");
        }

        private static string? ReReadName(string hidPath, byte reportId, int reportLength)
        {
            using var handle = CreateFile(
                hidPath,
                0,
                FileShareReadWrite,
                IntPtr.Zero,
                OpenExisting,
                0,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                return null;
            }

            return TryReadFeatureName(handle.DangerousGetHandle(), reportId, reportLength);
        }

        private static bool MatchesBluetoothAddress(uint devInst, string macHex)
        {
            if (CM_Get_Parent(out uint parentInst, devInst, 0) != CrSuccess)
            {
                return false;
            }

            var buffer = new StringBuilder(512);
            if (CM_Get_Device_IDW(parentInst, buffer, buffer.Capacity, 0) != CrSuccess)
            {
                return false;
            }

            return buffer.ToString().IndexOf(macHex, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string? GetDeviceInterfaceDetailPath(
            IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA interfaceData,
            ref SP_DEVINFO_DATA devInfoData)
        {
            SetupDiGetDeviceInterfaceDetail(
                deviceInfoSet,
                ref interfaceData,
                IntPtr.Zero,
                0,
                out uint requiredSize,
                IntPtr.Zero);

            if (requiredSize == 0)
            {
                return null;
            }

            IntPtr detailBuffer = Marshal.AllocHGlobal((int)requiredSize);
            try
            {
                Marshal.WriteInt32(detailBuffer, IntPtr.Size == 8 ? 8 : 6);
                if (!SetupDiGetDeviceInterfaceDetail(
                    deviceInfoSet,
                    ref interfaceData,
                    detailBuffer,
                    requiredSize,
                    out _,
                    ref devInfoData))
                {
                    return null;
                }

                return Marshal.PtrToStringUni(IntPtr.Add(detailBuffer, 4));
            }
            finally
            {
                Marshal.FreeHGlobal(detailBuffer);
            }
        }

        private static bool TryFindNameFeatureReport(IntPtr handle, out byte reportId, out int reportLength)
        {
            reportId = 0;
            reportLength = 0;

            if (!HidD_GetPreparsedData(handle, out IntPtr preparsedData))
            {
                return false;
            }

            try
            {
                HidP_GetCaps(preparsedData, out HIDP_CAPS caps);
                if (caps.NumberFeatureValueCaps == 0 || caps.FeatureReportByteLength <= 1)
                {
                    return false;
                }

                ushort count = caps.NumberFeatureValueCaps;
                var valueCaps = new HIDP_VALUE_CAPS[count];
                HidP_GetValueCaps(HidPFeature, valueCaps, ref count, preparsedData);

                for (int i = 0; i < count; i++)
                {
                    var cap = valueCaps[i];
                    if (cap.ReportID == DeviceNameReportId &&
                        cap.UsagePage == AppleVendorUsagePage &&
                        cap.UsageMin <= DeviceNameUsage &&
                        cap.UsageMax >= DeviceNameUsage)
                    {
                        reportId = cap.ReportID;
                        reportLength = caps.FeatureReportByteLength;
                        return true;
                    }
                }
            }
            finally
            {
                HidD_FreePreparsedData(preparsedData);
            }

            return false;
        }

        private static string? TryReadFeatureName(IntPtr handle, byte reportId, int reportLength)
        {
            byte[] buffer = new byte[reportLength];
            buffer[0] = reportId;

            if (!HidD_GetFeature(handle, buffer, buffer.Length))
            {
                return null;
            }

            string decoded = Encoding.UTF8.GetString(buffer, 1, buffer.Length - 1).TrimEnd('\0');
            return string.IsNullOrWhiteSpace(decoded) ? null : decoded;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public uint DevInst;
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

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_VALUE_CAPS
        {
            public ushort UsagePage;
            public byte ReportID;
            [MarshalAs(UnmanagedType.U1)]
            public bool IsAlias;
            public ushort BitField;
            public ushort LinkCollection;
            public ushort LinkUsage;
            public ushort LinkUsagePage;
            [MarshalAs(UnmanagedType.U1)]
            public bool IsRange;
            [MarshalAs(UnmanagedType.U1)]
            public bool IsStringRange;
            [MarshalAs(UnmanagedType.U1)]
            public bool IsDesignatorRange;
            [MarshalAs(UnmanagedType.U1)]
            public bool IsAbsolute;
            [MarshalAs(UnmanagedType.U1)]
            public bool HasNull;
            public byte Reserved;
            public ushort BitSize;
            public ushort ReportCount;
            public ushort Reserved2_0, Reserved2_1, Reserved2_2, Reserved2_3, Reserved2_4;
            public uint UnitsExp;
            public uint Units;
            public int LogicalMin;
            public int LogicalMax;
            public int PhysicalMin;
            public int PhysicalMax;
            public ushort UsageMin;
            public ushort UsageMax;
            public ushort StringMin;
            public ushort StringMax;
            public ushort DesignatorMin;
            public ushort DesignatorMax;
            public ushort DataIndexMin;
            public ushort DataIndexMax;
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("hid.dll")]
        private static extern int HidP_GetValueCaps(int reportType, [Out] HIDP_VALUE_CAPS[] valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetFeature(IntPtr hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_SetFeature(IntPtr hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr deviceInfoSet,
            IntPtr deviceInfoData,
            ref Guid interfaceClassGuid,
            uint memberIndex,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
            IntPtr deviceInterfaceDetailData,
            uint deviceInterfaceDetailDataSize,
            out uint requiredSize,
            IntPtr deviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
            IntPtr deviceInterfaceDetailData,
            uint deviceInterfaceDetailDataSize,
            out uint requiredSize,
            ref SP_DEVINFO_DATA deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_IDW(uint dnDevInst, StringBuilder buffer, int bufferLen, uint ulFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);
    }
}
