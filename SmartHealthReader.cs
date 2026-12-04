using System;
using System.Collections.Generic;
using System.Management;

namespace W0ltSpecs
{
    public class DiskHealthResult
    {
        public string DeviceId { get; set; }
        public string Model { get; set; }
        public string MediaType { get; set; }
        public string BusType { get; set; }
        public double SizeGb { get; set; }
        public string Firmware { get; set; }
        public int HealthPercent { get; set; }
        public string HealthSource { get; set; }
        public string StatusLabel { get; set; }
        public int TemperatureC { get; set; }
        public long PowerOnHours { get; set; }
        public int ReallocatedSectors { get; set; }
        public int PendingSectors { get; set; }
        public int ReadErrors { get; set; }
        public int WriteErrors { get; set; }
        public bool PredictFailure { get; set; }
        public string DriveLetters { get; set; }
    }

    public static class SmartHealthReader
    {
        public static List<DiskHealthResult> ReadAllDisks()
        {
            var results = new List<DiskHealthResult>();

            var rawSmartList = ReadRawSmartAttributes();
            var predictFailList = ReadPredictFailureFlags();
            var diskLettersMap = MapDiskDriveLetters();

            var physicalDisks = QueryWmi(
                "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, Size, FirmwareVersion FROM MSFT_PhysicalDisk",
                @"\\.\root\Microsoft\Windows\Storage");

            if (physicalDisks.Count > 0)
            {
                for (int i = 0; i < physicalDisks.Count; i++)
                {
                    ManagementObject pd = physicalDisks[i];
                    string devId = GetProp(pd, "DeviceId");
                    string name = GetProp(pd, "FriendlyName");
                    string fw = GetProp(pd, "FirmwareVersion");

                    int mediaType = 0, busType = 0, healthStatus = 0;
                    int.TryParse(GetProp(pd, "MediaType"), out mediaType);
                    int.TryParse(GetProp(pd, "BusType"), out busType);
                    int.TryParse(GetProp(pd, "HealthStatus"), out healthStatus);

                    double sizeBytes = 0;
                    double.TryParse(GetProp(pd, "Size"), out sizeBytes);
                    double sizeGb = Math.Round(sizeBytes / (1024.0 * 1024 * 1024), 0);

                    string mediaStr = mediaType == 3 ? "HDD" : (mediaType == 4 ? "SSD" : (mediaType == 5 ? "SCM" : "Disk"));
                    string busStr = ResolveBusType(busType);

                    int tempC = 0, wear = -1, readErr = 0, writeErr = 0;
                    long powerHours = 0;

                    if (!string.IsNullOrEmpty(devId))
                    {
                        var relList = QueryWmi(
                            "SELECT Temperature, Wear, PowerOnHours, ReadErrorsTotal, WriteErrorsTotal FROM MSFT_StorageReliabilityCounter WHERE DeviceId = '" + devId + "'",
                            @"\\.\root\Microsoft\Windows\Storage");
                        foreach (ManagementObject rel in relList)
                        {
                            int.TryParse(GetProp(rel, "Temperature"), out tempC);
                            int wVal = -1;
                            if (int.TryParse(GetProp(rel, "Wear"), out wVal) && wVal >= 0 && wVal <= 100)
                                wear = wVal;
                            long.TryParse(GetProp(rel, "PowerOnHours"), out powerHours);
                            int.TryParse(GetProp(rel, "ReadErrorsTotal"), out readErr);
                            int.TryParse(GetProp(rel, "WriteErrorsTotal"), out writeErr);
                        }
                    }

                    RawSmartInfo raw = MatchRawSmartForDisk(rawSmartList, name, i);
                    bool predFail = MatchPredictFailForDisk(predictFailList, name, i);

                    if (raw != null)
                    {
                        if (tempC <= 0 && raw.TemperatureC > 0) tempC = raw.TemperatureC;
                        if (powerHours <= 0 && raw.PowerOnHours > 0) powerHours = raw.PowerOnHours;
                    }

                    int healthPct = 100;
                    string sourceNote = "CrystalDiskInfo / SMART";

                    if (wear >= 0 && wear <= 100)
                    {
                        healthPct = Math.Max(0, Math.Min(100, 100 - wear));
                        sourceNote = "CDI / NVMe Wear (" + wear + "% used)";
                    }
                    else if (raw != null && raw.SsdLifeLeftPercent >= 0 && raw.SsdLifeLeftPercent <= 100)
                    {
                        healthPct = raw.SsdLifeLeftPercent;
                        sourceNote = "CDI / SMART Life (" + raw.SourceAttr + ")";
                    }
                    else
                    {
                        int penalty = 0;
                        if (raw != null)
                        {
                            if (raw.ReallocatedSectors > 0)
                                penalty += Math.Min(65, 10 + raw.ReallocatedSectors * 2);

                            if (raw.PendingSectors > 0)
                                penalty += Math.Min(60, 15 + raw.PendingSectors * 4);

                            if (raw.UncorrectableSectors > 0)
                                penalty += Math.Min(60, 15 + raw.UncorrectableSectors * 4);

                            if (raw.SpinRetryCount > 0)
                                penalty += Math.Min(25, raw.SpinRetryCount * 5);

                            if (raw.CrcErrors > 10)
                                penalty += 5;

                            sourceNote = "SMART Sektör Analizi";
                        }

                        if (readErr > 0) penalty += Math.Min(20, readErr * 2);
                        if (writeErr > 0) penalty += Math.Min(20, writeErr * 2);
                        if (healthStatus == 1) penalty = Math.Max(penalty, 35);
                        if (healthStatus == 2 || predFail) penalty = Math.Max(penalty, 85);

                        healthPct = Math.Max(0, Math.Min(100, 100 - penalty));
                    }

                    string statusLabel;
                    if (healthPct >= 80 && !predFail && healthStatus == 0)
                        statusLabel = "İyi";
                    else if (healthPct >= 50 && !predFail)
                        statusLabel = "Orta / Dikkat";
                    else
                        statusLabel = "Kritik / Riskli (Yedek Alın!)";

                    string letters = "";
                    int idxNum = 0;
                    if (int.TryParse(devId, out idxNum) && diskLettersMap.ContainsKey(idxNum))
                        letters = string.Join(", ", diskLettersMap[idxNum]);
                    else if (diskLettersMap.ContainsKey(i))
                        letters = string.Join(", ", diskLettersMap[i]);

                    results.Add(new DiskHealthResult
                    {
                        DeviceId = devId,
                        Model = name,
                        MediaType = mediaStr,
                        BusType = busStr,
                        SizeGb = sizeGb,
                        Firmware = fw,
                        HealthPercent = healthPct,
                        HealthSource = sourceNote,
                        StatusLabel = statusLabel,
                        TemperatureC = tempC,
                        PowerOnHours = powerHours,
                        ReallocatedSectors = raw != null ? raw.ReallocatedSectors : 0,
                        PendingSectors = raw != null ? raw.PendingSectors : 0,
                        ReadErrors = readErr,
                        WriteErrors = writeErr,
                        PredictFailure = predFail,
                        DriveLetters = letters
                    });
                }
            }
            else
            {
                var drives = QueryWmi("SELECT Index, Model, Size, InterfaceType, Status FROM Win32_DiskDrive", @"\\.\root\cimv2");
                for (int i = 0; i < drives.Count; i++)
                {
                    ManagementObject d = drives[i];
                    string idxStr = GetProp(d, "Index");
                    string model = GetProp(d, "Model");
                    string iface = GetProp(d, "InterfaceType");
                    string status = GetProp(d, "Status");
                    double sizeBytes = 0;
                    double.TryParse(GetProp(d, "Size"), out sizeBytes);
                    double sizeGb = Math.Round(sizeBytes / (1024.0 * 1024 * 1024), 0);

                    bool isOk = status.Equals("OK", StringComparison.OrdinalIgnoreCase);
                    int pct = isOk ? 100 : 30;

                    string letters = "";
                    int dNum = 0;
                    if (int.TryParse(idxStr, out dNum) && diskLettersMap.ContainsKey(dNum))
                        letters = string.Join(", ", diskLettersMap[dNum]);

                    results.Add(new DiskHealthResult
                    {
                        DeviceId = idxStr,
                        Model = model,
                        MediaType = "Disk",
                        BusType = iface,
                        SizeGb = sizeGb,
                        HealthPercent = pct,
                        HealthSource = "WMI Status",
                        StatusLabel = isOk ? "İyi" : ("Uyarı (" + status + ")"),
                        DriveLetters = letters
                    });
                }
            }

            return results;
        }

        private static RawSmartInfo MatchRawSmartForDisk(List<RawSmartInfo> list, string diskName, int fallbackIdx)
        {
            if (list == null || list.Count == 0) return null;
            string cleanName = (diskName ?? "").ToUpperInvariant();
            foreach (var item in list)
            {
                string inst = (item.InstanceName ?? "").ToUpperInvariant();
                if (!string.IsNullOrEmpty(cleanName) && !string.IsNullOrEmpty(inst))
                {
                    if (inst.Contains(cleanName) || cleanName.Contains(inst))
                        return item;
                }
            }
            if (fallbackIdx >= 0 && fallbackIdx < list.Count)
                return list[fallbackIdx];
            return null;
        }

        private static bool MatchPredictFailForDisk(List<PredictFailureInfo> list, string diskName, int fallbackIdx)
        {
            if (list == null || list.Count == 0) return false;
            foreach (PredictFailureInfo item in list)
            {
                if (!string.IsNullOrEmpty(item.InstanceName) && !string.IsNullOrEmpty(diskName))
                {
                    string inst = item.InstanceName.ToUpperInvariant();
                    string name = diskName.ToUpperInvariant();
                    if (inst.Contains(name) || name.Contains(inst))
                        return item.PredictFailure;
                }
            }
            if (fallbackIdx >= 0 && fallbackIdx < list.Count)
                return list[fallbackIdx].PredictFailure;
            return false;
        }

        private static List<RawSmartInfo> ReadRawSmartAttributes()
        {
            var result = new List<RawSmartInfo>();
            foreach (ManagementObject data in QueryWmi("SELECT * FROM MSStorageDriver_ATAPortSMARTData", @"\\.\root\wmi"))
            {
                byte[] vendorSpecific = data["VendorSpecific"] as byte[];
                if (vendorSpecific == null || vendorSpecific.Length < 12) continue;
                var raw = new RawSmartInfo { InstanceName = GetProp(data, "InstanceName") };

                for (int offset = 2; offset + 11 < vendorSpecific.Length; offset += 12)
                {
                    int attributeId = vendorSpecific[offset];
                    if (attributeId == 0) continue;
                    long rawValue = ReadSmartRawValue(vendorSpecific, offset + 5);
                    int currentValue = vendorSpecific[offset + 3];
                    switch (attributeId)
                    {
                        case 5: raw.ReallocatedSectors = (int)Math.Min(int.MaxValue, rawValue); break;
                        case 9: raw.PowerOnHours = rawValue; break;
                        case 10: raw.SpinRetryCount = (int)Math.Min(int.MaxValue, rawValue); break;
                        case 183: raw.CrcErrors = (int)Math.Min(int.MaxValue, rawValue); break;
                        case 194:
                        case 190: raw.TemperatureC = (int)(rawValue & 0xff); break;
                        case 197: raw.PendingSectors = (int)Math.Min(int.MaxValue, rawValue); break;
                        case 198: raw.UncorrectableSectors = (int)Math.Min(int.MaxValue, rawValue); break;
                        case 202:
                        case 231:
                        case 173:
                            if (currentValue >= 0 && currentValue <= 100)
                            {
                                raw.SsdLifeLeftPercent = currentValue;
                                raw.SourceAttr = attributeId.ToString();
                            }
                            else if (rawValue >= 0 && rawValue <= 100)
                            {
                                raw.SsdLifeLeftPercent = (int)rawValue;
                                raw.SourceAttr = attributeId.ToString();
                            }
                            break;
                    }
                }
                result.Add(raw);
            }
            return result;
        }

        private static long ReadSmartRawValue(byte[] data, int start)
        {
            long value = 0;
            for (int i = 0; i < 6 && start + i < data.Length; i++)
                value |= ((long)data[start + i]) << (i * 8);
            return value;
        }

        private static List<PredictFailureInfo> ReadPredictFailureFlags()
        {
            var result = new List<PredictFailureInfo>();
            foreach (ManagementObject status in QueryWmi("SELECT * FROM MSStorageDriver_FailurePredictStatus", @"\\.\root\wmi"))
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

        private static Dictionary<int, List<string>> MapDiskDriveLetters()
        {
            var result = new Dictionary<int, List<string>>();
            foreach (ManagementObject relation in QueryWmi("SELECT * FROM Win32_DiskDriveToDiskPartition", @"\\.\root\cimv2"))
            {
                int diskIndex = ParseDiskIndex(GetProp(relation, "Antecedent"));
                if (diskIndex < 0) continue;
                string partitionRef = GetProp(relation, "Dependent");
                foreach (ManagementObject logicalRelation in QueryWmi("SELECT * FROM Win32_LogicalDiskToPartition", @"\\.\root\cimv2"))
                {
                    if (!GetProp(logicalRelation, "Antecedent").Equals(partitionRef, StringComparison.OrdinalIgnoreCase)) continue;
                    string driveLetter = ParseDriveLetter(GetProp(logicalRelation, "Dependent"));
                    if (string.IsNullOrEmpty(driveLetter)) continue;
                    if (!result.ContainsKey(diskIndex)) result[diskIndex] = new List<string>();
                    if (!result[diskIndex].Contains(driveLetter)) result[diskIndex].Add(driveLetter);
                }
            }
            return result;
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
                    return reference.Substring(quote + 1, end - quote - 1).ToUpperInvariant() + ":";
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

        private sealed class RawSmartInfo
        {
            public string InstanceName { get; set; }
            public int TemperatureC { get; set; }
            public long PowerOnHours { get; set; }
            public int ReallocatedSectors { get; set; }
            public int PendingSectors { get; set; }
            public int UncorrectableSectors { get; set; }
            public int SpinRetryCount { get; set; }
            public int CrcErrors { get; set; }
            public int SsdLifeLeftPercent { get; set; }
            public string SourceAttr { get; set; }

            public RawSmartInfo()
            {
                SsdLifeLeftPercent = -1;
                SourceAttr = "";
            }
        }

        private sealed class PredictFailureInfo
        {
            public string InstanceName { get; set; }
            public bool PredictFailure { get; set; }
        }
    }
}