using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace W0ltSpecs
{
    public class SmartAttributeItem
    {
        public string HexId { get; set; }
        public int Id { get; set; }
        public string Name { get; set; }
        public int Current { get; set; }
        public int Worst { get; set; }
        public int Threshold { get; set; }
        public long RawValue { get; set; }
        public string RawHex { get; set; }
        public string DisplayRaw { get; set; }
        public string Status { get; set; } // "OK", "Caution", "Bad"
    }

    public class DiskVolumeInfo
    {
        public string DriveLetter { get; set; }
        public string Label { get; set; }
        public string FileSystem { get; set; }
        public double TotalGb { get; set; }
        public double FreeGb { get; set; }
        public int UsedPercent { get; set; }
    }

    public class DiskHealthResult
    {
        public int PhysicalIndex { get; set; }
        public string DeviceId { get; set; }
        public string Model { get; set; }
        public string SerialNumber { get; set; }
        public string MediaType { get; set; }
        public string BusType { get; set; }
        public double SizeGb { get; set; }
        public string Firmware { get; set; }
        public string PartitionStyle { get; set; }
        public bool IsBootDisk { get; set; }
        public bool IsSystemDisk { get; set; }
        public int BytesPerSector { get; set; }
        public string TrimStatus { get; set; }
        public int SpindleSpeedRpm { get; set; }
        public int HealthPercent { get; set; }
        public bool HasExactHealth { get; set; }
        public string HealthSource { get; set; }
        public string StatusCode { get; set; } // "GOOD", "CAUTION", "BAD", "UNKNOWN"
        public string StatusLabelTr { get; set; }
        public string StatusLabelEn { get; set; }
        public int TemperatureC { get; set; }
        public long PowerOnHours { get; set; }
        public long PowerCycles { get; set; }
        public long UnsafeShutdowns { get; set; }
        public double TotalReadGb { get; set; }
        public double TotalWrittenGb { get; set; }
        public long HostReadCommands { get; set; }
        public long HostWriteCommands { get; set; }
        public long ControllerBusyMinutes { get; set; }
        public int AvailableSparePct { get; set; }
        public int AvailableSpareThresholdPct { get; set; }
        public int ReallocatedSectors { get; set; }
        public int PendingSectors { get; set; }
        public int UncorrectableSectors { get; set; }
        public int CrcErrors { get; set; }
        public int ReadErrors { get; set; }
        public int WriteErrors { get; set; }
        public long MediaErrors { get; set; }
        public int CriticalWarningFlags { get; set; }
        public bool PredictFailure { get; set; }
        public bool NeedsAdminForSmart { get; set; }
        public string SmartReadMethod { get; set; }
        public string DriveLetters { get; set; }
        public List<DiskVolumeInfo> Volumes { get; set; }
        public List<SmartAttributeItem> Attributes { get; set; }

        public DiskHealthResult()
        {
            PhysicalIndex = -1;
            AvailableSparePct = -1;
            AvailableSpareThresholdPct = -1;
            HealthPercent = -1;
            StatusCode = "UNKNOWN";
            Volumes = new List<DiskVolumeInfo>();
            Attributes = new List<SmartAttributeItem>();
        }
    }

    public static class SmartHealthReader
    {
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;

        private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        private const uint SMART_GET_VERSION = 0x00074080;
        private const uint SMART_RCV_DRIVE_DATA = 0x0007C088;
        private const uint IOCTL_ATA_PASS_THROUGH = 0x0004D02C;
        private const uint IOCTL_SCSI_PASS_THROUGH = 0x0004D004;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            byte[] lpInBuffer,
            int nInBufferSize,
            byte[] lpOutBuffer,
            int nOutBufferSize,
            out int lpBytesReturned,
            IntPtr lpOverlapped);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct IDEREGS
        {
            public byte bFeaturesReg;
            public byte bSectorCountReg;
            public byte bSectorNumberReg;
            public byte bCylLowReg;
            public byte bCylHighReg;
            public byte bDriveHeadReg;
            public byte bCommandReg;
            public byte bReserved;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct SENDCMDINPARAMS
        {
            public uint cBufferSize;
            public IDEREGS irDriveRegs;
            public byte bDriveNumber;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
            public byte[] bReserved;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
            public uint[] dwReserved;
            public byte bBuffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ATA_PASS_THROUGH_EX
        {
            public ushort Length;
            public ushort AtaFlags;
            public byte PathId;
            public byte TargetId;
            public byte Lun;
            public byte ReservedAsUchar;
            public uint DataTransferLength;
            public uint TimeOutValue;
            public uint ReservedAsUlong;
            public UIntPtr DataBufferOffset;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] PreviousTaskFile;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] CurrentTaskFile;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SCSI_PASS_THROUGH
        {
            public ushort Length;
            public byte ScsiStatus;
            public byte PathId;
            public byte TargetId;
            public byte Lun;
            public byte CdbLength;
            public byte SenseInfoLength;
            public byte DataIn;
            public uint DataTransferLength;
            public uint TimeOutValue;
            public UIntPtr DataBufferOffset;
            public uint SenseInfoOffset;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Cdb;
        }

        public static List<DiskHealthResult> ReadAllDisks()
        {
            var results = new List<DiskHealthResult>();

            var win32Drives = LoadWin32Drives();
            var msftDisks = LoadMsftDisks();
            var volumesMap = MapDiskVolumes();
            var wmiSmartList = ReadWmiSmartAttributes();
            var wmiThresholdList = ReadWmiSmartThresholds();
            var predictFailList = ReadPredictFailureFlags();

            var physicalDisks = QueryWmi(
                "SELECT DeviceId, FriendlyName, SerialNumber, MediaType, BusType, HealthStatus, OperationalStatus, Size, FirmwareVersion, SpindleSpeed, ObjectId FROM MSFT_PhysicalDisk",
                @"\\.\root\Microsoft\Windows\Storage");

            if (physicalDisks.Count > 0)
            {
                // DeviceId sırasına göre sırala (0, 1, 2...)
                physicalDisks.Sort((a, b) =>
                {
                    int ia = 9999, ib = 9999;
                    int.TryParse(GetProp(a, "DeviceId"), out ia);
                    int.TryParse(GetProp(b, "DeviceId"), out ib);
                    return ia.CompareTo(ib);
                });

                for (int i = 0; i < physicalDisks.Count; i++)
                {
                    ManagementObject pd = physicalDisks[i];
                    string devId = GetProp(pd, "DeviceId");
                    string name = GetProp(pd, "FriendlyName");
                    string serial = CleanSerial(GetProp(pd, "SerialNumber"));
                    string fw = GetProp(pd, "FirmwareVersion");
                    string objectId = GetProp(pd, "ObjectId");

                    int physIdx = -1;
                    if (!int.TryParse(devId, out physIdx)) physIdx = i;

                    int mediaType = 0, busType = 0, healthStatus = 5, spindle = 0;
                    int.TryParse(GetProp(pd, "MediaType"), out mediaType);
                    int.TryParse(GetProp(pd, "BusType"), out busType);
                    if (!int.TryParse(GetProp(pd, "HealthStatus"), out healthStatus)) healthStatus = 5;
                    int.TryParse(GetProp(pd, "SpindleSpeed"), out spindle);

                    double sizeBytes = 0;
                    double.TryParse(GetProp(pd, "Size"), out sizeBytes);
                    double sizeGb = Math.Round(sizeBytes / (1024.0 * 1024 * 1024), 1);

                    Win32DriveInfo w32 = FindWin32Drive(win32Drives, physIdx, serial, name);
                    if (w32 != null)
                    {
                        if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(w32.Model)) name = w32.Model;
                        if (string.IsNullOrEmpty(serial) && !string.IsNullOrEmpty(w32.SerialNumber)) serial = w32.SerialNumber;
                        if (string.IsNullOrEmpty(fw) && !string.IsNullOrEmpty(w32.Firmware)) fw = w32.Firmware;
                        if (sizeGb <= 0 && w32.SizeGb > 0) sizeGb = w32.SizeGb;
                    }

                    string mediaStr = mediaType == 3 ? "HDD" : (mediaType == 4 ? "SSD" : (mediaType == 5 ? "SCM" : InferMediaType(name, busType, spindle)));
                    string busStr = ResolveBusType(busType);
                    if (busStr == "Unknown" && w32 != null && !string.IsNullOrEmpty(w32.InterfaceType))
                        busStr = w32.InterfaceType;

                    MsftDiskInfo md = msftDisks.ContainsKey(physIdx) ? msftDisks[physIdx] : null;
                    string partStyle = md != null ? md.PartitionStyle : "";
                    bool isBoot = md != null && md.IsBoot;
                    bool isSys = md != null && md.IsSystem;
                    int bytesPerSec = w32 != null && w32.BytesPerSector > 0 ? w32.BytesPerSector : (md != null ? md.LogicalSectorSize : 0);

                    // 1. Reliability Counter (WMI Storage)
                    ReliabilityData relData = ReadReliabilityCounter(devId, objectId);

                    // 2. Direct Win32 IOCTL SMART / NVMe / TRIM
                    bool accessDenied = false;
                    string trimStatus = QueryTrimSupport(physIdx, mediaStr);

                    NvmeSmartData nvmeData = null;
                    AtaSmartData directAta = null;

                    if (busType == 17 || busStr.Equals("NVMe", StringComparison.OrdinalIgnoreCase) ||
                        (w32 != null && w32.PnpDeviceId.StartsWith("NVME\\", StringComparison.OrdinalIgnoreCase)))
                    {
                        nvmeData = ReadNvmeSmartLog(physIdx, out accessDenied);
                    }

                    if (nvmeData == null && busType != 14 && busType != 15 && busType != 16)
                    {
                        bool ataDenied = false;
                        directAta = ReadAtaSmartDirect(physIdx, out ataDenied);
                        if (ataDenied) accessDenied = true;
                    }

                    // 3. WMI FailurePredictData + FailurePredictThresholds (PnP ID ile kesin eslesme)
                    string pnpId = w32 != null ? w32.PnpDeviceId : "";
                    AtaSmartData wmiAta = MatchWmiSmart(wmiSmartList, wmiThresholdList, pnpId, name, serial);
                    bool predFail = MatchPredictFail(predictFailList, pnpId, name);
                    if (w32 != null && w32.Status != null && w32.Status.Equals("Pred Fail", StringComparison.OrdinalIgnoreCase))
                        predFail = true;

                    AtaSmartData effectiveAta = (directAta != null && directAta.Attributes.Count > 0) ? directAta : wmiAta;

                    DiskHealthResult item = BuildDiskHealthResult(
                        physIdx, devId, name, serial, mediaStr, busStr, sizeGb, fw, partStyle, isBoot, isSys, bytesPerSec, trimStatus, spindle,
                        healthStatus, predFail, accessDenied, relData, nvmeData, effectiveAta,
                        volumesMap.ContainsKey(physIdx) ? volumesMap[physIdx] : new List<DiskVolumeInfo>());

                    results.Add(item);
                }
            }
            else
            {
                foreach (var w32 in win32Drives)
                {
                    bool accessDenied = false;
                    string trimStatus = QueryTrimSupport(w32.Index, "Disk");
                    NvmeSmartData nvmeData = w32.PnpDeviceId.StartsWith("NVME\\", StringComparison.OrdinalIgnoreCase)
                        ? ReadNvmeSmartLog(w32.Index, out accessDenied)
                        : null;
                    bool ataDenied = false;
                    AtaSmartData directAta = nvmeData == null ? ReadAtaSmartDirect(w32.Index, out ataDenied) : null;
                    if (ataDenied) accessDenied = true;

                    AtaSmartData wmiAta = MatchWmiSmart(wmiSmartList, wmiThresholdList, w32.PnpDeviceId, w32.Model, w32.SerialNumber);
                    bool predFail = MatchPredictFail(predictFailList, w32.PnpDeviceId, w32.Model);
                    AtaSmartData effectiveAta = (directAta != null && directAta.Attributes.Count > 0) ? directAta : wmiAta;
                    int healthStatus = w32.Status.Equals("OK", StringComparison.OrdinalIgnoreCase) ? 0 : 1;

                    DiskHealthResult item = BuildDiskHealthResult(
                        w32.Index, w32.Index.ToString(), w32.Model, w32.SerialNumber,
                        InferMediaType(w32.Model, 0, 0), w32.InterfaceType, w32.SizeGb, w32.Firmware, "", false, false, w32.BytesPerSector, trimStatus, 0,
                        healthStatus, predFail, accessDenied, null, nvmeData, effectiveAta,
                        volumesMap.ContainsKey(w32.Index) ? volumesMap[w32.Index] : new List<DiskVolumeInfo>());

                    results.Add(item);
                }
            }

            return results;
        }

        private static DiskHealthResult BuildDiskHealthResult(
            int physIdx,
            string devId,
            string model,
            string serial,
            string mediaStr,
            string busStr,
            double sizeGb,
            string firmware,
            string partStyle,
            bool isBootDisk,
            bool isSystemDisk,
            int bytesPerSector,
            string trimStatus,
            int spindle,
            int healthStatus,
            bool predFail,
            bool accessDenied,
            ReliabilityData rel,
            NvmeSmartData nvme,
            AtaSmartData ata,
            List<DiskVolumeInfo> volumes)
        {
            var res = new DiskHealthResult
            {
                PhysicalIndex = physIdx,
                DeviceId = devId,
                Model = string.IsNullOrEmpty(model) ? "Unknown Disk" : model,
                SerialNumber = serial,
                MediaType = mediaStr,
                BusType = busStr,
                SizeGb = sizeGb,
                Firmware = firmware,
                PartitionStyle = partStyle,
                IsBootDisk = isBootDisk,
                IsSystemDisk = isSystemDisk,
                BytesPerSector = bytesPerSector,
                TrimStatus = trimStatus,
                SpindleSpeedRpm = spindle,
                PredictFailure = predFail,
                NeedsAdminForSmart = accessDenied && nvme == null && (ata == null || ata.Attributes.Count == 0),
                Volumes = volumes ?? new List<DiskVolumeInfo>()
            };

            var letters = new List<string>();
            foreach (var v in res.Volumes)
            {
                if (!string.IsNullOrEmpty(v.DriveLetter) && !letters.Contains(v.DriveLetter))
                    letters.Add(v.DriveLetter);
            }
            res.DriveLetters = string.Join(", ", letters.ToArray());

            if (rel != null)
            {
                res.TemperatureC = rel.TemperatureC;
                res.PowerOnHours = rel.PowerOnHours;
                res.ReadErrors = rel.ReadErrorsTotal;
                res.WriteErrors = rel.WriteErrorsTotal;
            }

            bool thresholdBreached = false;
            int ssdLifeLeft = -1;
            string ssdLifeAttr = "";

            // --- CASE A: Direct NVMe SMART Log Page 0x02 ---
            if (nvme != null)
            {
                res.SmartReadMethod = "NVMe Direct IOCTL";
                res.HasExactHealth = true;
                res.CriticalWarningFlags = nvme.CriticalWarning;
                if (nvme.TemperatureC > 0 && nvme.TemperatureC < 125)
                    res.TemperatureC = nvme.TemperatureC;
                if (nvme.PowerOnHours > 0)
                    res.PowerOnHours = nvme.PowerOnHours;
                res.PowerCycles = nvme.PowerCycles;
                res.UnsafeShutdowns = nvme.UnsafeShutdowns;
                res.TotalReadGb = nvme.DataUnitsReadGb;
                res.TotalWrittenGb = nvme.DataUnitsWrittenGb;
                res.HostReadCommands = nvme.HostReadCommands;
                res.HostWriteCommands = nvme.HostWriteCommands;
                res.ControllerBusyMinutes = nvme.ControllerBusyMinutes;
                res.AvailableSparePct = nvme.AvailableSpare;
                res.AvailableSpareThresholdPct = nvme.AvailableSpareThreshold;
                res.MediaErrors = nvme.MediaErrors;

                res.Attributes = BuildNvmeAttributeList(nvme);

                int healthPct = Math.Max(0, Math.Min(100, 100 - nvme.PercentageUsed));
                if (nvme.CriticalWarning != 0)
                {
                    healthPct = Math.Min(healthPct, 35);
                }
                if (nvme.MediaErrors > 0)
                {
                    int mediaPen = (int)Math.Min(40, 10 + nvme.MediaErrors * 5);
                    healthPct = Math.Max(0, healthPct - mediaPen);
                }
                if (nvme.AvailableSpareThreshold > 0 && nvme.AvailableSpare < nvme.AvailableSpareThreshold)
                {
                    healthPct = Math.Min(healthPct, 25);
                }

                res.HealthPercent = healthPct;
                res.HealthSource = "NVMe SMART (" + nvme.PercentageUsed + "% used, Spare " + nvme.AvailableSpare + "%)";
            }
            // --- CASE B: ATA / SATA / SAT Direct or WMI SMART ---
            else if (ata != null && ata.Attributes.Count > 0)
            {
                res.SmartReadMethod = ata.MethodName;
                res.Attributes = ata.Attributes;

                if (ata.TemperatureC > 0 && ata.TemperatureC < 125)
                    res.TemperatureC = ata.TemperatureC;
                if (ata.PowerOnHours > 0 && ata.PowerOnHours < 500000)
                    res.PowerOnHours = ata.PowerOnHours;
                if (ata.PowerCycles > 0)
                    res.PowerCycles = ata.PowerCycles;
                if (ata.UnsafeShutdowns > 0)
                    res.UnsafeShutdowns = ata.UnsafeShutdowns;
                if (ata.TotalWrittenGb > 0)
                    res.TotalWrittenGb = ata.TotalWrittenGb;
                if (ata.TotalReadGb > 0)
                    res.TotalReadGb = ata.TotalReadGb;

                res.ReallocatedSectors = ata.ReallocatedSectors;
                res.PendingSectors = ata.PendingSectors;
                res.UncorrectableSectors = ata.UncorrectableSectors;
                res.CrcErrors = ata.CrcErrors;

                thresholdBreached = ata.AnyCriticalThresholdBreached;
                ssdLifeLeft = ResolveSsdLifeFromAta(ata, mediaStr, out ssdLifeAttr);

                // Eğer ReliabilityCounter daha düşük bir Wear raporu verdiyse ve SATA Life attribute yoksa kullan
                if (ssdLifeLeft < 0 && rel != null && rel.HasReliableWear)
                {
                    ssdLifeLeft = Math.Max(0, Math.Min(100, 100 - rel.Wear));
                    ssdLifeAttr = "WMI Wear (" + rel.Wear + "%)";
                }

                int penalty = CalculateErrorPenalty(ata, rel, healthStatus, predFail, thresholdBreached);

                if (ssdLifeLeft >= 0)
                {
                    res.HasExactHealth = true;
                    // SSD aşınması + ciddi sektör/hata cezasını birleştir
                    int healthPct = Math.Max(0, Math.Min(100, ssdLifeLeft - (penalty > 0 ? Math.Min(penalty, 60) : 0)));
                    if (thresholdBreached || predFail || healthStatus == 2)
                        healthPct = Math.Min(healthPct, 20);
                    res.HealthPercent = healthPct;
                    res.HealthSource = "SMART (" + ssdLifeAttr + ")";
                }
                else
                {
                    res.HasExactHealth = true;
                    int healthPct = Math.Max(0, Math.Min(100, 100 - penalty));
                    res.HealthPercent = healthPct;
                    res.HealthSource = "SMART (" + ata.Attributes.Count + " attr)";
                }
            }
            // --- CASE C: WMI Reliability Counter Fallback ---
            else if (rel != null && (rel.HasReliableWear || rel.TemperatureC > 0 || rel.PowerOnHours > 0))
            {
                res.SmartReadMethod = "WMI Reliability Counter";
                int basePct = rel.HasReliableWear ? Math.Max(0, Math.Min(100, 100 - rel.Wear)) : 100;
                int penalty = 0;
                if (rel.ReadErrorsUncorrected > 0) penalty += (int)Math.Min(40, 15 + rel.ReadErrorsUncorrected * 5);
                if (rel.WriteErrorsUncorrected > 0) penalty += (int)Math.Min(40, 15 + rel.WriteErrorsUncorrected * 5);
                if (healthStatus == 1) penalty = Math.Max(penalty, 35);
                if (healthStatus == 2 || predFail) penalty = Math.Max(penalty, 85);

                res.HasExactHealth = rel.HasReliableWear;
                res.HealthPercent = Math.Max(0, Math.Min(100, basePct - penalty));
                res.HealthSource = rel.HasReliableWear
                    ? ("WMI Wear (" + rel.Wear + "% used)")
                    : (res.NeedsAdminForSmart ? "WMI (Tam SMART için Yönetici İzni)" : "WMI Reliability");
            }
            // --- CASE D: No SMART data available ---
            else
            {
                res.SmartReadMethod = res.NeedsAdminForSmart ? "Access Denied (Admin Required)" : "WMI Basic Status";
                res.HasExactHealth = false;
                if (predFail || healthStatus == 2)
                {
                    res.HealthPercent = 15;
                }
                else if (healthStatus == 1)
                {
                    res.HealthPercent = 60;
                }
                else
                {
                    // Disk sağlıklı görünüyor ancak ham SMART verisi okunamadıysa kullanıcıyı yanıltmayalım
                    res.HealthPercent = 100;
                }
                res.HealthSource = res.NeedsAdminForSmart
                    ? "SMART Kısıtlı (Yönetici İzni Gerekli)"
                    : (busStr == "Virtual" || busStr == "Storage Spaces" ? "Sanal / Havuz Disk" : "Temel WMI Durumu");
            }

            // Nihai Durum Kodu (CrystalDiskInfo mantığı: İyi / Dikkat / Kötü)
            bool isBad = predFail
                || healthStatus == 2
                || thresholdBreached
                || (nvme != null && (nvme.CriticalWarning != 0 || (nvme.AvailableSpareThreshold > 0 && nvme.AvailableSpare < nvme.AvailableSpareThreshold)))
                || res.HealthPercent < 50;

            bool hasCautionSignals = healthStatus == 1
                || res.ReallocatedSectors > 0
                || res.PendingSectors > 0
                || res.UncorrectableSectors > 0
                || res.MediaErrors > 0
                || (rel != null && (rel.ReadErrorsUncorrected > 0 || rel.WriteErrorsUncorrected > 0))
                || res.HealthPercent < 80;

            if (isBad)
            {
                res.StatusCode = "BAD";
                res.StatusLabelTr = "Kritik / Kötü (Yedek Alın!)";
                res.StatusLabelEn = "Bad / Critical (Backup Now!)";
            }
            else if (hasCautionSignals)
            {
                res.StatusCode = "CAUTION";
                res.StatusLabelTr = "Dikkat / Uyarı";
                res.StatusLabelEn = "Caution / Warning";
            }
            else if (!res.HasExactHealth && res.NeedsAdminForSmart)
            {
                res.StatusCode = "UNKNOWN";
                res.StatusLabelTr = "İyi (Detaylı SMART için Yönetici)";
                res.StatusLabelEn = "OK (Run as Admin for Full SMART)";
            }
            else
            {
                res.StatusCode = "GOOD";
                res.StatusLabelTr = "İyi";
                res.StatusLabelEn = "Good";
            }

            return res;
        }

        private static int ResolveSsdLifeFromAta(AtaSmartData ata, string mediaStr, out string attrDesc)
        {
            attrDesc = "";
            if (ata == null || ata.Attributes.Count == 0) return -1;

            // Sadece SSD veya Life attribute'u bariz olan diskler
            // Öncelik sırası: 231 (SSD Life Left), 233 (Media Wearout), 177 (Samsung Wear Leveling),
            // 202 (Crucial/Micron Lifetime), 169 (Remaining Life %), 245 (SanDisk/WD), 173 (Wear Leveling Current)
            int[] priorityIds = new int[] { 231, 233, 177, 202, 169, 245, 232, 173 };

            foreach (int id in priorityIds)
            {
                SmartAttributeItem attr = null;
                foreach (var a in ata.Attributes)
                {
                    if (a.Id == id) { attr = a; break; }
                }
                if (attr == null) continue;

                // ID 173: Raw value erase count'tur! Sadece normalized Current (1..100) güvenilirdir.
                if (id == 173)
                {
                    if (attr.Current >= 1 && attr.Current <= 100)
                    {
                        attrDesc = "ID 173";
                        return attr.Current;
                    }
                    continue;
                }

                // ID 202: Crucial/Micron (Current = Kalan %, Raw = Kullanılan %) veya tersi
                if (id == 202)
                {
                    if (attr.Current >= 0 && attr.Current <= 100)
                    {
                        // Bazı ADATA/Phison sürücülerde Current = kullanılan %, Raw = kullanılan % olabilir;
                        // Crucial'da Current + Raw == 100 olur.
                        attrDesc = "ID 202";
                        return attr.Current;
                    }
                    if (attr.RawValue >= 0 && attr.RawValue <= 100)
                    {
                        attrDesc = "ID 202";
                        return (int)(100 - attr.RawValue);
                    }
                    continue;
                }

                // ID 231 / 233 / 177 / 169 / 245 / 232:
                // Normalize Current genelde 100 -> 0 kalan ömürdür.
                if (attr.Current >= 0 && attr.Current <= 100)
                {
                    // Bazı Phison/Kingston disklerde ID 231 Current=100 iken Raw da 100 olabilir,
                    // bazılarında ise ID 231 Raw = 0..100 kalan veya kullanılan olabilir.
                    // Eğer Current == 100 ama Raw != 0 ve Raw <= 100 ise dikkatli ol:
                    // Kingston SA400'de ID 231 Current = Kalan % (örn 96), Raw = Kalan % (96).
                    attrDesc = "ID " + id;
                    return attr.Current;
                }
            }

            return -1;
        }

        private static int CalculateErrorPenalty(AtaSmartData ata, ReliabilityData rel, int healthStatus, bool predFail, bool thresholdBreached)
        {
            int penalty = 0;

            if (ata != null)
            {
                if (ata.ReallocatedSectors > 0)
                    penalty += Math.Min(65, 10 + ata.ReallocatedSectors * 2);
                if (ata.PendingSectors > 0)
                    penalty += Math.Min(65, 15 + ata.PendingSectors * 5);
                if (ata.UncorrectableSectors > 0)
                    penalty += Math.Min(65, 20 + ata.UncorrectableSectors * 5);
                if (ata.ReportedUncorrectable > 0)
                    penalty += Math.Min(40, 8 + ata.ReportedUncorrectable * 2);
                if (ata.EndToEndErrors > 0)
                    penalty += Math.Min(35, 10 + ata.EndToEndErrors * 5);
                if (ata.SpinRetryCount > 0)
                    penalty += Math.Min(30, 10 + ata.SpinRetryCount * 5);
                if (ata.CrcErrors > 20)
                    penalty += 5;
            }

            if (rel != null)
            {
                if (rel.ReadErrorsUncorrected > 0)
                    penalty += (int)Math.Min(35, 10 + rel.ReadErrorsUncorrected * 5);
                if (rel.WriteErrorsUncorrected > 0)
                    penalty += (int)Math.Min(35, 10 + rel.WriteErrorsUncorrected * 5);
            }

            if (healthStatus == 1) penalty = Math.Max(penalty, 30);
            if (thresholdBreached) penalty = Math.Max(penalty, 70);
            if (healthStatus == 2 || predFail) penalty = Math.Max(penalty, 85);

            return penalty;
        }

        #region Direct Win32 IOCTL (NVMe + ATA + SAT + TRIM)

        private static string QueryTrimSupport(int physicalDriveIndex, string mediaType)
        {
            if (mediaType == "HDD") return "N/A (HDD)";
            SafeFileHandle handle = OpenDriveHandle(physicalDriveIndex, 0);
            if (handle == null || handle.IsInvalid) return "";
            try
            {
                // STORAGE_PROPERTY_QUERY: PropertyId = 8 (StorageDeviceTrimProperty), QueryType = 0
                byte[] inBuf = new byte[12];
                BitConverter.GetBytes(8).CopyTo(inBuf, 0);
                BitConverter.GetBytes(0).CopyTo(inBuf, 4);

                byte[] outBuf = new byte[16];
                int returned;
                if (DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuf, inBuf.Length, outBuf, outBuf.Length, out returned, IntPtr.Zero)
                    && returned >= 12)
                {
                    bool trimEnabled = outBuf[8] != 0;
                    return trimEnabled ? "Enabled" : "Disabled";
                }
            }
            catch { }
            finally { handle.Close(); }
            return "";
        }

        private static NvmeSmartData ReadNvmeSmartLog(int physicalDriveIndex, out bool accessDenied)
        {
            accessDenied = false;
            SafeFileHandle handle = OpenDriveHandle(physicalDriveIndex, GENERIC_READ | GENERIC_WRITE);
            if (handle == null || handle.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 5) accessDenied = true;
                handle = OpenDriveHandle(physicalDriveIndex, GENERIC_READ);
                if (handle == null || handle.IsInvalid)
                {
                    if (Marshal.GetLastWin32Error() == 5) accessDenied = true;
                    return null;
                }
            }

            try
            {
                // STORAGE_PROPERTY_QUERY (8) + STORAGE_PROTOCOL_SPECIFIC_DATA (40) + Log (512) = 560 bytes
                const int headerSize = 8;
                const int protoDataSize = 40;
                const int logSize = 512;
                byte[] buffer = new byte[headerSize + protoDataSize + logSize];

                // PropertyId = 49 (StorageDeviceProtocolSpecificProperty), QueryType = 0 (PropertyStandardQuery)
                BitConverter.GetBytes((uint)49).CopyTo(buffer, 0);
                BitConverter.GetBytes((uint)0).CopyTo(buffer, 4);

                // STORAGE_PROTOCOL_SPECIFIC_DATA starts at offset 8
                BitConverter.GetBytes((uint)3).CopyTo(buffer, 8);               // ProtocolType = ProtocolTypeNvme (3)
                BitConverter.GetBytes((uint)2).CopyTo(buffer, 12);              // DataType = NVMeDataTypeLogPage (2)
                BitConverter.GetBytes((uint)2).CopyTo(buffer, 16);              // ProtocolDataRequestValue = 2 (SMART/Health Log)
                BitConverter.GetBytes((uint)0).CopyTo(buffer, 20);              // ProtocolDataRequestSubValue = 0
                BitConverter.GetBytes((uint)protoDataSize).CopyTo(buffer, 24);  // ProtocolDataOffset = 40
                BitConverter.GetBytes((uint)logSize).CopyTo(buffer, 28);        // ProtocolDataLength = 512

                int returned;
                if (!DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, buffer, buffer.Length, buffer, buffer.Length, out returned, IntPtr.Zero))
                {
                    if (Marshal.GetLastWin32Error() == 5) accessDenied = true;
                    return null;
                }

                if (returned < headerSize + protoDataSize + 192)
                    return null;

                uint dataOffset = BitConverter.ToUInt32(buffer, 24);
                uint dataLength = BitConverter.ToUInt32(buffer, 28);
                int logStart = headerSize + (int)dataOffset;
                if (dataLength < 192 || logStart + 192 > buffer.Length)
                    return null;

                accessDenied = false;
                var info = new NvmeSmartData();
                info.CriticalWarning = buffer[logStart + 0];

                ushort tempKelvin = BitConverter.ToUInt16(buffer, logStart + 1);
                if (tempKelvin > 200 && tempKelvin < 450)
                    info.TemperatureC = tempKelvin - 273;

                info.AvailableSpare = buffer[logStart + 3];
                info.AvailableSpareThreshold = buffer[logStart + 4];
                info.PercentageUsed = buffer[logStart + 5];

                // 1 Data Unit = 1000 * 512 bytes = 512,000 bytes
                double unitsRead = ReadUInt128AsDouble(buffer, logStart + 32);
                double unitsWritten = ReadUInt128AsDouble(buffer, logStart + 48);
                info.DataUnitsReadGb = Math.Round(unitsRead * 512000.0 / (1024.0 * 1024 * 1024), 1);
                info.DataUnitsWrittenGb = Math.Round(unitsWritten * 512000.0 / (1024.0 * 1024 * 1024), 1);

                info.HostReadCommands = ReadUInt64Clamped(buffer, logStart + 64);
                info.HostWriteCommands = ReadUInt64Clamped(buffer, logStart + 80);
                info.ControllerBusyMinutes = ReadUInt64Clamped(buffer, logStart + 96);
                info.PowerCycles = ReadUInt64Clamped(buffer, logStart + 112);
                info.PowerOnHours = ReadUInt64Clamped(buffer, logStart + 128);
                info.UnsafeShutdowns = ReadUInt64Clamped(buffer, logStart + 144);
                info.MediaErrors = ReadUInt64Clamped(buffer, logStart + 160);
                info.ErrorInfoEntries = ReadUInt64Clamped(buffer, logStart + 176);

                return info;
            }
            catch { return null; }
            finally { handle.Close(); }
        }

        private static AtaSmartData ReadAtaSmartDirect(int physicalDriveIndex, out bool accessDenied)
        {
            accessDenied = false;
            SafeFileHandle handle = OpenDriveHandle(physicalDriveIndex, GENERIC_READ | GENERIC_WRITE);
            if (handle == null || handle.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 5) accessDenied = true;
                return null;
            }

            try
            {
                // Yöntem 1: SMART_RCV_DRIVE_DATA
                byte[] smartData = TrySmartRcvDriveData(handle, physicalDriveIndex, 0xD0);
                if (smartData != null)
                {
                    byte[] threshData = TrySmartRcvDriveData(handle, physicalDriveIndex, 0xD1);
                    AtaSmartData parsed = ParseAtaSmartBytes(smartData, threshData, "ATA SMART IOCTL");
                    if (parsed != null && parsed.Attributes.Count > 0) return parsed;
                }

                // Yöntem 2: IOCTL_ATA_PASS_THROUGH
                smartData = TryAtaPassThrough(handle, 0xD0);
                if (smartData != null)
                {
                    byte[] threshData = TryAtaPassThrough(handle, 0xD1);
                    AtaSmartData parsed = ParseAtaSmartBytes(smartData, threshData, "ATA Pass-Through IOCTL");
                    if (parsed != null && parsed.Attributes.Count > 0) return parsed;
                }

                // Yöntem 3: IOCTL_SCSI_PASS_THROUGH (SAT 16-byte - USB/RAID köprüleri için)
                smartData = TryScsiSatPassThrough(handle, 0xD0);
                if (smartData != null)
                {
                    byte[] threshData = TryScsiSatPassThrough(handle, 0xD1);
                    AtaSmartData parsed = ParseAtaSmartBytes(smartData, threshData, "SCSI SAT Pass-Through");
                    if (parsed != null && parsed.Attributes.Count > 0) return parsed;
                }

                return null;
            }
            catch { return null; }
            finally { handle.Close(); }
        }

        private static byte[] TrySmartRcvDriveData(SafeFileHandle handle, int driveIndex, byte featureReg)
        {
            // SMART_GET_VERSION önce opsiyonel kontrol
            byte[] verOut = new byte[24];
            int verRet;
            DeviceIoControl(handle, SMART_GET_VERSION, null, 0, verOut, verOut.Length, out verRet, IntPtr.Zero);

            SENDCMDINPARAMS inParams = new SENDCMDINPARAMS
            {
                cBufferSize = 512,
                bDriveNumber = (byte)driveIndex,
                bReserved = new byte[3],
                dwReserved = new uint[4],
                irDriveRegs = new IDEREGS
                {
                    bFeaturesReg = featureReg,
                    bSectorCountReg = 1,
                    bSectorNumberReg = 1,
                    bCylLowReg = 0x4F,
                    bCylHighReg = 0xC2,
                    bDriveHeadReg = (byte)(0xA0 | ((driveIndex & 1) << 4)),
                    bCommandReg = 0xB0,
                    bReserved = 0
                }
            };

            int inSize = Marshal.SizeOf(typeof(SENDCMDINPARAMS));
            byte[] inBuf = new byte[inSize];
            IntPtr ptr = Marshal.AllocHGlobal(inSize);
            try
            {
                Marshal.StructureToPtr(inParams, ptr, false);
                Marshal.Copy(ptr, inBuf, 0, inSize);
            }
            finally { Marshal.FreeHGlobal(ptr); }

            // SENDCMDOUTPARAMS = cBufferSize(4) + DRIVERSTATUS(12) + bBuffer(512) = 528
            byte[] outBuf = new byte[528];
            int returned;
            if (!DeviceIoControl(handle, SMART_RCV_DRIVE_DATA, inBuf, inBuf.Length, outBuf, outBuf.Length, out returned, IntPtr.Zero))
                return null;

            if (returned < 16 + 362) return null;
            byte driverError = outBuf[4];
            if (driverError != 0) return null;

            byte[] data = new byte[512];
            Array.Copy(outBuf, 16, data, 0, Math.Min(512, returned - 16));
            return data;
        }

        private static byte[] TryAtaPassThrough(SafeFileHandle handle, byte featureReg)
        {
            int hdrSize = Marshal.SizeOf(typeof(ATA_PASS_THROUGH_EX));
            ATA_PASS_THROUGH_EX apt = new ATA_PASS_THROUGH_EX
            {
                Length = (ushort)hdrSize,
                AtaFlags = 0x02, // ATA_FLAGS_DATA_IN
                DataTransferLength = 512,
                TimeOutValue = 5,
                DataBufferOffset = (UIntPtr)hdrSize,
                PreviousTaskFile = new byte[8],
                CurrentTaskFile = new byte[8]
            };
            apt.CurrentTaskFile[0] = featureReg;
            apt.CurrentTaskFile[1] = 1;
            apt.CurrentTaskFile[2] = 1;
            apt.CurrentTaskFile[3] = 0x4F;
            apt.CurrentTaskFile[4] = 0xC2;
            apt.CurrentTaskFile[5] = 0xA0;
            apt.CurrentTaskFile[6] = 0xB0;

            byte[] buf = new byte[hdrSize + 512];
            IntPtr ptr = Marshal.AllocHGlobal(hdrSize);
            try
            {
                Marshal.StructureToPtr(apt, ptr, false);
                Marshal.Copy(ptr, buf, 0, hdrSize);
            }
            finally { Marshal.FreeHGlobal(ptr); }

            int returned;
            if (!DeviceIoControl(handle, IOCTL_ATA_PASS_THROUGH, buf, buf.Length, buf, buf.Length, out returned, IntPtr.Zero))
                return null;

            if (returned < hdrSize + 362) return null;
            byte[] data = new byte[512];
            Array.Copy(buf, hdrSize, data, 0, 512);
            return data;
        }

        private static byte[] TryScsiSatPassThrough(SafeFileHandle handle, byte featureReg)
        {
            int hdrSize = Marshal.SizeOf(typeof(SCSI_PASS_THROUGH));
            // 8-byte hizalama için buffer offset
            int senseOffset = hdrSize;
            int senseLen = 32;
            int dataOffset = senseOffset + senseLen;

            SCSI_PASS_THROUGH spt = new SCSI_PASS_THROUGH
            {
                Length = (ushort)hdrSize,
                CdbLength = 16,
                SenseInfoLength = (byte)senseLen,
                DataIn = 1, // SCSI_IOCTL_DATA_IN
                DataTransferLength = 512,
                TimeOutValue = 5,
                DataBufferOffset = (UIntPtr)dataOffset,
                SenseInfoOffset = (uint)senseOffset,
                Cdb = new byte[16]
            };

            spt.Cdb[0] = 0x85; // ATA PASS-THROUGH (16)
            spt.Cdb[1] = 0x08; // Protocol: PIO Data-In (4 << 1)
            spt.Cdb[2] = 0x0E; // T_DIR=1, BYT_BLOK=1, T_LENGTH=2
            spt.Cdb[4] = featureReg;
            spt.Cdb[6] = 0x01; // Sector count
            spt.Cdb[8] = 0x01; // LBA Low
            spt.Cdb[10] = 0x4F; // LBA Mid
            spt.Cdb[12] = 0xC2; // LBA High
            spt.Cdb[13] = 0xA0; // Device
            spt.Cdb[14] = 0xB0; // SMART

            byte[] buf = new byte[dataOffset + 512];
            IntPtr ptr = Marshal.AllocHGlobal(hdrSize);
            try
            {
                Marshal.StructureToPtr(spt, ptr, false);
                Marshal.Copy(ptr, buf, 0, hdrSize);
            }
            finally { Marshal.FreeHGlobal(ptr); }

            int returned;
            if (!DeviceIoControl(handle, IOCTL_SCSI_PASS_THROUGH, buf, buf.Length, buf, buf.Length, out returned, IntPtr.Zero))
                return null;

            if (returned < dataOffset + 362) return null;
            byte[] data = new byte[512];
            Array.Copy(buf, dataOffset, data, 0, 512);
            return data;
        }

        private static SafeFileHandle OpenDriveHandle(int physicalDriveIndex, uint desiredAccess)
        {
            string path = @"\\.\PhysicalDrive" + physicalDriveIndex;
            return CreateFile(
                path,
                desiredAccess,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);
        }

        #endregion

        #region ATA SMART Attribute Parsing & NVMe Attribute Builder

        private static AtaSmartData ParseAtaSmartBytes(byte[] smartData, byte[] threshData, string methodName)
        {
            if (smartData == null || smartData.Length < 362) return null;

            var thresholds = new Dictionary<int, int>();
            if (threshData != null && threshData.Length >= 362)
            {
                for (int offset = 2; offset + 11 < threshData.Length && offset < 362; offset += 12)
                {
                    int id = threshData[offset];
                    if (id == 0) continue;
                    thresholds[id] = threshData[offset + 1];
                }
            }

            var ata = new AtaSmartData { MethodName = methodName };

            for (int offset = 2; offset + 11 < smartData.Length && offset < 362; offset += 12)
            {
                int id = smartData[offset];
                if (id == 0) continue;

                int current = smartData[offset + 3];
                int worst = smartData[offset + 4];
                int thresh = thresholds.ContainsKey(id) ? thresholds[id] : 0;
                long rawVal = ReadSmartRawValue(smartData, offset + 5);

                string rawHex = string.Format("{0:X2}{1:X2}{2:X2}{3:X2}{4:X2}{5:X2}",
                    smartData[offset + 10], smartData[offset + 9], smartData[offset + 8],
                    smartData[offset + 7], smartData[offset + 6], smartData[offset + 5]);

                bool isCriticalAttr = IsCriticalAtaAttribute(id);
                string status = "OK";
                if (thresh > 0 && current <= thresh)
                {
                    status = "Bad";
                    if (isCriticalAttr) ata.AnyCriticalThresholdBreached = true;
                }
                else if (isCriticalAttr && rawVal > 0 && (id == 5 || id == 197 || id == 198 || id == 184 || id == 187))
                {
                    status = "Caution";
                }

                string displayRaw = rawVal.ToString(CultureInfo.InvariantCulture);

                switch (id)
                {
                    case 5:
                        ata.ReallocatedSectors = (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        displayRaw = ata.ReallocatedSectors.ToString(CultureInfo.InvariantCulture);
                        break;
                    case 9:
                        // Bazı disklerde üst baytlar dakika/ek bilgi içerir; alt 32-bit veya 24-bit saat olarak mantıklı olanı al
                        long hrs = rawVal & 0xFFFFFFFF;
                        if (hrs > 500000) hrs = rawVal & 0xFFFF;
                        ata.PowerOnHours = hrs;
                        displayRaw = hrs + " h";
                        break;
                    case 10:
                        ata.SpinRetryCount = (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        break;
                    case 12:
                        ata.PowerCycles = rawVal & 0xFFFFFFFF;
                        break;
                    case 183:
                    case 199:
                        ata.CrcErrors += (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        break;
                    case 184:
                        ata.EndToEndErrors = (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        break;
                    case 187:
                        ata.ReportedUncorrectable = (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        break;
                    case 190:
                    case 194:
                        int t = (int)(rawVal & 0xFF);
                        if (t > 0 && t < 120)
                        {
                            ata.TemperatureC = t;
                            displayRaw = t + " °C";
                        }
                        break;
                    case 192:
                        ata.UnsafeShutdowns = rawVal & 0xFFFFFFFF;
                        break;
                    case 197:
                        ata.PendingSectors = (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        displayRaw = ata.PendingSectors.ToString(CultureInfo.InvariantCulture);
                        break;
                    case 198:
                        ata.UncorrectableSectors = (int)Math.Min(int.MaxValue, rawVal & 0xFFFFFFFF);
                        displayRaw = ata.UncorrectableSectors.ToString(CultureInfo.InvariantCulture);
                        break;
                }

                ata.Attributes.Add(new SmartAttributeItem
                {
                    Id = id,
                    HexId = id.ToString("X2"),
                    Name = GetAtaAttributeName(id),
                    Current = current,
                    Worst = worst,
                    Threshold = thresh,
                    RawValue = rawVal,
                    RawHex = rawHex,
                    DisplayRaw = displayRaw,
                    Status = status
                });
            }

            return ata;
        }

        private static List<SmartAttributeItem> BuildNvmeAttributeList(NvmeSmartData n)
        {
            var list = new List<SmartAttributeItem>();
            list.Add(new SmartAttributeItem
            {
                Id = 1, HexId = "01", Name = "Critical Warning",
                Current = n.CriticalWarning == 0 ? 100 : 0, Worst = n.CriticalWarning == 0 ? 100 : 0, Threshold = 0,
                RawValue = n.CriticalWarning, RawHex = n.CriticalWarning.ToString("X2"),
                DisplayRaw = "0x" + n.CriticalWarning.ToString("X2"),
                Status = n.CriticalWarning == 0 ? "OK" : "Bad"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 2, HexId = "02", Name = "Composite Temperature",
                Current = n.TemperatureC, Worst = n.TemperatureC, Threshold = 0,
                RawValue = n.TemperatureC, RawHex = n.TemperatureC.ToString("X4"),
                DisplayRaw = n.TemperatureC + " °C",
                Status = n.TemperatureC >= 75 ? "Caution" : "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 3, HexId = "03", Name = "Available Spare",
                Current = n.AvailableSpare, Worst = n.AvailableSpare, Threshold = n.AvailableSpareThreshold,
                RawValue = n.AvailableSpare, RawHex = n.AvailableSpare.ToString("X2"),
                DisplayRaw = n.AvailableSpare + "%",
                Status = (n.AvailableSpareThreshold > 0 && n.AvailableSpare < n.AvailableSpareThreshold) ? "Bad" : "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 4, HexId = "04", Name = "Available Spare Threshold",
                Current = n.AvailableSpareThreshold, Worst = n.AvailableSpareThreshold, Threshold = 0,
                RawValue = n.AvailableSpareThreshold, RawHex = n.AvailableSpareThreshold.ToString("X2"),
                DisplayRaw = n.AvailableSpareThreshold + "%",
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 5, HexId = "05", Name = "Percentage Used",
                Current = Math.Max(0, 100 - n.PercentageUsed), Worst = Math.Max(0, 100 - n.PercentageUsed), Threshold = 0,
                RawValue = n.PercentageUsed, RawHex = n.PercentageUsed.ToString("X2"),
                DisplayRaw = n.PercentageUsed + "%",
                Status = n.PercentageUsed >= 90 ? "Bad" : (n.PercentageUsed >= 50 ? "Caution" : "OK")
            });
            list.Add(new SmartAttributeItem
            {
                Id = 6, HexId = "06", Name = "Data Units Read",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = (long)n.DataUnitsReadGb, RawHex = ((long)n.DataUnitsReadGb).ToString("X8"),
                DisplayRaw = n.DataUnitsReadGb.ToString("N1") + " GB",
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 7, HexId = "07", Name = "Data Units Written",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = (long)n.DataUnitsWrittenGb, RawHex = ((long)n.DataUnitsWrittenGb).ToString("X8"),
                DisplayRaw = n.DataUnitsWrittenGb.ToString("N1") + " GB",
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 8, HexId = "08", Name = "Host Read Commands",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.HostReadCommands, RawHex = n.HostReadCommands.ToString("X12"),
                DisplayRaw = n.HostReadCommands.ToString("N0"),
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 9, HexId = "09", Name = "Host Write Commands",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.HostWriteCommands, RawHex = n.HostWriteCommands.ToString("X12"),
                DisplayRaw = n.HostWriteCommands.ToString("N0"),
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 10, HexId = "0A", Name = "Controller Busy Time",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.ControllerBusyMinutes, RawHex = n.ControllerBusyMinutes.ToString("X8"),
                DisplayRaw = n.ControllerBusyMinutes + " min",
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 11, HexId = "0B", Name = "Power Cycles",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.PowerCycles, RawHex = n.PowerCycles.ToString("X8"),
                DisplayRaw = n.PowerCycles.ToString("N0"),
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 12, HexId = "0C", Name = "Power On Hours",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.PowerOnHours, RawHex = n.PowerOnHours.ToString("X8"),
                DisplayRaw = n.PowerOnHours.ToString("N0") + " h",
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 13, HexId = "0D", Name = "Unsafe Shutdowns",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.UnsafeShutdowns, RawHex = n.UnsafeShutdowns.ToString("X8"),
                DisplayRaw = n.UnsafeShutdowns.ToString("N0"),
                Status = "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 14, HexId = "0E", Name = "Media and Data Integrity Errors",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.MediaErrors, RawHex = n.MediaErrors.ToString("X8"),
                DisplayRaw = n.MediaErrors.ToString("N0"),
                Status = n.MediaErrors > 0 ? "Caution" : "OK"
            });
            list.Add(new SmartAttributeItem
            {
                Id = 15, HexId = "0F", Name = "Error Information Log Entries",
                Current = 100, Worst = 100, Threshold = 0,
                RawValue = n.ErrorInfoEntries, RawHex = n.ErrorInfoEntries.ToString("X8"),
                DisplayRaw = n.ErrorInfoEntries.ToString("N0"),
                Status = "OK"
            });
            return list;
        }

        private static bool IsCriticalAtaAttribute(int id)
        {
            return id == 5 || id == 10 || id == 184 || id == 187 || id == 196 || id == 197 || id == 198
                || id == 169 || id == 177 || id == 202 || id == 231 || id == 232 || id == 233 || id == 245;
        }

        private static string GetAtaAttributeName(int id)
        {
            switch (id)
            {
                case 1: return "Read Error Rate";
                case 2: return "Throughput Performance";
                case 3: return "Spin-Up Time";
                case 4: return "Start/Stop Count";
                case 5: return "Reallocated Sectors Count";
                case 7: return "Seek Error Rate";
                case 8: return "Seek Time Performance";
                case 9: return "Power-On Hours";
                case 10: return "Spin Retry Count";
                case 11: return "Calibration Retry Count";
                case 12: return "Power Cycle Count";
                case 169: return "Remaining Life Percentage";
                case 170: return "Available Reserved Space";
                case 171: return "Program Fail Count";
                case 172: return "Erase Fail Count";
                case 173: return "Wear Leveling Count";
                case 174: return "Unexpected Power Loss Count";
                case 175: return "Power Loss Protection Failure";
                case 177: return "Wear Leveling Count (SSD)";
                case 179: return "Used Reserved Block Count";
                case 180: return "Unused Reserved Block Count";
                case 181: return "Program Fail Count Total";
                case 182: return "Erase Fail Count Total";
                case 183: return "SATA Downshift / Runtime Bad Block";
                case 184: return "End-to-End Error";
                case 187: return "Reported Uncorrectable Errors";
                case 188: return "Command Timeout";
                case 190: return "Airflow Temperature";
                case 191: return "G-Sense Error Rate";
                case 192: return "Unsafe Shutdown / Retract Count";
                case 193: return "Load/Unload Cycle Count";
                case 194: return "Temperature";
                case 195: return "Hardware ECC Recovered";
                case 196: return "Reallocation Event Count";
                case 197: return "Current Pending Sector Count";
                case 198: return "Uncorrectable Sector Count";
                case 199: return "UltraDMA CRC Error Count";
                case 200: return "Multi-Zone Error Rate";
                case 202: return "Percent Lifetime Remaining";
                case 230: return "Drive Life Protection Status";
                case 231: return "SSD Life Left";
                case 232: return "Endurance Remaining";
                case 233: return "Media Wearout Indicator";
                case 234: return "Average / Max Erase Count";
                case 235: return "Good Block / POR Recovery Count";
                case 241: return "Total LBAs Written";
                case 242: return "Total LBAs Read";
                case 245: return "Remaining Life %";
                case 250: return "Read Error Retry Rate";
                default: return "Vendor Attribute (" + id + ")";
            }
        }

        private static long ReadSmartRawValue(byte[] data, int start)
        {
            long value = 0;
            for (int i = 0; i < 6 && start + i < data.Length; i++)
                value |= ((long)data[start + i]) << (i * 8);
            return value;
        }

        private static double ReadUInt128AsDouble(byte[] buf, int offset)
        {
            ulong low = BitConverter.ToUInt64(buf, offset);
            ulong high = BitConverter.ToUInt64(buf, offset + 8);
            return high * 18446744073709551616.0 + low;
        }

        private static long ReadUInt64Clamped(byte[] buf, int offset)
        {
            ulong val = BitConverter.ToUInt64(buf, offset);
            return val > long.MaxValue ? long.MaxValue : (long)val;
        }

        #endregion

        #region WMI Helpers & Matching

        private static ReliabilityData ReadReliabilityCounter(string deviceId, string objectId)
        {
            var data = new ReliabilityData();
            bool found = false;

            if (!string.IsNullOrEmpty(objectId))
            {
                string escaped = objectId.Replace("\\", "\\\\").Replace("'", "\\'");
                var assocList = QueryWmi(
                    "ASSOCIATORS OF {MSFT_PhysicalDisk.ObjectId='" + escaped + "'} WHERE AssocClass=MSFT_PhysicalDiskToStorageReliabilityCounter",
                    @"\\.\root\Microsoft\Windows\Storage");
                foreach (ManagementObject rel in assocList)
                {
                    PopulateReliabilityFromObj(rel, data);
                    found = true;
                }
            }

            if (!found && !string.IsNullOrEmpty(deviceId))
            {
                var relList = QueryWmi(
                    "SELECT Temperature, Wear, PowerOnHours, ReadErrorsTotal, WriteErrorsTotal, ReadErrorsUncorrected, WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter WHERE DeviceId = '" + deviceId + "'",
                    @"\\.\root\Microsoft\Windows\Storage");
                foreach (ManagementObject rel in relList)
                {
                    PopulateReliabilityFromObj(rel, data);
                    found = true;
                }
            }

            return found ? data : null;
        }

        private static void PopulateReliabilityFromObj(ManagementObject rel, ReliabilityData data)
        {
            int t = 0;
            if (int.TryParse(GetProp(rel, "Temperature"), out t) && t > 0 && t < 125)
                data.TemperatureC = t;

            long hrs = 0;
            if (long.TryParse(GetProp(rel, "PowerOnHours"), out hrs) && hrs > 0)
                data.PowerOnHours = hrs;

            int rErr = 0, wErr = 0;
            long rUnc = 0, wUnc = 0;
            int.TryParse(GetProp(rel, "ReadErrorsTotal"), out rErr);
            int.TryParse(GetProp(rel, "WriteErrorsTotal"), out wErr);
            long.TryParse(GetProp(rel, "ReadErrorsUncorrected"), out rUnc);
            long.TryParse(GetProp(rel, "WriteErrorsUncorrected"), out wUnc);
            data.ReadErrorsTotal = rErr;
            data.WriteErrorsTotal = wErr;
            data.ReadErrorsUncorrected = rUnc;
            data.WriteErrorsUncorrected = wUnc;

            string wearStr = GetProp(rel, "Wear");
            int wVal = -1;
            if (!string.IsNullOrEmpty(wearStr) && int.TryParse(wearStr, out wVal) && wVal >= 0 && wVal <= 100)
            {
                // Dikkat: Bazı Windows sürücüleri desteklemediği halde Wear=0 döner (sıcaklık ve saat de 0 ise sahte 0'dır).
                if (wVal > 0 || data.PowerOnHours > 0 || data.TemperatureC > 0)
                {
                    data.Wear = wVal;
                    data.HasReliableWear = true;
                }
            }
        }

        private static List<WmiSmartRaw> ReadWmiSmartAttributes()
        {
            var result = new List<WmiSmartRaw>();
            string[] wmiClasses = new string[] { "MSStorageDriver_FailurePredictData", "MSStorageDriver_ATAPortSMARTData" };

            foreach (string cls in wmiClasses)
            {
                foreach (ManagementObject data in QueryWmi("SELECT InstanceName, VendorSpecific FROM " + cls, @"\\.\root\wmi"))
                {
                    byte[] vendorSpecific = data["VendorSpecific"] as byte[];
                    if (vendorSpecific == null || vendorSpecific.Length < 362) continue;

                    result.Add(new WmiSmartRaw
                    {
                        InstanceName = GetProp(data, "InstanceName"),
                        VendorSpecific = vendorSpecific
                    });
                }
            }
            return result;
        }

        private static List<WmiSmartRaw> ReadWmiSmartThresholds()
        {
            var result = new List<WmiSmartRaw>();
            foreach (ManagementObject data in QueryWmi("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictThresholds", @"\\.\root\wmi"))
            {
                byte[] vendorSpecific = data["VendorSpecific"] as byte[];
                if (vendorSpecific == null || vendorSpecific.Length < 362) continue;
                result.Add(new WmiSmartRaw
                {
                    InstanceName = GetProp(data, "InstanceName"),
                    VendorSpecific = vendorSpecific
                });
            }
            return result;
        }

        private static AtaSmartData MatchWmiSmart(List<WmiSmartRaw> smartList, List<WmiSmartRaw> threshList, string pnpId, string model, string serial)
        {
            WmiSmartRaw matched = FindMatchingWmiInstance(smartList, pnpId, model, serial);
            if (matched == null) return null;

            WmiSmartRaw matchedThresh = FindMatchingWmiInstance(threshList, pnpId, model, serial);
            return ParseAtaSmartBytes(matched.VendorSpecific, matchedThresh != null ? matchedThresh.VendorSpecific : null, "WMI SMART");
        }

        private static WmiSmartRaw FindMatchingWmiInstance(List<WmiSmartRaw> list, string pnpId, string model, string serial)
        {
            if (list == null || list.Count == 0) return null;

            string normPnp = NormalizeInstanceId(pnpId);
            if (!string.IsNullOrEmpty(normPnp))
            {
                foreach (var item in list)
                {
                    string inst = NormalizeInstanceId(item.InstanceName);
                    if (inst.Equals(normPnp, StringComparison.OrdinalIgnoreCase) ||
                        inst.StartsWith(normPnp, StringComparison.OrdinalIgnoreCase) ||
                        normPnp.StartsWith(inst, StringComparison.OrdinalIgnoreCase))
                        return item;
                }
            }

            string cleanModel = Regex.Replace((model ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");
            if (cleanModel.Length >= 5)
            {
                foreach (var item in list)
                {
                    string cleanInst = Regex.Replace((item.InstanceName ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");
                    if (cleanInst.Contains(cleanModel))
                        return item;
                }
            }

            return null;
        }

        private static bool MatchPredictFail(List<PredictFailureInfo> list, string pnpId, string model)
        {
            if (list == null || list.Count == 0) return false;
            string normPnp = NormalizeInstanceId(pnpId);
            foreach (var item in list)
            {
                string inst = NormalizeInstanceId(item.InstanceName);
                if (!string.IsNullOrEmpty(normPnp) && !string.IsNullOrEmpty(inst))
                {
                    if (inst.Equals(normPnp, StringComparison.OrdinalIgnoreCase) || inst.StartsWith(normPnp, StringComparison.OrdinalIgnoreCase))
                        return item.PredictFailure;
                }
            }
            string cleanModel = Regex.Replace((model ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");
            if (cleanModel.Length >= 5)
            {
                foreach (var item in list)
                {
                    string cleanInst = Regex.Replace((item.InstanceName ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");
                    if (cleanInst.Contains(cleanModel))
                        return item.PredictFailure;
                }
            }
            return false;
        }

        private static string NormalizeInstanceId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // WMI InstanceName sonunda genelde "_0" bulunur
            return Regex.Replace(s.Trim(), @"_\d+$", "");
        }

        private static List<PredictFailureInfo> ReadPredictFailureFlags()
        {
            var result = new List<PredictFailureInfo>();
            foreach (ManagementObject status in QueryWmi("SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus", @"\\.\root\wmi"))
            {
                bool predictFailure = false;
                int numeric;
                string value = GetProp(status, "PredictFailure");
                if (!bool.TryParse(value, out predictFailure) && int.TryParse(value, out numeric))
                    predictFailure = numeric != 0;
                result.Add(new PredictFailureInfo
                {
                    InstanceName = GetProp(status, "InstanceName"),
                    PredictFailure = predictFailure
                });
            }
            return result;
        }

        private static List<Win32DriveInfo> LoadWin32Drives()
        {
            var list = new List<Win32DriveInfo>();
            foreach (ManagementObject d in QueryWmi("SELECT Index, Model, SerialNumber, FirmwareRevision, InterfaceType, PNPDeviceID, Status, Size, BytesPerSector FROM Win32_DiskDrive", @"\\.\root\cimv2"))
            {
                int idx = -1;
                int.TryParse(GetProp(d, "Index"), out idx);
                double sizeBytes = 0;
                double.TryParse(GetProp(d, "Size"), out sizeBytes);
                int bps = 0;
                int.TryParse(GetProp(d, "BytesPerSector"), out bps);

                list.Add(new Win32DriveInfo
                {
                    Index = idx,
                    Model = GetProp(d, "Model"),
                    SerialNumber = CleanSerial(GetProp(d, "SerialNumber")),
                    Firmware = GetProp(d, "FirmwareRevision"),
                    InterfaceType = GetProp(d, "InterfaceType"),
                    PnpDeviceId = GetProp(d, "PNPDeviceID"),
                    Status = GetProp(d, "Status"),
                    SizeGb = Math.Round(sizeBytes / (1024.0 * 1024 * 1024), 1),
                    BytesPerSector = bps
                });
            }
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        private static Win32DriveInfo FindWin32Drive(List<Win32DriveInfo> drives, int physIdx, string serial, string model)
        {
            foreach (var d in drives)
            {
                if (d.Index == physIdx) return d;
            }
            if (!string.IsNullOrEmpty(serial))
            {
                foreach (var d in drives)
                {
                    if (!string.IsNullOrEmpty(d.SerialNumber) && d.SerialNumber.Equals(serial, StringComparison.OrdinalIgnoreCase))
                        return d;
                }
            }
            if (!string.IsNullOrEmpty(model))
            {
                foreach (var d in drives)
                {
                    if (!string.IsNullOrEmpty(d.Model) && d.Model.IndexOf(model, StringComparison.OrdinalIgnoreCase) >= 0)
                        return d;
                }
            }
            return null;
        }

        private static Dictionary<int, MsftDiskInfo> LoadMsftDisks()
        {
            var map = new Dictionary<int, MsftDiskInfo>();
            foreach (ManagementObject d in QueryWmi("SELECT Number, PartitionStyle, IsBoot, IsSystem, LogicalSectorSize FROM MSFT_Disk", @"\\.\root\Microsoft\Windows\Storage"))
            {
                int num = -1;
                if (!int.TryParse(GetProp(d, "Number"), out num) || num < 0) continue;
                int ps = 0, secSz = 0;
                int.TryParse(GetProp(d, "PartitionStyle"), out ps);
                int.TryParse(GetProp(d, "LogicalSectorSize"), out secSz);
                bool isBoot = false, isSys = false;
                bool.TryParse(GetProp(d, "IsBoot"), out isBoot);
                bool.TryParse(GetProp(d, "IsSystem"), out isSys);
                string psStr = ps == 2 ? "GPT" : (ps == 1 ? "MBR" : "RAW");
                map[num] = new MsftDiskInfo
                {
                    PartitionStyle = psStr,
                    IsBoot = isBoot,
                    IsSystem = isSys,
                    LogicalSectorSize = secSz
                };
            }
            return map;
        }

        private static Dictionary<int, List<DiskVolumeInfo>> MapDiskVolumes()
        {
            var result = new Dictionary<int, List<DiskVolumeInfo>>();
            var logicalDetails = new Dictionary<string, DiskVolumeInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (ManagementObject ld in QueryWmi("SELECT DeviceID, VolumeName, FileSystem, Size, FreeSpace FROM Win32_LogicalDisk WHERE DriveType = 3 OR DriveType = 2", @"\\.\root\cimv2"))
            {
                string id = GetProp(ld, "DeviceID");
                if (string.IsNullOrEmpty(id)) continue;
                double totalB = 0, freeB = 0;
                double.TryParse(GetProp(ld, "Size"), out totalB);
                double.TryParse(GetProp(ld, "FreeSpace"), out freeB);

                double totalGb = Math.Round(totalB / (1024.0 * 1024 * 1024), 1);
                double freeGb = Math.Round(freeB / (1024.0 * 1024 * 1024), 1);
                int usedPct = totalB > 0 ? (int)Math.Round(((totalB - freeB) / totalB) * 100.0) : 0;

                logicalDetails[id] = new DiskVolumeInfo
                {
                    DriveLetter = id.ToUpperInvariant(),
                    Label = GetProp(ld, "VolumeName"),
                    FileSystem = GetProp(ld, "FileSystem"),
                    TotalGb = totalGb,
                    FreeGb = freeGb,
                    UsedPercent = Math.Max(0, Math.Min(100, usedPct))
                };
            }

            var partToLogical = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (ManagementObject rel in QueryWmi("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition", @"\\.\root\cimv2"))
            {
                string partRef = GetProp(rel, "Antecedent");
                string letter = ParseDriveLetter(GetProp(rel, "Dependent"));
                if (string.IsNullOrEmpty(partRef) || string.IsNullOrEmpty(letter)) continue;
                if (!partToLogical.ContainsKey(partRef)) partToLogical[partRef] = new List<string>();
                partToLogical[partRef].Add(letter);
            }

            foreach (ManagementObject relation in QueryWmi("SELECT Antecedent, Dependent FROM Win32_DiskDriveToDiskPartition", @"\\.\root\cimv2"))
            {
                int diskIndex = ParseDiskIndex(GetProp(relation, "Antecedent"));
                if (diskIndex < 0) continue;
                string partitionRef = GetProp(relation, "Dependent");
                if (!partToLogical.ContainsKey(partitionRef)) continue;

                foreach (string letter in partToLogical[partitionRef])
                {
                    if (!result.ContainsKey(diskIndex)) result[diskIndex] = new List<DiskVolumeInfo>();
                    DiskVolumeInfo info = logicalDetails.ContainsKey(letter)
                        ? logicalDetails[letter]
                        : new DiskVolumeInfo { DriveLetter = letter };

                    bool exists = false;
                    foreach (var existing in result[diskIndex])
                    {
                        if (existing.DriveLetter.Equals(info.DriveLetter, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    }
                    if (!exists) result[diskIndex].Add(info);
                }
            }

            return result;
        }

        private static string CleanSerial(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Trim().TrimEnd('.');
        }

        private static string InferMediaType(string model, int busType, int spindle)
        {
            if (busType == 17) return "SSD";
            if (spindle > 0) return "HDD";
            string m = (model ?? "").ToUpperInvariant();
            if (m.Contains("SSD") || m.Contains("NVME") || m.Contains("EVO") || m.Contains("PRO") || m.Contains("SN5") || m.Contains("SN7") || m.Contains("SN8") || m.Contains("KC3000") || m.Contains("EXCERIA"))
                return "SSD";
            return "Disk";
        }

        private static int ParseDiskIndex(string reference)
        {
            if (string.IsNullOrEmpty(reference)) return -1;
            int start = reference.IndexOf(".DeviceID=", StringComparison.OrdinalIgnoreCase);
            if (start < 0) return -1;
            string value = reference.Substring(start + 10).Trim().Trim('"');
            int index;
            if (int.TryParse(value.Replace("\\\\", ""), out index)) return index;
            return -1;
        }

        private static string ParseDriveLetter(string reference)
        {
            if (string.IsNullOrEmpty(reference)) return "";
            int quote = reference.IndexOf('"');
            if (quote >= 0)
            {
                int end = reference.IndexOf('"', quote + 1);
                if (end > quote)
                    return reference.Substring(quote + 1, end - quote - 1).ToUpperInvariant();
            }
            return "";
        }

        private static string ResolveBusType(int busType)
        {
            switch (busType)
            {
                case 7: return "USB";
                case 8: return "RAID";
                case 9: return "iSCSI";
                case 10: return "SAS";
                case 11: return "SATA";
                case 12: return "SD";
                case 13: return "MMC";
                case 14: return "Virtual";
                case 15: return "File Backed Virtual";
                case 16: return "Storage Spaces";
                case 17: return "NVMe";
                default: return busType == 0 ? "Unknown" : "Type " + busType;
            }
        }

        private static List<ManagementObject> QueryWmi(string query, string scopePath)
        {
            var list = new List<ManagementObject>();
            try
            {
                var scope = new ManagementScope(scopePath);
                scope.Connect();
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query)))
                {
                    foreach (ManagementObject obj in searcher.Get()) list.Add(obj);
                }
            }
            catch { }
            return list;
        }

        private static string GetProp(ManagementBaseObject obj, string prop)
        {
            try
            {
                object val = obj[prop];
                return val == null ? "" : val.ToString().Trim();
            }
            catch { return ""; }
        }

        #endregion

        #region Internal Models

        private sealed class Win32DriveInfo
        {
            public int Index { get; set; }
            public string Model { get; set; }
            public string SerialNumber { get; set; }
            public string Firmware { get; set; }
            public string InterfaceType { get; set; }
            public string PnpDeviceId { get; set; }
            public string Status { get; set; }
            public double SizeGb { get; set; }
            public int BytesPerSector { get; set; }
        }

        private sealed class MsftDiskInfo
        {
            public string PartitionStyle { get; set; }
            public bool IsBoot { get; set; }
            public bool IsSystem { get; set; }
            public int LogicalSectorSize { get; set; }
        }

        private sealed class ReliabilityData
        {
            public int TemperatureC { get; set; }
            public int Wear { get; set; }
            public bool HasReliableWear { get; set; }
            public long PowerOnHours { get; set; }
            public int ReadErrorsTotal { get; set; }
            public int WriteErrorsTotal { get; set; }
            public long ReadErrorsUncorrected { get; set; }
            public long WriteErrorsUncorrected { get; set; }
        }

        private sealed class NvmeSmartData
        {
            public int CriticalWarning { get; set; }
            public int TemperatureC { get; set; }
            public int AvailableSpare { get; set; }
            public int AvailableSpareThreshold { get; set; }
            public int PercentageUsed { get; set; }
            public double DataUnitsReadGb { get; set; }
            public double DataUnitsWrittenGb { get; set; }
            public long HostReadCommands { get; set; }
            public long HostWriteCommands { get; set; }
            public long ControllerBusyMinutes { get; set; }
            public long PowerCycles { get; set; }
            public long PowerOnHours { get; set; }
            public long UnsafeShutdowns { get; set; }
            public long MediaErrors { get; set; }
            public long ErrorInfoEntries { get; set; }
        }

        private sealed class AtaSmartData
        {
            public string MethodName { get; set; }
            public int TemperatureC { get; set; }
            public long PowerOnHours { get; set; }
            public long PowerCycles { get; set; }
            public long UnsafeShutdowns { get; set; }
            public double TotalWrittenGb { get; set; }
            public double TotalReadGb { get; set; }
            public int ReallocatedSectors { get; set; }
            public int PendingSectors { get; set; }
            public int UncorrectableSectors { get; set; }
            public int ReportedUncorrectable { get; set; }
            public int EndToEndErrors { get; set; }
            public int SpinRetryCount { get; set; }
            public int CrcErrors { get; set; }
            public bool AnyCriticalThresholdBreached { get; set; }
            public List<SmartAttributeItem> Attributes { get; set; }

            public AtaSmartData()
            {
                Attributes = new List<SmartAttributeItem>();
            }
        }

        private sealed class WmiSmartRaw
        {
            public string InstanceName { get; set; }
            public byte[] VendorSpecific { get; set; }
        }

        private sealed class PredictFailureInfo
        {
            public string InstanceName { get; set; }
            public bool PredictFailure { get; set; }
        }

        #endregion
    }
}
