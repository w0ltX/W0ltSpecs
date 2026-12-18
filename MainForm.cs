using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace W0ltSpecs
{
    public partial class MainForm : Form
    {
        private string _plainTextReport = string.Empty;
        private List<HardwareSection> _allSections = new List<HardwareSection>();
        private List<DiskHealthResult> _detectedDisks = new List<DiskHealthResult>();

        // 0 = Tum Diskler Ozeti, 1..N = Secili Disk Detayi
        private int _selectedDiskIndex = 0;
        private AppSettings _settings = new AppSettings();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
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

            public MEMORYSTATUSEX()
            {
                this.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFirmwareType(out int firmwareType);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsProcessorFeaturePresent(uint processorFeature);

        public MainForm()
        {
            InitializeComponent();
            this.DoubleBuffered = true;
            _settings = AppSettings.Load();
            ApplyTheme();
            BrandLogoGenerator.LoadLogoIntoPictureBox(pbOsLogo, "SYSTEM", "windows");
        }

        private async void MainForm_Shown(object sender, EventArgs e)
        {
            await LoadHardwareInfoAsync();
        }

        private async void btnRefresh_Click(object sender, EventArgs e)
        {
            await LoadHardwareInfoAsync();
        }

        private void btnCopy_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_plainTextReport)) return;

            Clipboard.SetText(_plainTextReport);
            SetStatus(T("● Kopyalandı", "● Copied"), Color.FromArgb(56, 189, 248));
        }

        private void btnExportTxt_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_plainTextReport)) return;

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = T("Metin Dosyası (*.txt)|*.txt", "Text File (*.txt)|*.txt");
                sfd.FileName = "W0ltSpecs_" + Environment.MachineName + ".txt";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, _plainTextReport, Encoding.UTF8);
                    SetStatus(T("✓ Kaydedildi", "✓ Saved"), Color.FromArgb(56, 189, 248));
                    MessageBox.Show(
                        T("Sistem özellikleri başarıyla kaydedildi.", "System specifications saved successfully."),
                        "W0ltSpecs", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private bool _isRendering;
        private int _lastGridClientWidth;

        private void flpCards_SizeChanged(object sender, EventArgs e)
        {
            if (_isRendering) return;

            if (IsGrid)
            {
                if (_allSections.Count > 0 && Math.Abs(flpCards.ClientSize.Width - _lastGridClientWidth) >= 8)
                {
                    RenderCardsAndReport();
                }
                return;
            }

            int targetWidth = GetCardWidth();
            foreach (Control ctrl in flpCards.Controls)
            {
                ctrl.Width = targetWidth;
            }
        }

        private int GetCardWidth()
        {
            int w = flpCards.ClientSize.Width - 44;
            return w < 400 ? 800 : w;
        }

        private void GetGridTileSize(out int tileW, out int tileH, out int gap)
        {
            gap = 12;
            int avail = Math.Max(340, flpCards.ClientSize.Width - 58);
            int cols = Math.Max(1, Math.Min(4, (avail + gap) / 336));
            tileW = Math.Max(300, (avail - (cols - 1) * gap) / cols);
            tileH = Math.Max(320, Math.Min(420, tileW));
        }

        private void SetStatus(string text, Color color)
        {
            lblStatusBadge.Text = text;
            lblStatusBadge.ForeColor = color;
        }

        private bool IsAdministrator()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        private void RestartAsAdministrator()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                Application.Exit();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    T("Yönetici olarak başlatılamadı: ", "Could not restart as administrator: ") + ex.Message,
                    "W0ltSpecs", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async Task LoadHardwareInfoAsync()
        {
            btnRefresh.Enabled = false;
            SetStatus(T("● Taranıyor...", "● Scanning..."), Color.FromArgb(250, 204, 21));

            foreach (Control existing in flpCards.Controls)
            {
                DetachPictureBoxImages(existing);
            }
            flpCards.Controls.Clear();

            List<DiskHealthResult> disksSnapshot = null;
            var sections = await Task.Run(() => CollectHardwareData(out disksSnapshot));

            _allSections = sections;
            _detectedDisks = disksSnapshot ?? new List<DiskHealthResult>();

            if (_selectedDiskIndex > _detectedDisks.Count)
                _selectedDiskIndex = 0;

            RenderCardsAndReport();

            SetStatus(T("● Hazır", "● Ready"), Color.FromArgb(74, 222, 128));
            btnRefresh.Enabled = true;
        }

        private void DetachPictureBoxImages(Control parent)
        {
            if (parent == null) return;
            foreach (Control child in parent.Controls)
            {
                PictureBox pb = child as PictureBox;
                if (pb != null)
                {
                    pb.Image = null;
                }
                if (child.HasChildren)
                {
                    DetachPictureBoxImages(child);
                }
            }
        }

        private void SelectDiskStep(int stepIndex)
        {
            if (stepIndex < 0) stepIndex = 0;
            if (stepIndex > _detectedDisks.Count) stepIndex = _detectedDisks.Count;
            _selectedDiskIndex = stepIndex;
            RenderCardsAndReport();
        }

        private void RenderCardsAndReport()
        {
            if (_isRendering) return;
            _isRendering = true;
            try
            {
                StringBuilder reportBuilder = new StringBuilder();
                reportBuilder.AppendLine("=== W0ltSpecs " + T("Detaylı Sistem Raporu", "Detailed System Report") + " ===");
                reportBuilder.AppendLine(T("Tarih", "Date") + ": " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                reportBuilder.AppendLine();

                flpCards.SuspendLayout();

                foreach (Control existing in flpCards.Controls)
                {
                    DetachPictureBoxImages(existing);
                }
                flpCards.Controls.Clear();

                if (IsGrid)
                {
                    flpCards.FlowDirection = FlowDirection.LeftToRight;
                    flpCards.WrapContents = true;
                    _lastGridClientWidth = flpCards.ClientSize.Width;
                }
                else
                {
                    flpCards.FlowDirection = FlowDirection.TopDown;
                    flpCards.WrapContents = false;
                }

                foreach (var sec in _allSections)
                {
                    if (sec.IsDiskSection)
                    {
                        HardwareSection activeDiskSection = BuildDiskStepSection(_selectedDiskIndex);
                        if (IsGrid)
                            AddGridTileCard(activeDiskSection, true, _selectedDiskIndex, _detectedDisks.Count);
                        else
                            AddDiskInteractiveCard(activeDiskSection, _selectedDiskIndex, _detectedDisks.Count);

                        reportBuilder.AppendLine("[" + activeDiskSection.Title + "]");
                        foreach (var row in activeDiskSection.Rows)
                        {
                            reportBuilder.AppendLine("  " + row.Key.PadRight(24) + ": " + row.Value);
                        }
                        if (_detectedDisks.Count > 0)
                        {
                            reportBuilder.AppendLine("  --- " + T("Tüm Fiziksel Diskler", "All Physical Disks") + " ---");
                            for (int i = 0; i < _detectedDisks.Count; i++)
                            {
                                var d = _detectedDisks[i];
                                string st = IsTr ? d.StatusLabelTr : d.StatusLabelEn;
                                reportBuilder.AppendLine(string.Format("  [{0}] {1} ({2} GB • {3}/{4}) -> %{5} {6} | {7}",
                                    i + 1, d.Model, d.SizeGb, d.MediaType, d.BusType, d.HealthPercent, st, d.HealthSource));
                            }
                        }
                        reportBuilder.AppendLine();
                    }
                    else
                    {
                        if (IsGrid)
                            AddGridTileCard(sec, false, 0, 0);
                        else
                            AddHardwareCard(sec.Title, sec.AccentColor, sec.CategoryKey, sec.BrandDetectText, sec.Rows);

                        reportBuilder.AppendLine("[" + sec.Title + "]");
                        foreach (var row in sec.Rows)
                        {
                            reportBuilder.AppendLine("  " + row.Key.PadRight(24) + ": " + row.Value);
                        }
                        reportBuilder.AppendLine();
                    }
                }

                flpCards.ResumeLayout();
                _plainTextReport = reportBuilder.ToString().Trim();
            }
            finally
            {
                _isRendering = false;
            }
        }

        private Color GetHealthColor(int healthPercent, string statusCode)
        {
            if (statusCode == "BAD" || healthPercent < 50)
                return Color.FromArgb(248, 113, 113);
            if (statusCode == "CAUTION" || healthPercent < 80)
                return Color.FromArgb(250, 204, 21);
            return Color.FromArgb(74, 222, 128);
        }

        private HardwareSection BuildDiskStepSection(int stepIndex)
        {
            Color accent = Color.FromArgb(244, 63, 94);
            var rows = new List<HardwareRow>();

            if (_detectedDisks.Count == 0)
            {
                rows.Add(new HardwareRow(T("Disk Durumu", "Disk Status"), T("Sistemde algılanan disk bulunamadı.", "No disks detected in the system.")));
                return new HardwareSection(T("DEPOLAMA & DİSK SAĞLIĞI (SMART %)", "STORAGE & DISK HEALTH (SMART %)"), accent, "DISK", "disk_generic", rows, true);
            }

            if (stepIndex == 0)
            {
                rows.Add(new HardwareRow(
                    T("Disk Adımları", "Drive Steps"),
                    T("Detay ve SMART tablosu için 1, 2, 3... butonlarına basın (Toplam " + _detectedDisks.Count + " disk)",
                      "Click 1, 2, 3... buttons for detailed SMART table (" + _detectedDisks.Count + " disks total)")));

                for (int i = 0; i < _detectedDisks.Count; i++)
                {
                    var d = _detectedDisks[i];
                    string roleTag = IsTr ? ((i + 1) + ". Disk") : ("Disk #" + (i + 1));
                    string partInfo = string.IsNullOrEmpty(d.DriveLetters) ? "" : ("  •  " + T("Birimler: ", "Volumes: ") + d.DriveLetters);
                    string tempInfo = d.TemperatureC > 0 ? ("  •  " + d.TemperatureC + " °C") : "";
                    string hoursInfo = d.PowerOnHours > 0 ? ("  •  " + d.PowerOnHours + T(" sa", " h")) : "";
                    string stLabel = IsTr ? d.StatusLabelTr : d.StatusLabelEn;
                    Color hColor = GetHealthColor(d.HealthPercent, d.StatusCode);

                    rows.Add(new HardwareRow(
                        "[" + (i + 1) + "] " + roleTag,
                        d.Model + " (" + FormatSizeGb(d.SizeGb) + " • " + d.MediaType + "/" + d.BusType + ")  •  "
                            + FormatHealthPercent(d.HealthPercent) + " " + stLabel + tempInfo + hoursInfo + partInfo,
                        hColor,
                        d.HealthPercent
                    ));
                }
                return new HardwareSection(
                    T("DEPOLAMA & DİSK SAĞLIĞI — TÜM DİSKLER (1 → 2 → 3...)", "STORAGE & DISK HEALTH — ALL DRIVES (1 → 2 → 3...)"),
                    accent, "DISK", _detectedDisks[0].Model, rows, true);
            }

            int idx = stepIndex - 1;
            var disk = _detectedDisks[idx];
            string stepTitleRole = IsTr ? (stepIndex + ". DİSK DETAYI") : ("DISK #" + stepIndex + " DETAILS");

            string fwPart = string.IsNullOrEmpty(disk.Firmware) ? "" : ("  •  FW: " + disk.Firmware);
            rows.Add(new HardwareRow(
                T("Disk Modeli", "Drive Model"),
                disk.Model + "  (" + FormatSizeGb(disk.SizeGb) + " • " + disk.MediaType + " / " + disk.BusType + ")" + fwPart));

            var specParts = new List<string>();
            if (!string.IsNullOrEmpty(disk.SerialNumber)) specParts.Add("SN: " + disk.SerialNumber);
            if (!string.IsNullOrEmpty(disk.PartitionStyle)) specParts.Add(T("Bölümleme: ", "Partition: ") + disk.PartitionStyle);
            if (disk.IsBootDisk || disk.IsSystemDisk) specParts.Add(T("Sistem / Boot Diski", "System / Boot Disk"));
            if (disk.BytesPerSector > 0) specParts.Add(disk.BytesPerSector + " B/Sektör");
            if (disk.SpindleSpeedRpm > 0) specParts.Add(disk.SpindleSpeedRpm + " RPM");
            if (!string.IsNullOrEmpty(disk.TrimStatus)) specParts.Add("TRIM: " + disk.TrimStatus);
            if (specParts.Count > 0)
                rows.Add(new HardwareRow(T("Kimlik & Özellik", "Identity & Spec"), string.Join("  •  ", specParts.ToArray())));

            Color barCol = GetHealthColor(disk.HealthPercent, disk.StatusCode);
            string statusStr = IsTr ? disk.StatusLabelTr : disk.StatusLabelEn;
            string summaryText = FormatHealthPercent(disk.HealthPercent) + " — " + statusStr + "  (" + disk.HealthSource + ")";
            rows.Add(new HardwareRow(T("Sağlık Durumu", "Health Status"), summaryText, barCol, disk.HealthPercent));

            var telemParts = new List<string>();
            if (disk.TemperatureC > 0) telemParts.Add(T("Sıcaklık: ", "Temp: ") + disk.TemperatureC + " °C");
            if (disk.PowerOnHours > 0)
            {
                long days = disk.PowerOnHours / 24;
                telemParts.Add(T("Çalışma: ", "Power-On: ") + disk.PowerOnHours.ToString("N0") + T(" saat (", " hrs (") + days + T(" gün)", " days)"));
            }
            if (disk.PowerCycles > 0) telemParts.Add(T("Açılış Sayısı: ", "Power Cycles: ") + disk.PowerCycles.ToString("N0"));
            if (disk.UnsafeShutdowns > 0) telemParts.Add(T("Ani Kapanma: ", "Unsafe Shutdowns: ") + disk.UnsafeShutdowns.ToString("N0"));
            if (disk.ControllerBusyMinutes > 0) telemParts.Add(T("Meşguliyet: ", "Busy: ") + disk.ControllerBusyMinutes.ToString("N0") + T(" dk", " min"));
            if (telemParts.Count > 0)
                rows.Add(new HardwareRow(T("Kullanım & Sıcaklık", "Telemetry"), string.Join("  •  ", telemParts.ToArray())));

            var ioParts = new List<string>();
            if (disk.TotalWrittenGb > 0) ioParts.Add(T("Toplam Yazılan: ", "Total Written: ") + FormatSizeGb(disk.TotalWrittenGb));
            if (disk.TotalReadGb > 0) ioParts.Add(T("Toplam Okunan: ", "Total Read: ") + FormatSizeGb(disk.TotalReadGb));
            if (disk.HostReadCommands > 0 || disk.HostWriteCommands > 0)
                ioParts.Add(T("Komut (O/Y): ", "Cmds (R/W): ") + FormatCompactCount(disk.HostReadCommands) + " / " + FormatCompactCount(disk.HostWriteCommands));
            if (disk.AvailableSparePct >= 0) ioParts.Add(T("Yedek Alan: ", "Available Spare: ") + "%" + disk.AvailableSparePct + (disk.AvailableSpareThresholdPct > 0 ? (" (Eşik %" + disk.AvailableSpareThresholdPct + ")") : ""));
            if (ioParts.Count > 0)
                rows.Add(new HardwareRow(T("Veri & Yedek Alan", "Data & Spare"), string.Join("  •  ", ioParts.ToArray())));

            string sectorsText = T("Yeniden Tahsis (05): ", "Reallocated (05): ") + disk.ReallocatedSectors
                + "  •  " + T("Bekleyen (C5): ", "Pending (C5): ") + disk.PendingSectors
                + "  •  " + T("Düzeltilemeyen (C6): ", "Uncorrectable (C6): ") + disk.UncorrectableSectors
                + "  •  " + T("CRC (C7): ", "CRC (C7): ") + disk.CrcErrors;
            if (disk.MediaErrors > 0 || disk.ReadErrors > 0 || disk.WriteErrors > 0)
            {
                sectorsText += "  •  " + T("Medya/IO Hatası: ", "Media/IO Err: ") + disk.MediaErrors + "/" + disk.ReadErrors + "/" + disk.WriteErrors;
            }
            rows.Add(new HardwareRow(T("SMART Sayaçları", "SMART Counters"), sectorsText));

            if (disk.Volumes != null && disk.Volumes.Count > 0)
            {
                foreach (var v in disk.Volumes)
                {
                    string lbl = string.IsNullOrEmpty(v.Label) ? T("Yerel Disk", "Local Disk") : v.Label;
                    string fs = string.IsNullOrEmpty(v.FileSystem) ? "" : (" [" + v.FileSystem + "]");
                    string volTxt = lbl + fs + "  •  " + T("Boş: ", "Free: ") + FormatSizeGb(v.FreeGb) + " / " + FormatSizeGb(v.TotalGb)
                        + "  (%" + v.UsedPercent + T(" dolu)", " used)");
                    Color volCol = v.UsedPercent >= 90 ? Color.FromArgb(248, 113, 113)
                        : (v.UsedPercent >= 75 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(56, 189, 248));
                    rows.Add(new HardwareRow(T("Birim ", "Volume ") + v.DriveLetter, volTxt, volCol, v.UsedPercent));
                }
            }

            if (disk.NeedsAdminForSmart && !IsAdministrator())
            {
                rows.Add(new HardwareRow(
                    T("SMART Erişim Notu", "SMART Access Note"),
                    T("Ham NVMe/SATA SMART verisi için yönetici izni gerekiyor. Yukarıdaki 'Yönetici Olarak Başlat' butonunu kullanabilirsiniz.",
                      "Administrator privileges are required for raw NVMe/SATA SMART data. Use the 'Run as Admin' button above."),
                    Color.FromArgb(250, 204, 21)));
            }

            return new HardwareSection(
                T("DEPOLAMA & DİSK SAĞLIĞI — ", "STORAGE & DISK HEALTH — ") + stepTitleRole + " [" + stepIndex + "/" + _detectedDisks.Count + "]",
                accent, "DISK", disk.Model, rows, true);
        }

        private string FormatHealthPercent(int pct)
        {
            return IsTr ? ("%" + pct) : (pct + "%");
        }

        private string FormatCompactCount(long count)
        {
            if (count >= 1000000000L) return (count / 1000000000.0).ToString("0.0", CultureInfo.InvariantCulture) + "B";
            if (count >= 1000000L) return (count / 1000000.0).ToString("0.0", CultureInfo.InvariantCulture) + "M";
            if (count >= 1000L) return (count / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "K";
            return count.ToString(CultureInfo.InvariantCulture);
        }

        private string FormatSizeGb(double gb)
        {
            if (gb >= 1000.0)
                return Math.Round(gb / 1024.0, 2).ToString("0.##", CultureInfo.InvariantCulture) + " TB (" + Math.Round(gb, 0) + " GB)";
            return Math.Round(gb, 1).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
        }

        private string GetProp(ManagementBaseObject obj, string prop)
        {
            try
            {
                object val = obj[prop];
                return val == null ? "" : val.ToString().Trim();
            }
            catch { return ""; }
        }

        private List<ManagementObject> QueryWmi(string query, string scopePath = @"\\.\root\cimv2")
        {
            var list = new List<ManagementObject>();
            try
            {
                ManagementScope scope = new ManagementScope(scopePath);
                scope.Connect();
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query)))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        list.Add(obj);
                    }
                }
            }
            catch { }
            return list;
        }

        private string GetRegistryValue(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = baseKey.OpenSubKey(subKey))
                {
                    if (key == null) return "";
                    object val = key.GetValue(valueName);
                    return val == null ? "" : val.ToString().Trim();
                }
            }
            catch { return ""; }
        }

        private long GetRegistryGpuInfo(string gpuName, out string biosString, out string chipType)
        {
            biosString = "";
            chipType = "";
            const string baseKeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

            try
            {
                using (var baseKey = Registry.LocalMachine.OpenSubKey(baseKeyPath))
                {
                    if (baseKey == null) return 0;

                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        using (var subKey = baseKey.OpenSubKey(subName))
                        {
                            if (subKey == null) continue;

                            string desc = subKey.GetValue("DriverDesc") as string;
                            if (string.IsNullOrWhiteSpace(desc)) continue;

                            if (!string.IsNullOrWhiteSpace(gpuName) &&
                                desc.IndexOf(gpuName.Trim(), StringComparison.OrdinalIgnoreCase) < 0 &&
                                gpuName.IndexOf(desc.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                continue;
                            }

                            biosString = (subKey.GetValue("HardwareInformation.BiosString") as string ?? "").Trim();
                            chipType = (subKey.GetValue("HardwareInformation.ChipType") as string ?? "").Trim();

                            object raw = subKey.GetValue("HardwareInformation.qwMemorySize");
                            if (raw != null)
                            {
                                try
                                {
                                    long bytes = Convert.ToInt64(raw);
                                    if (bytes > 0) return bytes;
                                }
                                catch (FormatException) { }
                                catch (InvalidCastException) { }
                                catch (OverflowException) { }
                            }
                        }
                    }
                }
            }
            catch (System.Security.SecurityException)
            {
                return 0;
            }
            catch (UnauthorizedAccessException)
            {
                return 0;
            }

            return 0;
        }

        private List<HardwareSection> CollectHardwareData(out List<DiskHealthResult> disksOut)
        {
            var result = new List<HardwareSection>();

            // =========================================================
            // 1. SİSTEM, GÜVENLİK & ANAKART
            // =========================================================
            var sysRows = new List<HardwareRow>();
            string osCaption = "Windows", osArch = "", osBuild = "", lastBootStr = "", installDateStr = "", procCount = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Caption, OSArchitecture, BuildNumber, LastBootUpTime, InstallDate, NumberOfProcesses FROM Win32_OperatingSystem"))
            {
                osCaption = GetProp(obj, "Caption");
                osArch = GetProp(obj, "OSArchitecture");
                osBuild = GetProp(obj, "BuildNumber");
                procCount = GetProp(obj, "NumberOfProcesses");
                string rawBoot = GetProp(obj, "LastBootUpTime");
                if (!string.IsNullOrEmpty(rawBoot))
                {
                    try
                    {
                        DateTime bootTime = ManagementDateTimeConverter.ToDateTime(rawBoot);
                        TimeSpan up = DateTime.Now - bootTime;
                        lastBootStr = (int)up.TotalDays + T(" gün ", "d ") + up.Hours + T(" saat ", "h ") + up.Minutes + T(" dk", "m")
                            + "  (" + T("Son Açılış: ", "Boot: ") + bootTime.ToString("dd.MM.yyyy HH:mm") + ")";
                    }
                    catch { }
                }
                string rawInst = GetProp(obj, "InstallDate");
                if (!string.IsNullOrEmpty(rawInst))
                {
                    try
                    {
                        installDateStr = ManagementDateTimeConverter.ToDateTime(rawInst).ToString("dd.MM.yyyy");
                    }
                    catch { }
                }
            }

            string displayVer = GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            if (string.IsNullOrEmpty(displayVer))
                displayVer = GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ReleaseId");
            string ubr = GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
            string fullBuild = string.IsNullOrEmpty(ubr) ? osBuild : (osBuild + "." + ubr);
            string verPart = string.IsNullOrEmpty(displayVer) ? "" : (displayVer + " • ");

            sysRows.Add(new HardwareRow(T("İşletim Sistemi", "Operating System"), osCaption + " (" + verPart + osArch + " • Build " + fullBuild + ")"));
            if (!string.IsNullOrEmpty(lastBootStr))
                sysRows.Add(new HardwareRow(T("Açık Kalma Süresi", "System Uptime"), lastBootStr));
            if (!string.IsNullOrEmpty(installDateStr))
                sysRows.Add(new HardwareRow(T("Kurulum Tarihi", "Install Date"), installDateStr));

            string sysMan = "", sysModel = "", sysSku = "", domain = "";
            bool hypervisorPresent = false;
            double totalRamBytes = 0;
            foreach (ManagementObject obj in QueryWmi("SELECT Manufacturer, Model, SystemSKUNumber, Domain, TotalPhysicalMemory, HypervisorPresent FROM Win32_ComputerSystem"))
            {
                sysMan = GetProp(obj, "Manufacturer");
                sysModel = GetProp(obj, "Model");
                sysSku = GetProp(obj, "SystemSKUNumber");
                domain = GetProp(obj, "Domain");
                double.TryParse(GetProp(obj, "TotalPhysicalMemory"), out totalRamBytes);
                bool.TryParse(GetProp(obj, "HypervisorPresent"), out hypervisorPresent);
            }
            string modelDisplay = (sysMan + " " + sysModel).Trim();
            string chassisType = DetectChassisType();
            if (!string.IsNullOrEmpty(chassisType)) modelDisplay += "  [" + chassisType + "]";
            if (!string.IsNullOrEmpty(sysSku) && !sysSku.Equals("Default string", StringComparison.OrdinalIgnoreCase))
                modelDisplay += "  •  SKU: " + sysSku;
            sysRows.Add(new HardwareRow(T("Sistem & Bilgisayar", "System & Host"), modelDisplay + "  •  " + Environment.MachineName + " (" + domain + ")"));
            if (!string.IsNullOrEmpty(procCount))
                sysRows.Add(new HardwareRow(T("Oturum & Süreçler", "Session & Processes"), T("Kullanıcı: ", "User: ") + Environment.UserName + "  •  " + T("Çalışan İşlem: ", "Processes: ") + procCount));

            this.Invoke((Action)(() =>
            {
                lblSubTitle.Text = Environment.MachineName + "  •  " + osCaption + (string.IsNullOrEmpty(displayVer) ? "" : " " + displayVer) + " (" + osArch + ")";
                BrandLogoGenerator.LoadLogoIntoPictureBox(pbOsLogo, "SYSTEM", osCaption);
            }));

            string mbFull = "", mbSerial = "", mbVer = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Manufacturer, Product, Version, SerialNumber FROM Win32_BaseBoard"))
            {
                string mbMan = GetProp(obj, "Manufacturer");
                string mbProd = GetProp(obj, "Product");
                mbVer = GetProp(obj, "Version");
                mbSerial = GetProp(obj, "SerialNumber");
                mbFull = (mbMan + " " + mbProd).Trim();
                string mbLine = mbFull;
                if (!string.IsNullOrEmpty(mbVer) && !mbVer.Equals("Default string", StringComparison.OrdinalIgnoreCase))
                    mbLine += " (" + mbVer + ")";
                if (!string.IsNullOrEmpty(mbSerial) && !mbSerial.Equals("Default string", StringComparison.OrdinalIgnoreCase))
                    mbLine += "  •  SN: " + mbSerial;
                sysRows.Add(new HardwareRow(T("Anakart", "Motherboard"), mbLine));
            }

            foreach (ManagementObject obj in QueryWmi("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
            {
                string biosMan = GetProp(obj, "Manufacturer");
                string bios = GetProp(obj, "SMBIOSBIOSVersion");
                string biosDateStr = "";
                string rawDate = GetProp(obj, "ReleaseDate");
                if (!string.IsNullOrEmpty(rawDate))
                {
                    try { biosDateStr = "  •  " + ManagementDateTimeConverter.ToDateTime(rawDate).ToString("dd.MM.yyyy"); } catch { }
                }
                sysRows.Add(new HardwareRow(T("BIOS Sürümü", "BIOS Version"), (string.IsNullOrEmpty(biosMan) ? "" : biosMan + " ") + (string.IsNullOrEmpty(bios) ? "-" : bios) + biosDateStr));
            }

            // Boot Mode (UEFI / Legacy), Secure Boot, TPM, Güç Planı
            string bootMode = DetectFirmwareMode();
            string secureBoot = DetectSecureBoot();
            string tpmInfo = DetectTpmStatus();
            string powerPlan = DetectActivePowerPlan();
            string secLine = T("Önyükleme: ", "Boot: ") + bootMode + "  •  Secure Boot: " + secureBoot + "  •  TPM: " + tpmInfo;
            sysRows.Add(new HardwareRow(T("Güvenlik & Firmware", "Security & Firmware"), secLine));
            string sysUuid = DetectSystemUuid();
            if (!string.IsNullOrEmpty(sysUuid))
                sysRows.Add(new HardwareRow("System UUID", sysUuid));
            string slotSummaryMb = DetectMotherboardSlotsSummary();
            if (!string.IsNullOrEmpty(slotSummaryMb))
                sysRows.Add(new HardwareRow(T("Genişleme Yuvaları", "Expansion Slots"), slotSummaryMb));
            if (!string.IsNullOrEmpty(powerPlan))
                sysRows.Add(new HardwareRow(T("Aktif Güç Planı", "Active Power Plan"), powerPlan));

            result.Add(new HardwareSection(T("SİSTEM, GÜVENLİK & ANAKART", "SYSTEM, SECURITY & MOTHERBOARD"), Color.FromArgb(56, 189, 248), "SYSTEM", mbFull + " " + sysMan + " " + sysModel, sysRows));

            // =========================================================
            // 2. İŞLEMCİ (CPU)
            // =========================================================
            var cpuRows = new List<HardwareRow>();
            string cpuDetect = "";
            string cacheDetail = ReadDetailedCacheHierarchy();
            foreach (ManagementObject obj in QueryWmi("SELECT Name, Manufacturer, Description, ProcessorId, SocketDesignation, Architecture, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed, ExtClock, CurrentVoltage, L2CacheSize, L3CacheSize, VirtualizationFirmwareEnabled, LoadPercentage FROM Win32_Processor"))
            {
                string name = GetProp(obj, "Name");
                string man = GetProp(obj, "Manufacturer");
                string desc = GetProp(obj, "Description");
                string procId = GetProp(obj, "ProcessorId");
                string socket = GetProp(obj, "SocketDesignation");
                string cores = GetProp(obj, "NumberOfCores");
                string threads = GetProp(obj, "NumberOfLogicalProcessors");
                string maxMhz = GetProp(obj, "MaxClockSpeed");
                string curMhz = GetProp(obj, "CurrentClockSpeed");
                string extMhz = GetProp(obj, "ExtClock");
                string l2 = GetProp(obj, "L2CacheSize");
                string l3 = GetProp(obj, "L3CacheSize");
                int archCode = 9, rawVolt = 0;
                int.TryParse(GetProp(obj, "Architecture"), out archCode);
                int.TryParse(GetProp(obj, "CurrentVoltage"), out rawVolt);
                bool virtEnabled = false;
                bool.TryParse(GetProp(obj, "VirtualizationFirmwareEnabled"), out virtEnabled);
                int cpuLoad = -1;
                int.TryParse(GetProp(obj, "LoadPercentage"), out cpuLoad);

                cpuDetect += " " + name + " " + man;
                cpuRows.Add(new HardwareRow(T("İşlemci Modeli", "Processor Model"), string.IsNullOrEmpty(name) ? "-" : name));

                string clockInfo = T("Taban: ", "Base: ") + maxMhz + " MHz";
                if (!string.IsNullOrEmpty(curMhz) && curMhz != "0")
                    clockInfo += "  •  " + T("Anlık: ", "Current: ") + curMhz + " MHz";
                if (!string.IsNullOrEmpty(extMhz) && extMhz != "0")
                    clockInfo += "  •  BCLK: " + extMhz + " MHz";
                if (rawVolt > 0)
                {
                    double v = rawVolt > 128 ? (rawVolt - 128) / 10.0 : rawVolt / 10.0;
                    if (v > 0.4 && v < 2.5) clockInfo += "  •  " + v.ToString("0.00", CultureInfo.InvariantCulture) + " V";
                }
                cpuRows.Add(new HardwareRow(
                    T("Çekirdek & Frekans", "Cores & Clocks"),
                    cores + T(" Çekirdek / ", " Cores / ") + threads + T(" İzlek  •  ", " Threads  •  ") + clockInfo));

                var archParts = new List<string>();
                if (!string.IsNullOrEmpty(socket)) archParts.Add(T("Soket: ", "Socket: ") + socket);
                archParts.Add(T("Mimari: ", "Arch: ") + ResolveCpuArch(archCode));
                if (!string.IsNullOrEmpty(desc)) archParts.Add(desc);
                if (!string.IsNullOrEmpty(procId)) archParts.Add("ID: " + procId);
                cpuRows.Add(new HardwareRow(T("Soket & Kimlik", "Socket & ID"), string.Join("  •  ", archParts.ToArray())));

                if (!string.IsNullOrEmpty(cacheDetail))
                {
                    cpuRows.Add(new HardwareRow(T("Önbellek Hiyerarşisi", "Cache Hierarchy"), cacheDetail));
                }
                else
                {
                    var fallbackCache = new List<string>();
                    int l2Kb = 0, l3Kb = 0;
                    if (int.TryParse(l2, out l2Kb) && l2Kb > 0)
                        fallbackCache.Add("L2: " + (l2Kb >= 1024 ? (Math.Round(l2Kb / 1024.0, 1) + " MB") : (l2Kb + " KB")));
                    if (int.TryParse(l3, out l3Kb) && l3Kb > 0)
                        fallbackCache.Add("L3: " + (l3Kb >= 1024 ? (Math.Round(l3Kb / 1024.0, 1) + " MB") : (l3Kb + " KB")));
                    if (fallbackCache.Count > 0)
                        cpuRows.Add(new HardwareRow(T("Önbellek", "Cache"), string.Join("  •  ", fallbackCache.ToArray())));
                }

                string isaList = DetectCpuInstructionSets();
                string virtStr = T("Sanallaştırma (VT-x/SVM): ", "Virtualization (VT-x/SVM): ") + (virtEnabled ? T("Açık", "Enabled") : T("Kapalı / Bilinmiyor", "Disabled / Unknown"))
                    + "  •  Hyper-V: " + (hypervisorPresent ? T("Aktif", "Active") : T("Pasif", "Inactive"));
                cpuRows.Add(new HardwareRow(T("Sanallaştırma", "Virtualization"), virtStr));
                if (!string.IsNullOrEmpty(isaList))
                    cpuRows.Add(new HardwareRow(T("Komut Setleri & Güvenlik", "ISA & Security"), isaList));

                if (cpuLoad >= 0 && cpuLoad <= 100)
                {
                    Color loadCol = cpuLoad >= 85 ? Color.FromArgb(248, 113, 113)
                        : (cpuLoad >= 60 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(74, 222, 128));
                    cpuRows.Add(new HardwareRow(T("Anlık CPU Yükü", "Live CPU Load"), FormatHealthPercent(cpuLoad), loadCol, cpuLoad));
                }
            }
            double acpiTemp = ReadAcpiCpuTemp();
            if (acpiTemp > 0)
                cpuRows.Add(new HardwareRow(T("ACPI Sıcaklık", "ACPI Thermal Zone"), acpiTemp.ToString("0.0", CultureInfo.InvariantCulture) + " °C"));

            result.Add(new HardwareSection(T("İŞLEMCİ (CPU)", "PROCESSOR (CPU)"), Color.FromArgb(245, 158, 11), "CPU", cpuDetect, cpuRows));

            // =========================================================
            // 3. EKRAN KARTI (GPU) & MONİTÖRLER
            // =========================================================
            var gpuRows = new List<HardwareRow>();
            string gpuDetect = "";
            int gpuIdx = 1;
            foreach (ManagementObject obj in QueryWmi("SELECT Name, AdapterCompatibility, VideoProcessor, AdapterDACType, AdapterRAM, DriverVersion, DriverDate, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, CurrentBitsPerPixel, PNPDeviceID FROM Win32_VideoController"))
            {
                string name = GetProp(obj, "Name");
                string compat = GetProp(obj, "AdapterCompatibility");
                string vproc = GetProp(obj, "VideoProcessor");
                string dac = GetProp(obj, "AdapterDACType");
                string drv = GetProp(obj, "DriverVersion");
                string rawDrvDate = GetProp(obj, "DriverDate");
                string resW = GetProp(obj, "CurrentHorizontalResolution");
                string resH = GetProp(obj, "CurrentVerticalResolution");
                string hz = GetProp(obj, "CurrentRefreshRate");
                string bpp = GetProp(obj, "CurrentBitsPerPixel");
                string pnp = GetProp(obj, "PNPDeviceID");

                string regBios = "", regChip = "";
                double vramBytes = GetRegistryGpuInfo(name, out regBios, out regChip);
                if (vramBytes <= 0)
                    double.TryParse(GetProp(obj, "AdapterRAM"), out vramBytes);
                string vramStr = vramBytes > 0 ? ("  •  VRAM: " + Math.Round(vramBytes / (1024.0 * 1024.0 * 1024.0), 1) + " GB") : "";

                if (name.ToLowerInvariant().Contains("nvidia") || name.ToLowerInvariant().Contains("geforce") || name.ToLowerInvariant().Contains("radeon"))
                    gpuDetect = name + " " + compat + " " + gpuDetect;
                else
                    gpuDetect += " " + name + " " + compat;

                gpuRows.Add(new HardwareRow("GPU #" + gpuIdx, (string.IsNullOrEmpty(name) ? "-" : name) + vramStr));

                string drvDateFmt = "";
                if (!string.IsNullOrEmpty(rawDrvDate) && rawDrvDate.Length >= 8)
                {
                    try { drvDateFmt = " (" + ManagementDateTimeConverter.ToDateTime(rawDrvDate).ToString("dd.MM.yyyy") + ")"; } catch { }
                }

                var extraParts = new List<string>();
                if (!string.IsNullOrEmpty(drv)) extraParts.Add(T("Sürücü: ", "Driver: ") + drv + drvDateFmt);
                if (!string.IsNullOrEmpty(regChip)) extraParts.Add(regChip);
                else if (!string.IsNullOrEmpty(vproc) && !vproc.Equals(name, StringComparison.OrdinalIgnoreCase)) extraParts.Add(vproc);
                if (!string.IsNullOrEmpty(regBios)) extraParts.Add("VBIOS: " + regBios);
                if (!string.IsNullOrEmpty(dac)) extraParts.Add("DAC: " + dac);
                if (extraParts.Count > 0)
                    gpuRows.Add(new HardwareRow(T("Sürücü & VBIOS", "Driver & VBIOS"), string.Join("  •  ", extraParts.ToArray())));

                if (!string.IsNullOrEmpty(resW) && !string.IsNullOrEmpty(resH))
                {
                    string modeStr = resW + "x" + resH + " @ " + hz + " Hz";
                    if (!string.IsNullOrEmpty(bpp)) modeStr += " (" + bpp + "-bit)";
                    string dpiStr = GetSystemDpiScaling();
                    if (!string.IsNullOrEmpty(dpiStr)) modeStr += "  •  " + T("Ölçek: ", "Scaling: ") + dpiStr;
                    if (!string.IsNullOrEmpty(pnp))
                    {
                        string venDev = ExtractPciVenDev(pnp);
                        if (!string.IsNullOrEmpty(venDev)) modeStr += "  •  " + venDev;
                    }
                    gpuRows.Add(new HardwareRow(T("Görüntü Modu", "Display Mode"), modeStr));
                }
                gpuIdx++;
            }

            List<string> monitors = ReadConnectedMonitors();
            for (int m = 0; m < monitors.Count; m++)
            {
                gpuRows.Add(new HardwareRow(T("Monitör #", "Monitor #") + (m + 1), monitors[m]));
            }

            result.Add(new HardwareSection(T("EKRAN KARTI (GPU) & MONİTÖR", "GRAPHICS CARD (GPU) & DISPLAY"), Color.FromArgb(168, 85, 247), "GPU", gpuDetect, gpuRows));

            // =========================================================
            // 4. BELLEK (RAM)
            // =========================================================
            var ramRows = new List<HardwareRow>();
            string ramDetect = "";
            double totalRamGb = Math.Round(totalRamBytes / (1024.0 * 1024 * 1024), 2);

            int totalSlots = 0;
            double maxCapacityGb = 0;
            foreach (ManagementObject obj in QueryWmi("SELECT MemoryDevices, MaxCapacity FROM Win32_PhysicalMemoryArray"))
            {
                int devCount = 0;
                int.TryParse(GetProp(obj, "MemoryDevices"), out devCount);
                totalSlots += devCount;
                double maxKb = 0;
                double.TryParse(GetProp(obj, "MaxCapacity"), out maxKb);
                maxCapacityGb += Math.Round(maxKb / (1024.0 * 1024.0), 0);
            }

            int usedSlots = 0;
            string detectedDdrType = T("Bilinmiyor", "Unknown");
            string detectedFormFactor = "";
            bool anyEcc = false;
            int slotIdx = 1;
            double sumStickGb = 0;
            int activeSpeedMhz = 0;

            var slotRows = new List<HardwareRow>();
            foreach (ManagementObject obj in QueryWmi("SELECT Capacity, Speed, ConfiguredClockSpeed, ConfiguredVoltage, DataWidth, TotalWidth, SMBIOSMemoryType, MemoryType, FormFactor, Manufacturer, PartNumber, SerialNumber, DeviceLocator FROM Win32_PhysicalMemory"))
            {
                usedSlots++;
                double capBytes = 0;
                double.TryParse(GetProp(obj, "Capacity"), out capBytes);
                double capGb = Math.Round(capBytes / (1024.0 * 1024 * 1024), 0);
                sumStickGb += capGb;

                string cfgSpeed = GetProp(obj, "ConfiguredClockSpeed");
                string ratedSpeed = GetProp(obj, "Speed");
                string speed = (!string.IsNullOrEmpty(cfgSpeed) && cfgSpeed != "0") ? cfgSpeed : ratedSpeed;
                int spdNum = 0;
                if (int.TryParse(speed, out spdNum) && spdNum > activeSpeedMhz) activeSpeedMhz = spdNum;

                string man = GetProp(obj, "Manufacturer");
                string part = GetProp(obj, "PartNumber");
                string serial = GetProp(obj, "SerialNumber");
                string locator = GetProp(obj, "DeviceLocator");

                int smbiosType = 0, memType = 0, formFactor = 0, cfgVoltMv = 0, dataW = 0, totalW = 0;
                int.TryParse(GetProp(obj, "SMBIOSMemoryType"), out smbiosType);
                int.TryParse(GetProp(obj, "MemoryType"), out memType);
                int.TryParse(GetProp(obj, "FormFactor"), out formFactor);
                int.TryParse(GetProp(obj, "ConfiguredVoltage"), out cfgVoltMv);
                int.TryParse(GetProp(obj, "DataWidth"), out dataW);
                int.TryParse(GetProp(obj, "TotalWidth"), out totalW);

                if (totalW > dataW && dataW > 0) anyEcc = true;

                string ddrStr = ResolveRamType(smbiosType, memType, speed, part);
                string ffStr = ResolveFormFactor(formFactor);
                if (detectedDdrType == T("Bilinmiyor", "Unknown") && ddrStr != "Unknown") detectedDdrType = ddrStr;
                if (string.IsNullOrEmpty(detectedFormFactor) && !string.IsNullOrEmpty(ffStr)) detectedFormFactor = ffStr;

                ramDetect += " " + man + " " + part;

                string slotLabel = string.IsNullOrEmpty(locator) ? ("Slot #" + slotIdx) : ("Slot #" + slotIdx + " (" + locator + ")");
                string speedDetail = speed + " MHz";
                if (!string.IsNullOrEmpty(ratedSpeed) && ratedSpeed != "0" && ratedSpeed != speed)
                    speedDetail += " (" + T("Etiket: ", "Rated: ") + ratedSpeed + " MHz)";

                string rowVal = capGb + " GB  •  " + ddrStr + " @ " + speedDetail;
                if (cfgVoltMv > 0) rowVal += "  •  " + (cfgVoltMv / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " V";
                if (!string.IsNullOrEmpty(ffStr)) rowVal += " (" + ffStr + ")";
                if (!string.IsNullOrEmpty(man) || !string.IsNullOrEmpty(part))
                    rowVal += "  •  " + (man + " " + part).Trim();
                if (!string.IsNullOrEmpty(serial) && !serial.Equals("00000000", StringComparison.OrdinalIgnoreCase))
                    rowVal += "  •  SN: " + serial;

                slotRows.Add(new HardwareRow(slotLabel, rowVal));
                slotIdx++;
            }

            if (sumStickGb <= 0) sumStickGb = totalRamGb;
            int channels = usedSlots >= 4 ? 4 : (usedSlots >= 2 ? 2 : 1);
            string channelMode = usedSlots >= 4 ? T("Quad / Çok Kanal", "Quad / Multi-Channel")
                : (usedSlots == 2 ? T("Dual Channel (Çift Kanal)", "Dual Channel")
                : (usedSlots == 1 ? T("Single Channel (Tek Kanal)", "Single Channel") : ""));

            string slotSummary = totalSlots > 0 ? (usedSlots + " / " + totalSlots + T(" Slot Dolu", " Slots Used")) : (usedSlots + T(" Modül Takılı", " Modules"));
            string ramSummary = sumStickGb + " GB (" + T("Kullanılabilir: ", "Usable: ") + totalRamGb + " GB)  •  " + detectedDdrType
                + (string.IsNullOrEmpty(detectedFormFactor) ? "" : " (" + detectedFormFactor + ")")
                + (anyEcc ? " [ECC]" : "")
                + "  •  " + slotSummary
                + (string.IsNullOrEmpty(channelMode) ? "" : "  •  " + channelMode)
                + (maxCapacityGb > 0 ? ("  •  Max: " + maxCapacityGb + " GB") : "");
            ramRows.Add(new HardwareRow(T("RAM Özeti", "Memory Summary"), ramSummary));

            if (activeSpeedMhz > 0)
            {
                double bandwidthGbs = Math.Round((activeSpeedMhz * 8.0 * channels) / 1000.0, 1);
                string profileHint = "";
                if (detectedDdrType == "DDR4" && activeSpeedMhz > 2666) profileHint = "XMP / DOCP " + T("Aktif", "Active");
                else if (detectedDdrType == "DDR5" && activeSpeedMhz > 4800) profileHint = "XMP / EXPO " + T("Aktif", "Active");
                else if (detectedDdrType == "DDR4" || detectedDdrType == "DDR5") profileHint = "JEDEC / " + T("Standart", "Standard");

                string perfLine = activeSpeedMhz + " MT/s  •  " + T("Teorik Bant Genişliği: ~", "Theoretical Bandwidth: ~") + bandwidthGbs.ToString("0.0", CultureInfo.InvariantCulture) + " GB/s";
                if (!string.IsNullOrEmpty(profileHint)) perfLine += "  •  " + profileHint;
                ramRows.Add(new HardwareRow(T("Hız & Bant Genişliği", "Speed & Bandwidth"), perfLine));
            }

            // Canlı Bellek & Sanal Bellek Kullanımı
            MEMORYSTATUSEX memStat = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(memStat))
            {
                double physTotal = Math.Round(memStat.ullTotalPhys / (1024.0 * 1024 * 1024), 1);
                double physAvail = Math.Round(memStat.ullAvailPhys / (1024.0 * 1024 * 1024), 1);
                double physUsed = Math.Round(Math.Max(0, physTotal - physAvail), 1);
                int memPct = (int)memStat.dwMemoryLoad;
                Color memCol = memPct >= 85 ? Color.FromArgb(248, 113, 113)
                    : (memPct >= 70 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(16, 185, 129));
                ramRows.Add(new HardwareRow(
                    T("Anlık Kullanım", "Live Usage"),
                    FormatHealthPercent(memPct) + "  •  " + physUsed + " / " + physTotal + " GB (" + T("Boş: ", "Free: ") + physAvail + " GB)",
                    memCol, memPct));

                double pageTotal = Math.Round(memStat.ullTotalPageFile / (1024.0 * 1024 * 1024), 1);
                double pageAvail = Math.Round(memStat.ullAvailPageFile / (1024.0 * 1024 * 1024), 1);
                double pageUsed = Math.Round(Math.Max(0, pageTotal - pageAvail), 1);
                string pfPath = DetectPageFileUsage();
                ramRows.Add(new HardwareRow(
                    T("Commit / Sanal Bellek", "Commit / Pagefile"),
                    pageUsed + " / " + pageTotal + " GB (" + T("Boş: ", "Free: ") + pageAvail + " GB)" + (string.IsNullOrEmpty(pfPath) ? "" : "  •  " + pfPath)));
            }

            ramRows.AddRange(slotRows);
            result.Add(new HardwareSection(T("BELLEK (RAM - ", "MEMORY (RAM - ") + detectedDdrType + ")", Color.FromArgb(16, 185, 129), "RAM", ramDetect, ramRows));

            // =========================================================
            // 5. DEPOLAMA & DİSK SAĞLIĞI
            // =========================================================
            disksOut = SmartHealthReader.ReadAllDisks();
            var diskRows = new List<HardwareRow>();
            string diskDetect = "";
            foreach (var d in disksOut)
            {
                diskDetect += " " + d.Model;
            }
            result.Add(new HardwareSection(T("DEPOLAMA & DİSK SAĞLIĞI (SMART %)", "STORAGE & DISK HEALTH (SMART %)"), Color.FromArgb(244, 63, 94), "DISK", diskDetect, diskRows, true));

            // =========================================================
            // 6. AĞ & BAĞLANTI (DETAYLI IP / GATEWAY / DNS / WI-FI)
            // =========================================================
            var netRows = new List<HardwareRow>();
            string netDetect = "";
            string wifiDetails = ReadActiveWifiSsidAndSignal();

            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface nic in nics)
                {
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    string descLower = (nic.Description ?? "").ToLowerInvariant();
                    if (descLower.Contains("virtual") || descLower.Contains("hyper-v") ||
                        descLower.Contains("wan miniport") || descLower.Contains("vmware") ||
                        descLower.Contains("tap-") || descLower.Contains("bluetooth"))
                    {
                        if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    }

                    bool isUp = nic.OperationalStatus == OperationalStatus.Up;
                    string mac = FormatMacAddress(nic.GetPhysicalAddress());
                    string typeLabel = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi"
                        : (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Ethernet" : nic.NetworkInterfaceType.ToString());
                    string spdStr = nic.Speed > 0 ? FormatLinkSpeed(nic.Speed) : (isUp ? T("Bağlı", "Connected") : T("Bağlı Değil", "Disconnected"));

                    netDetect += " " + nic.Description + " " + nic.Name;

                    string headerVal = nic.Description + " [" + typeLabel + "]  •  " + (isUp ? T("Aktif", "Up") : T("Pasif", "Down"))
                        + " (" + spdStr + ")" + (string.IsNullOrEmpty(mac) ? "" : "  •  MAC: " + mac);
                    Color nicColor = isUp ? Color.FromArgb(56, 189, 248) : Color.FromArgb(161, 161, 170);
                    netRows.Add(new HardwareRow(nic.Name, headerVal, nicColor));

                    if (isUp)
                    {
                        IPInterfaceProperties ipProps = nic.GetIPProperties();
                        var ipv4s = new List<string>();
                        var ipv6s = new List<string>();
                        foreach (UnicastIPAddressInformation ua in ipProps.UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                string mask = ua.IPv4Mask != null ? ("/" + ua.IPv4Mask.ToString()) : "";
                                ipv4s.Add(ua.Address.ToString() + mask);
                            }
                            else if (ua.Address.AddressFamily == AddressFamily.InterNetworkV6 && !ua.Address.IsIPv6LinkLocal)
                            {
                                ipv6s.Add(ua.Address.ToString());
                            }
                        }

                        var gateways = new List<string>();
                        foreach (GatewayIPAddressInformation gw in ipProps.GatewayAddresses)
                        {
                            if (gw.Address != null) gateways.Add(gw.Address.ToString());
                        }

                        var dnsList = new List<string>();
                        foreach (var dns in ipProps.DnsAddresses)
                        {
                            if (dns.AddressFamily == AddressFamily.InterNetwork || !dns.IsIPv6SiteLocal)
                                dnsList.Add(dns.ToString());
                        }

                        var netDetailParts = new List<string>();
                        if (ipv4s.Count > 0) netDetailParts.Add("IPv4: " + string.Join(", ", ipv4s.ToArray()));
                        if (gateways.Count > 0) netDetailParts.Add(T("Ağ Geçidi: ", "Gateway: ") + string.Join(", ", gateways.ToArray()));
                        if (dnsList.Count > 0) netDetailParts.Add("DNS: " + string.Join(", ", dnsList.ToArray()));
                        if (ipv6s.Count > 0) netDetailParts.Add("IPv6: " + ipv6s[0]);

                        try
                        {
                            IPv4InterfaceProperties v4Props = ipProps.GetIPv4Properties();
                            if (v4Props != null)
                            {
                                netDetailParts.Add("MTU: " + v4Props.Mtu);
                                netDetailParts.Add("DHCP: " + (v4Props.IsDhcpEnabled ? T("Açık", "On") : T("Sabit", "Static")));
                            }
                            if (ipProps.DhcpServerAddresses != null && ipProps.DhcpServerAddresses.Count > 0)
                                netDetailParts.Add("DHCP Srv: " + ipProps.DhcpServerAddresses[0].ToString());
                        }
                        catch { }

                        try
                        {
                            IPInterfaceStatistics stats = nic.GetIPStatistics();
                            double rxMb = stats.BytesReceived / (1024.0 * 1024.0);
                            double txMb = stats.BytesSent / (1024.0 * 1024.0);
                            netDetailParts.Add(T("Oturum Trafiği (İndir/Gönder): ", "Session (Rx/Tx): ") + FormatTrafficMb(rxMb) + " / " + FormatTrafficMb(txMb));
                        }
                        catch { }

                        if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && !string.IsNullOrEmpty(wifiDetails))
                            netDetailParts.Add(wifiDetails);

                        if (netDetailParts.Count > 0)
                            netRows.Add(new HardwareRow(T("  └ Ağ Detayı", "  └ IP Config"), string.Join("  •  ", netDetailParts.ToArray())));
                    }
                }

                try
                {
                    var ipGlobal = IPGlobalProperties.GetIPGlobalProperties();
                    int tcpActive = ipGlobal.GetActiveTcpConnections().Length;
                    int tcpListeners = ipGlobal.GetActiveTcpListeners().Length;
                    netRows.Add(new HardwareRow(
                        T("Soket Özeti", "Socket Summary"),
                        T("Aktif TCP Bağlantısı: ", "Active TCP Connections: ") + tcpActive + "  •  " + T("Dinlenen Port: ", "Listening Ports: ") + tcpListeners));
                }
                catch { }
            }
            catch { }

            if (netRows.Count > 0)
            {
                result.Add(new HardwareSection(T("AĞ & BAĞLANTI", "NETWORK & CONNECTIVITY"), Color.FromArgb(14, 165, 233), "NET", netDetect, netRows));
            }

            // =========================================================
            // 7. BATARYA & GÜÇ SAĞLIĞI (LAPTOP / UPS VARSA)
            // =========================================================
            var batRows = BuildBatteryRows();
            if (batRows.Count > 0)
            {
                result.Add(new HardwareSection(T("BATARYA & GÜÇ SAĞLIĞI", "BATTERY & POWER HEALTH"), Color.FromArgb(34, 197, 94), "BATTERY", sysMan + " " + sysModel, batRows));
            }

            // =========================================================
            // 8. SES, USB & ÇEVRE BİRİMLERİ
            // =========================================================
            string audioDetect = "";
            var periphRows = BuildAudioAndPeripheralsRows(out audioDetect);
            if (periphRows.Count > 0)
            {
                result.Add(new HardwareSection(T("SES, USB & ÇEVRE BİRİMLERİ", "AUDIO, USB & PERIPHERALS"), Color.FromArgb(236, 72, 153), "AUDIO", audioDetect, periphRows));
            }

            // =========================================================
            // 9. WINDOWS GÜVENLİK, LİSANS & YAZILIM ORTAMI
            // =========================================================
            var secRows = BuildSecurityAndEnvironmentRows();
            if (secRows.Count > 0)
            {
                result.Add(new HardwareSection(T("GÜVENLİK, LİSANS & ORTAM", "SECURITY, LICENSE & ENVIRONMENT"), Color.FromArgb(99, 102, 241), "SECURITY", "windows", secRows));
            }

            return result;
        }

        private string DetectSystemUuid()
        {
            foreach (ManagementObject obj in QueryWmi("SELECT UUID FROM Win32_ComputerSystemProduct"))
            {
                string uuid = GetProp(obj, "UUID");
                if (!string.IsNullOrEmpty(uuid) && !uuid.Equals("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", StringComparison.OrdinalIgnoreCase))
                    return uuid;
            }
            return "";
        }

        private string DetectChassisType()
        {
            foreach (ManagementObject obj in QueryWmi("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
            {
                ushort[] types = obj["ChassisTypes"] as ushort[];
                if (types == null || types.Length == 0) continue;
                switch (types[0])
                {
                    case 3:
                    case 4:
                    case 5:
                    case 6:
                    case 7:
                    case 15:
                    case 16: return T("Masaüstü (Desktop)", "Desktop");
                    case 8:
                    case 9:
                    case 10:
                    case 14: return T("Dizüstü (Laptop)", "Laptop");
                    case 13: return "All-in-One";
                    case 30:
                    case 31:
                    case 32: return T("Tablet / İkisi Bir Arada", "Tablet / Convertible");
                    case 35:
                    case 36: return "Mini PC";
                    case 17:
                    case 23: return T("Sunucu", "Server");
                }
            }
            return "";
        }

        private string DetectMotherboardSlotsSummary()
        {
            var slots = QueryWmi("SELECT SlotDesignation, CurrentUsage FROM Win32_SystemSlot");
            if (slots.Count == 0) return "";
            int total = 0, used = 0;
            var names = new List<string>();
            foreach (ManagementObject s in slots)
            {
                total++;
                int usage = 0;
                int.TryParse(GetProp(s, "CurrentUsage"), out usage);
                bool inUse = usage == 4; // 4 = In Use
                if (inUse) used++;
                string des = GetProp(s, "SlotDesignation");
                if (!string.IsNullOrEmpty(des) && names.Count < 6)
                    names.Add(des + (inUse ? "*" : ""));
            }
            return total + T(" Yuva (", " Slots (") + used + T(" Dolu): ", " In Use): ") + string.Join(", ", names.ToArray());
        }

        private string ReadDetailedCacheHierarchy()
        {
            int l1Inst = 0, l1Data = 0, l2 = 0, l3 = 0;
            foreach (ManagementObject c in QueryWmi("SELECT Level, CacheType, MaxCacheSize FROM Win32_CacheMemory"))
            {
                int lvl = 0, cType = 0, kb = 0;
                int.TryParse(GetProp(c, "Level"), out lvl);
                int.TryParse(GetProp(c, "CacheType"), out cType);
                int.TryParse(GetProp(c, "MaxCacheSize"), out kb);
                if (kb <= 0) continue;
                if (lvl == 3)
                {
                    if (cType == 3) l1Inst += kb;
                    else l1Data += kb;
                }
                else if (lvl == 4) l2 += kb;
                else if (lvl == 5) l3 += kb;
            }
            var parts = new List<string>();
            if (l1Data > 0 || l1Inst > 0)
            {
                int l1Total = l1Data + l1Inst;
                parts.Add("L1: " + l1Total + " KB" + (l1Data > 0 && l1Inst > 0 ? (" (" + l1Data + "D+" + l1Inst + "I)") : ""));
            }
            if (l2 > 0) parts.Add("L2: " + (l2 >= 1024 ? (Math.Round(l2 / 1024.0, 1).ToString("0.#", CultureInfo.InvariantCulture) + " MB") : (l2 + " KB")));
            if (l3 > 0) parts.Add("L3: " + (l3 >= 1024 ? (Math.Round(l3 / 1024.0, 1).ToString("0.#", CultureInfo.InvariantCulture) + " MB") : (l3 + " KB")));
            return string.Join("  •  ", parts.ToArray());
        }

        private string DetectCpuInstructionSets()
        {
            var flags = new List<string>();
            try
            {
                if (IsProcessorFeaturePresent(6)) flags.Add("SSE");
                if (IsProcessorFeaturePresent(10)) flags.Add("SSE2");
                if (IsProcessorFeaturePresent(13)) flags.Add("SSE3");
                if (IsProcessorFeaturePresent(36)) flags.Add("SSSE3");
                if (IsProcessorFeaturePresent(37)) flags.Add("SSE4.1");
                if (IsProcessorFeaturePresent(38)) flags.Add("SSE4.2");
                if (IsProcessorFeaturePresent(39)) flags.Add("AVX");
                if (IsProcessorFeaturePresent(40)) flags.Add("AVX2");
                if (IsProcessorFeaturePresent(41)) flags.Add("AVX-512F");
                if (IsProcessorFeaturePresent(12)) flags.Add("NX/DEP");
                if (IsProcessorFeaturePresent(20)) flags.Add("SLAT/EPT");
            }
            catch { }
            return string.Join(", ", flags.ToArray());
        }

        private string GetSystemDpiScaling()
        {
            try
            {
                using (Graphics g = this.CreateGraphics())
                {
                    int pct = (int)Math.Round((g.DpiX / 96.0) * 100.0);
                    return "%" + pct + " (" + (int)g.DpiX + " DPI)";
                }
            }
            catch { return ""; }
        }

        private string DetectPageFileUsage()
        {
            foreach (ManagementObject pf in QueryWmi("SELECT Name, AllocatedBaseSize, CurrentUsage FROM Win32_PageFileUsage"))
            {
                string name = GetProp(pf, "Name");
                int alloc = 0, used = 0;
                int.TryParse(GetProp(pf, "AllocatedBaseSize"), out alloc);
                int.TryParse(GetProp(pf, "CurrentUsage"), out used);
                if (!string.IsNullOrEmpty(name))
                    return name + " (" + used + "/" + alloc + " MB)";
            }
            return "";
        }

        private string FormatTrafficMb(double mb)
        {
            if (mb >= 1024.0) return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private List<HardwareRow> BuildBatteryRows()
        {
            var rows = new List<HardwareRow>();
            PowerStatus ps = SystemInformation.PowerStatus;
            if (ps.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery)
                return rows;

            var batteries = QueryWmi("SELECT Name, Chemistry, EstimatedChargeRemaining, EstimatedRunTime, BatteryStatus, DesignVoltage FROM Win32_Battery");
            if (batteries.Count == 0 && ps.BatteryChargeStatus == BatteryChargeStatus.Unknown)
                return rows;

            string batName = "", chem = "";
            int voltMv = 0, estMins = 0, chargePct = (int)Math.Round(ps.BatteryLifePercent * 100.0);
            foreach (ManagementObject b in batteries)
            {
                batName = GetProp(b, "Name");
                int ch = 0;
                int.TryParse(GetProp(b, "Chemistry"), out ch);
                chem = ResolveBatteryChemistry(ch);
                int.TryParse(GetProp(b, "DesignVoltage"), out voltMv);
                int.TryParse(GetProp(b, "EstimatedRunTime"), out estMins);
                int pctWmi = 0;
                if (int.TryParse(GetProp(b, "EstimatedChargeRemaining"), out pctWmi) && pctWmi > 0)
                    chargePct = pctWmi;
                break;
            }

            if (!string.IsNullOrEmpty(batName) || !string.IsNullOrEmpty(chem))
                rows.Add(new HardwareRow(T("Batarya Modeli", "Battery Model"), (string.IsNullOrEmpty(batName) ? T("Sistem Bataryası", "System Battery") : batName) + (string.IsNullOrEmpty(chem) ? "" : " (" + chem + ")")));

            string powerLine = ps.PowerLineStatus == PowerLineStatus.Online ? T("Şarjda / AC Bağlı", "Plugged In (AC)") : T("Pil Gücünde", "On Battery");
            if (estMins > 0 && estMins < 10000 && ps.PowerLineStatus != PowerLineStatus.Online)
                powerLine += "  •  " + T("Tahmini Süre: ", "Est. Time: ") + (estMins / 60) + T(" sa ", "h ") + (estMins % 60) + T(" dk", "m");
            if (voltMv > 0)
                powerLine += "  •  " + (voltMv / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " V";

            Color chargeCol = chargePct <= 20 ? Color.FromArgb(248, 113, 113)
                : (chargePct <= 50 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(74, 222, 128));
            rows.Add(new HardwareRow(T("Şarj Durumu", "Charge Level"), FormatHealthPercent(chargePct) + "  •  " + powerLine, chargeCol, chargePct));

            // WMI root\wmi BatteryStaticData / BatteryFullChargedCapacity / BatteryCycleCount / BatteryStatus
            long designCap = 0, fullCap = 0, cycleCount = 0;
            int rateMw = 0;
            foreach (ManagementObject s in QueryWmi("SELECT DesignedCapacity FROM BatteryStaticData", @"\\.\root\wmi"))
            {
                long.TryParse(GetProp(s, "DesignedCapacity"), out designCap);
                break;
            }
            foreach (ManagementObject f in QueryWmi("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", @"\\.\root\wmi"))
            {
                long.TryParse(GetProp(f, "FullChargedCapacity"), out fullCap);
                break;
            }
            foreach (ManagementObject c in QueryWmi("SELECT CycleCount FROM BatteryCycleCount", @"\\.\root\wmi"))
            {
                long.TryParse(GetProp(c, "CycleCount"), out cycleCount);
                break;
            }
            foreach (ManagementObject st in QueryWmi("SELECT ChargeRate, DischargeRate FROM BatteryStatus", @"\\.\root\wmi"))
            {
                int cr = 0, dr = 0;
                int.TryParse(GetProp(st, "ChargeRate"), out cr);
                int.TryParse(GetProp(st, "DischargeRate"), out dr);
                rateMw = cr > 0 ? cr : (dr > 0 ? -dr : 0);
                break;
            }

            if (designCap > 0 && fullCap > 0)
            {
                int healthPct = Math.Max(0, Math.Min(100, (int)Math.Round((fullCap * 100.0) / designCap)));
                int wearPct = Math.Max(0, 100 - healthPct);
                Color batHealthCol = healthPct >= 80 ? Color.FromArgb(74, 222, 128)
                    : (healthPct >= 50 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(248, 113, 113));

                string capText = FormatHealthPercent(healthPct) + "  (" + T("Aşınma: %", "Wear: ") + wearPct + (IsTr ? "" : "%") + ")  •  "
                    + T("Tam Şarj: ", "Full: ") + fullCap.ToString("N0") + " / " + T("Tasarım: ", "Design: ") + designCap.ToString("N0") + " mWh";
                rows.Add(new HardwareRow(T("Batarya Sağlığı", "Battery Health"), capText, batHealthCol, healthPct));
            }

            var extraBat = new List<string>();
            if (cycleCount > 0) extraBat.Add(T("Şarj Döngüsü: ", "Cycle Count: ") + cycleCount);
            if (rateMw != 0)
            {
                double watts = Math.Abs(rateMw) / 1000.0;
                extraBat.Add((rateMw > 0 ? T("Şarj Gücü: +", "Charge Rate: +") : T("Tüketim: -", "Discharge: -")) + watts.ToString("0.0", CultureInfo.InvariantCulture) + " W");
            }
            if (extraBat.Count > 0)
                rows.Add(new HardwareRow(T("Döngü & Güç Akışı", "Cycle & Rate"), string.Join("  •  ", extraBat.ToArray())));

            return rows;
        }

        private string ResolveBatteryChemistry(int code)
        {
            switch (code)
            {
                case 3: return "Lead Acid";
                case 4: return "NiCd";
                case 5: return "NiMH";
                case 6: return "Li-Ion";
                case 7: return "Zinc-Air";
                case 8: return "Li-Polymer";
                default: return "";
            }
        }

        private List<HardwareRow> BuildAudioAndPeripheralsRows(out string audioDetect)
        {
            var rows = new List<HardwareRow>();
            audioDetect = "";

            int audioIdx = 1;
            foreach (ManagementObject obj in QueryWmi("SELECT Name, Manufacturer, Status FROM Win32_SoundDevice"))
            {
                string name = GetProp(obj, "Name");
                string man = GetProp(obj, "Manufacturer");
                string st = GetProp(obj, "Status");
                if (string.IsNullOrEmpty(name)) continue;
                audioDetect += " " + name + " " + man;
                rows.Add(new HardwareRow(
                    T("Ses Aygıtı #", "Audio Device #") + audioIdx,
                    name + (string.IsNullOrEmpty(man) ? "" : "  •  " + man) + (string.IsNullOrEmpty(st) ? "" : " [" + st + "]")));
                audioIdx++;
            }

            var usbCtrls = new List<string>();
            foreach (ManagementObject obj in QueryWmi("SELECT Name FROM Win32_USBController"))
            {
                string name = GetProp(obj, "Name");
                if (!string.IsNullOrEmpty(name) && !usbCtrls.Contains(name))
                    usbCtrls.Add(name);
            }
            if (usbCtrls.Count > 0)
                rows.Add(new HardwareRow(T("USB Denetleyiciler", "USB Controllers"), string.Join("  •  ", usbCtrls.ToArray())));

            var usbDevices = new List<string>();
            foreach (ManagementObject obj in QueryWmi("SELECT Name, PNPClass FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB\\\\VID_%'"))
            {
                string name = GetProp(obj, "Name");
                if (string.IsNullOrEmpty(name)) continue;
                string upper = name.ToUpperInvariant();
                if (upper.Contains("ROOT HUB") || upper.Contains("KÖK HUB") || upper.Contains("COMPOSITE DEVICE") || upper.Contains("BİLEŞİK AYGIT"))
                    continue;
                if (!usbDevices.Contains(name))
                    usbDevices.Add(name);
            }
            if (usbDevices.Count > 0)
            {
                int showCount = Math.Min(usbDevices.Count, 10);
                var shown = new List<string>();
                for (int i = 0; i < showCount; i++) shown.Add(usbDevices[i]);
                string summary = string.Join("  •  ", shown.ToArray());
                if (usbDevices.Count > showCount) summary += "  (+" + (usbDevices.Count - showCount) + ")";
                rows.Add(new HardwareRow(T("Bağlı USB Cihazlar", "USB Devices (" + usbDevices.Count + ")"), summary));
            }

            foreach (ManagementObject obj in QueryWmi("SELECT Name FROM Win32_PointingDevice"))
            {
                string name = GetProp(obj, "Name");
                if (!string.IsNullOrEmpty(name))
                {
                    rows.Add(new HardwareRow(T("İşaretçi / Fare", "Mouse / Pointer"), name));
                    break;
                }
            }

            return rows;
        }

        private List<HardwareRow> BuildSecurityAndEnvironmentRows()
        {
            var rows = new List<HardwareRow>();

            // 1. Windows Lisans / Aktivasyon
            string licText = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Name, Description, LicenseStatus, PartialProductKey FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL AND ApplicationID = '55c92734-d682-4d71-983e-d6ec3f16059f'"))
            {
                int status = 0;
                int.TryParse(GetProp(obj, "LicenseStatus"), out status);
                string keyEnd = GetProp(obj, "PartialProductKey");
                string desc = GetProp(obj, "Description");
                string stStr = status == 1 ? T("Etkinleştirildi (Lisanslı)", "Activated (Licensed)")
                    : (status == 2 || status == 3 ? T("Deneme / Süre", "Grace Period") : T("Etkinleştirilmemiş", "Not Activated"));
                licText = stStr + (string.IsNullOrEmpty(keyEnd) ? "" : "  •  Key: *****-" + keyEnd);
                if (!string.IsNullOrEmpty(desc))
                {
                    if (desc.IndexOf("OEM", StringComparison.OrdinalIgnoreCase) >= 0) licText += " [OEM]";
                    else if (desc.IndexOf("RETAIL", StringComparison.OrdinalIgnoreCase) >= 0) licText += " [Retail]";
                    else if (desc.IndexOf("VOLUME", StringComparison.OrdinalIgnoreCase) >= 0) licText += " [Volume]";
                }
                break;
            }
            if (!string.IsNullOrEmpty(licText))
                rows.Add(new HardwareRow(T("Windows Lisansı", "Windows License"), licText));

            // 2. Antivirüs & Güvenlik Duvarı (root\SecurityCenter2)
            var avList = new List<string>();
            foreach (ManagementObject obj in QueryWmi("SELECT displayName, productState FROM AntiVirusProduct", @"\\.\root\SecurityCenter2"))
            {
                string avName = GetProp(obj, "displayName");
                uint state = 0;
                uint.TryParse(GetProp(obj, "productState"), out state);
                bool enabled = ((state >> 12) & 0xF) == 1;
                if (!string.IsNullOrEmpty(avName))
                    avList.Add(avName + " (" + (enabled ? T("Etkin", "Active") : T("Pasif", "Disabled")) + ")");
            }
            if (avList.Count > 0)
                rows.Add(new HardwareRow(T("Antivirüs / Defender", "Antivirus / Defender"), string.Join("  •  ", avList.ToArray())));

            // 3. BitLocker Durumu
            var blList = new List<string>();
            foreach (ManagementObject obj in QueryWmi("SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume", @"\\.\root\CIMV2\Security\MicrosoftVolumeEncryption"))
            {
                string dl = GetProp(obj, "DriveLetter");
                int prot = 0;
                int.TryParse(GetProp(obj, "ProtectionStatus"), out prot);
                if (!string.IsNullOrEmpty(dl))
                    blList.Add(dl + " " + (prot == 1 ? T("Şifreli", "Protected") : T("Açık/Şifresiz", "Off")));
            }
            if (blList.Count > 0)
                rows.Add(new HardwareRow("BitLocker", string.Join("  •  ", blList.ToArray())));

            // 4. UAC & Çekirdek Yalıtımı (HVCI)
            string uacVal = GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
            string hvciVal = GetRegistryValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
            string uacStr = uacVal == "1" ? T("Açık", "Enabled") : T("Kapalı", "Disabled");
            string hvciStr = hvciVal == "1" ? T("Açık", "Enabled") : T("Kapalı / Varsayılan", "Disabled / Default");
            rows.Add(new HardwareRow(T("Sistem Koruması", "System Protection"), "UAC: " + uacStr + "  •  " + T("Bellek Bütünlüğü (HVCI): ", "Memory Integrity (HVCI): ") + hvciStr));

            // 5. Başlangıç Uygulamaları & Çalışma Ortamı
            int startupCount = QueryWmi("SELECT Name FROM Win32_StartupCommand").Count;
            string adminStatus = IsAdministrator() ? T("Yönetici (Admin)", "Administrator") : T("Standart Kullanıcı", "Standard User");
            string dotNetVer = Environment.Version.ToString();
            string tzName = TimeZoneInfo.Local.StandardName;
            rows.Add(new HardwareRow(
                T("Ortam & Başlangıç", "Runtime & Startup"),
                T("Yetki: ", "Privilege: ") + adminStatus + "  •  " + T("Başlangıç Öğesi: ", "Startup Items: ") + startupCount + "  •  .NET " + dotNetVer + "  •  " + tzName));

            return rows;
        }

        private string DetectFirmwareMode()
        {
            try
            {
                int fwType;
                if (GetFirmwareType(out fwType))
                {
                    if (fwType == 2) return "UEFI";
                    if (fwType == 1) return "Legacy BIOS";
                }
            }
            catch { }
            string peFw = GetRegistryValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "PEFirmwareType");
            if (peFw == "2") return "UEFI";
            if (peFw == "1") return "Legacy BIOS";
            return T("Bilinmiyor", "Unknown");
        }

        private string DetectSecureBoot()
        {
            string val = GetRegistryValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
            if (val == "1") return T("Açık (Enabled)", "Enabled");
            if (val == "0") return T("Kapalı (Disabled)", "Disabled");
            return T("Desteklenmiyor / Bilinmiyor", "Unsupported / Unknown");
        }

        private string DetectTpmStatus()
        {
            foreach (ManagementObject obj in QueryWmi("SELECT IsActivated_InitialValue, IsEnabled_InitialValue, SpecVersion FROM Win32_Tpm", @"\\.\root\CIMV2\Security\MicrosoftTpm"))
            {
                string spec = GetProp(obj, "SpecVersion");
                bool enabled = false, activated = false;
                bool.TryParse(GetProp(obj, "IsEnabled_InitialValue"), out enabled);
                bool.TryParse(GetProp(obj, "IsActivated_InitialValue"), out activated);
                string shortVer = spec.Contains(",") ? spec.Split(',')[0].Trim() : spec;
                return (enabled && activated ? T("Aktif", "Active") : T("Pasif", "Inactive"))
                    + (string.IsNullOrEmpty(shortVer) ? "" : " (v" + shortVer + ")");
            }
            // WMI TPM izni yoksa Registry'den temel kontrol
            string tpmDrv = GetRegistryValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\TPM\WMI", "SpecVersion");
            if (!string.IsNullOrEmpty(tpmDrv)) return "v" + tpmDrv;
            return T("Bilinmiyor / Yok", "Unknown / None");
        }

        private string DetectActivePowerPlan()
        {
            foreach (ManagementObject obj in QueryWmi("SELECT ElementName FROM Win32_PowerPlan WHERE IsActive = True", @"\\.\root\cimv2\power"))
            {
                string name = GetProp(obj, "ElementName");
                if (!string.IsNullOrEmpty(name)) return name;
            }
            return "";
        }

        private double ReadAcpiCpuTemp()
        {
            foreach (ManagementObject obj in QueryWmi("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature", @"\\.\root\wmi"))
            {
                double raw = 0;
                if (double.TryParse(GetProp(obj, "CurrentTemperature"), out raw) && raw > 2732)
                {
                    double c = (raw / 10.0) - 273.15;
                    if (c > 10 && c < 115) return c;
                }
            }
            return 0;
        }

        private List<string> ReadConnectedMonitors()
        {
            var list = new List<string>();
            var wmiNames = new List<string>();
            var wmiInches = new List<string>();

            foreach (ManagementObject obj in QueryWmi("SELECT ManufacturerName, UserFriendlyName, YearOfManufacture FROM WmiMonitorID", @"\\.\root\wmi"))
            {
                string man = DecodeMonitorUshortArray(obj["ManufacturerName"] as ushort[]);
                string name = DecodeMonitorUshortArray(obj["UserFriendlyName"] as ushort[]);
                string yr = GetProp(obj, "YearOfManufacture");
                string full = (man + " " + name).Trim();
                if (!string.IsNullOrEmpty(yr) && yr != "0") full += " (" + yr + ")";
                if (!string.IsNullOrEmpty(full)) wmiNames.Add(full);
            }

            foreach (ManagementObject obj in QueryWmi("SELECT MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams", @"\\.\root\wmi"))
            {
                int wCm = 0, hCm = 0;
                int.TryParse(GetProp(obj, "MaxHorizontalImageSize"), out wCm);
                int.TryParse(GetProp(obj, "MaxVerticalImageSize"), out hCm);
                if (wCm > 0 && hCm > 0)
                {
                    double diagInch = Math.Sqrt(wCm * wCm + hCm * hCm) / 2.54;
                    wmiInches.Add(diagInch.ToString("0.0", CultureInfo.InvariantCulture) + "\" (" + wCm + "x" + hCm + " cm)");
                }
                else
                {
                    wmiInches.Add("");
                }
            }

            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen sc = screens[i];
                string monName = i < wmiNames.Count ? wmiNames[i] : T("Ekran ", "Display ") + (i + 1);
                string inchInfo = (i < wmiInches.Count && !string.IsNullOrEmpty(wmiInches[i])) ? ("  •  " + wmiInches[i]) : "";
                string prim = sc.Primary ? T(" [Birincil]", " [Primary]") : "";
                list.Add(monName + "  •  " + sc.Bounds.Width + "x" + sc.Bounds.Height + inchInfo + prim);
            }

            if (list.Count == 0 && wmiNames.Count > 0)
            {
                list.AddRange(wmiNames);
            }
            return list;
        }

        private string DecodeMonitorUshortArray(ushort[] arr)
        {
            if (arr == null || arr.Length == 0) return "";
            var sb = new StringBuilder();
            foreach (ushort c in arr)
            {
                if (c == 0) break;
                if (c >= 32 && c <= 126) sb.Append((char)c);
            }
            return sb.ToString().Trim();
        }

        private string ExtractPciVenDev(string pnpId)
        {
            if (string.IsNullOrEmpty(pnpId)) return "";
            int venIdx = pnpId.IndexOf("VEN_", StringComparison.OrdinalIgnoreCase);
            int devIdx = pnpId.IndexOf("DEV_", StringComparison.OrdinalIgnoreCase);
            if (venIdx >= 0 && devIdx >= 0 && venIdx + 8 <= pnpId.Length && devIdx + 8 <= pnpId.Length)
            {
                return pnpId.Substring(venIdx, 8) + " / " + pnpId.Substring(devIdx, 8);
            }
            return "";
        }

        private string FormatMacAddress(PhysicalAddress addr)
        {
            if (addr == null) return "";
            byte[] bytes = addr.GetAddressBytes();
            if (bytes == null || bytes.Length == 0) return "";
            var parts = new string[bytes.Length];
            for (int i = 0; i < bytes.Length; i++) parts[i] = bytes[i].ToString("X2");
            return string.Join(":", parts);
        }

        private string FormatLinkSpeed(long bps)
        {
            if (bps >= 1000000000L)
                return Math.Round(bps / 1000000000.0, 1).ToString("0.#", CultureInfo.InvariantCulture) + " Gbps";
            return Math.Round(bps / 1000000.0, 0).ToString("0", CultureInfo.InvariantCulture) + " Mbps";
        }

        private string ReadActiveWifiSsidAndSignal()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "netsh",
                    Arguments = "wlan show interfaces",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "";
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(1500);
                    string ssid = "", signal = "", radio = "", channel = "", rx = "", tx = "", auth = "";
                    foreach (string rawLine in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string line = rawLine.Trim();
                        int colon = line.IndexOf(':');
                        if (colon <= 0) continue;
                        string key = line.Substring(0, colon).Trim();
                        string val = line.Substring(colon + 1).Trim();

                        if (key.Equals("SSID", StringComparison.OrdinalIgnoreCase)) ssid = val;
                        else if (key.IndexOf("Signal", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Sinyal", StringComparison.OrdinalIgnoreCase) >= 0) signal = val;
                        else if (key.IndexOf("Radio", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Radyo", StringComparison.OrdinalIgnoreCase) >= 0) radio = val;
                        else if (key.IndexOf("Channel", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Kanal", StringComparison.OrdinalIgnoreCase) >= 0) channel = val;
                        else if (key.IndexOf("Receive rate", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Alma", StringComparison.OrdinalIgnoreCase) >= 0) rx = val;
                        else if (key.IndexOf("Transmit rate", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("İletim", StringComparison.OrdinalIgnoreCase) >= 0) tx = val;
                        else if (key.IndexOf("Authentication", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Kimlik", StringComparison.OrdinalIgnoreCase) >= 0) auth = val;
                    }
                    if (!string.IsNullOrEmpty(ssid))
                    {
                        var wp = new List<string>();
                        wp.Add("Wi-Fi: " + ssid + (string.IsNullOrEmpty(signal) ? "" : " (" + signal + ")"));
                        if (!string.IsNullOrEmpty(radio)) wp.Add(radio);
                        if (!string.IsNullOrEmpty(channel)) wp.Add("Ch " + channel);
                        if (!string.IsNullOrEmpty(rx) && !string.IsNullOrEmpty(tx)) wp.Add("Rx/Tx: " + rx + "/" + tx + " Mbps");
                        if (!string.IsNullOrEmpty(auth)) wp.Add(auth);
                        return string.Join(" • ", wp.ToArray());
                    }
                }
            }
            catch { }
            return "";
        }

        private string ResolveCpuArch(int arch)
        {
            switch (arch)
            {
                case 0: return "x86";
                case 5: return "ARM";
                case 9: return "x64 (AMD64)";
                case 12: return "ARM64";
                default: return "Arch " + arch;
            }
        }

        private string ResolveRamType(int smbiosType, int memType, string speedStr, string partNumber)
        {
            switch (smbiosType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 34: return "DDR5";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 35: return "LPDDR5";
            }
            switch (memType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
            }

            string p = (partNumber ?? "").ToUpperInvariant();
            if (p.StartsWith("F5-") || p.StartsWith("KF5") || (p.StartsWith("CMK") && p.Contains("5"))) return "DDR5";
            if (p.StartsWith("F4-") || p.StartsWith("KF4")) return "DDR4";

            int mhz = 0;
            if (int.TryParse(speedStr, out mhz))
            {
                if (mhz >= 4400) return "DDR5";
                if (mhz >= 2133) return "DDR4";
                if (mhz >= 800) return "DDR3";
                if (mhz >= 400) return "DDR2";
            }
            return "Unknown";
        }

        private string ResolveFormFactor(int formFactor)
        {
            switch (formFactor)
            {
                case 8: return T("DIMM (Masaüstü)", "DIMM (Desktop)");
                case 12: return T("SODIMM (Laptop)", "SODIMM (Laptop)");
                default: return "";
            }
        }

        private FlowLayoutPanel BuildDiskNavBar(int width, int height, int currentStep, int totalDisks)
        {
            FlowLayoutPanel navBar = new FlowLayoutPanel
            {
                Size = new Size(width, height),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent
            };

            Color inactiveBg = IsDark ? Color.FromArgb(39, 39, 48) : Color.FromArgb(226, 232, 240);
            Color emptyBg = IsDark ? Color.FromArgb(28, 28, 34) : Color.FromArgb(241, 245, 249);
            Color inactiveFg = IsDark ? Color.White : Color.FromArgb(15, 23, 42);

            Button btnAll = CreateStepButton(T("Tümü", "All"), currentStep == 0, currentStep == 0 ? Color.FromArgb(225, 29, 72) : inactiveBg, () => SelectDiskStep(0));
            if (currentStep != 0) btnAll.ForeColor = inactiveFg;
            navBar.Controls.Add(btnAll);

            int buttonCount = Math.Max(totalDisks, 5);
            for (int n = 1; n <= buttonCount; n++)
            {
                int targetNum = n;
                bool exists = n <= totalDisks;
                bool isActive = currentStep == targetNum;
                string btnLabel = n.ToString();

                Color btnColor = isActive
                    ? Color.FromArgb(225, 29, 72)
                    : (exists ? inactiveBg : emptyBg);

                Button b = CreateStepButton(btnLabel, isActive, btnColor, () =>
                {
                    if (exists)
                        SelectDiskStep(targetNum);
                });
                b.Enabled = exists;
                if (!exists)
                    b.ForeColor = Color.FromArgb(113, 113, 122);
                else if (!isActive)
                    b.ForeColor = inactiveFg;

                navBar.Controls.Add(b);
            }

            if (totalDisks > 0)
            {
                Button btnNext = CreateStepButton(T("Sonraki →", "Next →"), false, Color.FromArgb(2, 132, 199), () =>
                {
                    int next = currentStep + 1;
                    if (next > totalDisks) next = 1;
                    SelectDiskStep(next);
                });
                navBar.Controls.Add(btnNext);

                if (currentStep >= 1 && currentStep <= totalDisks)
                {
                    DiskHealthResult selectedDisk = _detectedDisks[currentStep - 1];
                    if (selectedDisk.Attributes != null && selectedDisk.Attributes.Count > 0)
                    {
                        Button btnSmartTable = CreateStepButton(T("SMART Tablosu", "SMART Table"), false, Color.FromArgb(16, 185, 129), () =>
                        {
                            using (var dlg = new SmartDetailsForm(selectedDisk, IsTr, IsDark))
                            {
                                dlg.ShowDialog(this);
                            }
                        });
                        navBar.Controls.Add(btnSmartTable);
                    }
                }
            }

            bool anyNeedsAdmin = false;
            foreach (var d in _detectedDisks)
            {
                if (d.NeedsAdminForSmart) { anyNeedsAdmin = true; break; }
            }
            if (anyNeedsAdmin && !IsAdministrator())
            {
                Button btnAdmin = CreateStepButton(T("Yönetici Olarak Başlat", "Run as Admin"), false, Color.FromArgb(217, 119, 6), () => RestartAsAdministrator());
                navBar.Controls.Add(btnAdmin);
            }

            return navBar;
        }

        private void AddGridTileCard(HardwareSection sec, bool isDiskCard, int currentStep, int totalDisks)
        {
            int tileW, tileH, gap;
            GetGridTileSize(out tileW, out tileH, out gap);
            Color cardBg = IsDark ? Color.FromArgb(24, 24, 30) : Color.White;
            Color borderCol = IsDark ? Color.FromArgb(42, 42, 54) : Color.FromArgb(226, 232, 240);

            Panel card = new Panel
            {
                Size = new Size(tileW, tileH),
                BackColor = cardBg,
                Margin = new Padding(0, 0, gap, gap)
            };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(borderCol, 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                }
            };

            Panel topStrip = new Panel
            {
                BackColor = sec.AccentColor,
                Height = 4,
                Dock = DockStyle.Top
            };
            card.Controls.Add(topStrip);

            PictureBox pbLogo = new PictureBox
            {
                Size = new Size(44, 44),
                Location = new Point(14, 14),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            BrandLogoGenerator.LoadLogoIntoPictureBox(pbLogo, sec.CategoryKey, sec.BrandDetectText);
            card.Controls.Add(pbLogo);

            Label lblTitle = new Label
            {
                Text = sec.Title,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = sec.AccentColor,
                Location = new Point(66, 15),
                Size = new Size(tileW - 78, 42),
                AutoSize = false
            };
            card.Controls.Add(lblTitle);

            int rowsTop = 64;
            if (isDiskCard)
            {
                FlowLayoutPanel navBar = BuildDiskNavBar(tileW - 24, 32, currentStep, totalDisks);
                int navH = Math.Max(32, navBar.GetPreferredSize(new Size(tileW - 24, 0)).Height);
                navBar.Size = new Size(tileW - 24, navH);
                navBar.Location = new Point(12, 62);
                card.Controls.Add(navBar);
                rowsTop = 62 + navH + 4;
            }

            Panel pnlRows = new Panel
            {
                Location = new Point(4, rowsTop),
                Size = new Size(tileW - 8, Math.Max(80, tileH - rowsTop - 6)),
                AutoScroll = true,
                BackColor = cardBg
            };

            int innerW = tileW - 34;
            int keyW = 112;
            int valX = 124;
            int valMaxW = Math.Max(110, innerW - valX);
            int yPos = 4;

            foreach (var row in sec.Rows)
            {
                Label lblKey = new Label
                {
                    Text = row.Key,
                    Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                    ForeColor = IsDark ? Color.FromArgb(161, 161, 170) : Color.FromArgb(100, 116, 139),
                    Location = new Point(8, yPos),
                    Size = new Size(keyW, 34),
                    AutoSize = false
                };
                pnlRows.Controls.Add(lblKey);

                if (row.HealthPercent >= 0)
                {
                    Panel healthBar = CreateHealthBarPanel(row.HealthPercent, row.ValueColor);
                    healthBar.Size = new Size(84, 13);
                    healthBar.Location = new Point(valX, yPos + 2);
                    pnlRows.Controls.Add(healthBar);

                    Label lblVal = new Label
                    {
                        Text = row.Value,
                        Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                        ForeColor = row.IsHighlighted ? row.ValueColor : (IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42)),
                        Location = new Point(valX, yPos + 18),
                        AutoSize = true,
                        MaximumSize = new Size(valMaxW, 0)
                    };
                    pnlRows.Controls.Add(lblVal);

                    yPos += Math.Max(36, 18 + lblVal.PreferredHeight + 6);
                }
                else
                {
                    Label lblVal = new Label
                    {
                        Text = row.Value,
                        Font = new Font("Segoe UI", 8.5F, row.IsHighlighted ? FontStyle.Bold : FontStyle.Regular),
                        ForeColor = row.IsHighlighted ? row.ValueColor : (IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42)),
                        Location = new Point(valX, yPos - 1),
                        AutoSize = true,
                        MaximumSize = new Size(valMaxW, 0)
                    };
                    pnlRows.Controls.Add(lblVal);

                    yPos += Math.Max(22, lblVal.PreferredHeight + 7);
                }
            }

            card.Controls.Add(pnlRows);
            flpCards.Controls.Add(card);
        }

        private void AddDiskInteractiveCard(HardwareSection sec, int currentStep, int totalDisks)
        {
            int cardWidth = GetCardWidth();

            Panel card = new Panel
            {
                Width = cardWidth,
                BackColor = IsDark ? Color.FromArgb(24, 24, 30) : Color.White,
                Margin = new Padding(0, 0, 0, 12),
                Padding = new Padding(14, 10, 14, 12)
            };

            Panel leftStrip = new Panel
            {
                BackColor = sec.AccentColor,
                Width = 4,
                Dock = DockStyle.Left
            };
            card.Controls.Add(leftStrip);

            PictureBox pbLogo = new PictureBox
            {
                Size = new Size(58, 58),
                Location = new Point(16, 14),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            BrandLogoGenerator.LoadLogoIntoPictureBox(pbLogo, sec.CategoryKey, sec.BrandDetectText);
            card.Controls.Add(pbLogo);

            int textStartX = 88;

            Label lblTitle = new Label
            {
                Text = sec.Title,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = sec.AccentColor,
                Location = new Point(textStartX, 10),
                AutoSize = true
            };
            card.Controls.Add(lblTitle);

            FlowLayoutPanel navBar = BuildDiskNavBar(cardWidth - textStartX - 24, 32, currentStep, totalDisks);
            navBar.Location = new Point(textStartX, 34);
            card.Controls.Add(navBar);

            int yPos = 74;
            foreach (var row in sec.Rows)
            {
                Label lblKey = new Label
                {
                    Text = row.Key,
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                    ForeColor = IsDark ? Color.FromArgb(161, 161, 170) : Color.FromArgb(100, 116, 139),
                    Location = new Point(textStartX, yPos),
                    Size = new Size(165, 20)
                };
                card.Controls.Add(lblKey);

                int valX = textStartX + 170;

                if (row.HealthPercent >= 0)
                {
                    Panel healthBar = CreateHealthBarPanel(row.HealthPercent, row.ValueColor);
                    healthBar.Location = new Point(valX, yPos + 2);
                    card.Controls.Add(healthBar);

                    Label lblVal = new Label
                    {
                        Text = row.Value,
                        Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                        ForeColor = row.IsHighlighted ? row.ValueColor : (IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42)),
                        Location = new Point(valX + healthBar.Width + 10, yPos - 1),
                        AutoSize = true,
                        MaximumSize = new Size(cardWidth - (valX + healthBar.Width + 24), 0)
                    };
                    card.Controls.Add(lblVal);

                    yPos += Math.Max(26, lblVal.PreferredHeight + 8);
                }
                else
                {
                    Label lblVal = new Label
                    {
                        Text = row.Value,
                        Font = new Font("Segoe UI", 9.5F, row.IsHighlighted ? FontStyle.Bold : FontStyle.Regular),
                        ForeColor = row.IsHighlighted ? row.ValueColor : (IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42)),
                        Location = new Point(valX, yPos - 1),
                        AutoSize = true,
                        MaximumSize = new Size(cardWidth - (valX + 20), 0)
                    };
                    card.Controls.Add(lblVal);

                    yPos += Math.Max(24, lblVal.PreferredHeight + 7);
                }
            }

            card.Height = Math.Max(110, yPos + 8);
            flpCards.Controls.Add(card);
        }

        private Button CreateStepButton(string text, bool active, Color backColor, Action onClick)
        {
            Button btn = new Button
            {
                Text = text,
                AutoSize = true,
                Height = 25,
                Margin = new Padding(0, 0, 6, 4),
                Padding = new Padding(6, 1, 6, 1),
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5F, active ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            btn.FlatAppearance.BorderSize = active ? 1 : 0;
            btn.FlatAppearance.BorderColor = Color.FromArgb(251, 113, 133);
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private void AddHardwareCard(string title, Color accent, string categoryKey, string brandDetectText, List<HardwareRow> rows)
        {
            int cardWidth = GetCardWidth();

            Panel card = new Panel
            {
                Width = cardWidth,
                BackColor = IsDark ? Color.FromArgb(24, 24, 30) : Color.White,
                Margin = new Padding(0, 0, 0, 12),
                Padding = new Padding(14, 10, 14, 12)
            };

            Panel leftStrip = new Panel
            {
                BackColor = accent,
                Width = 4,
                Dock = DockStyle.Left
            };
            card.Controls.Add(leftStrip);

            PictureBox pbLogo = new PictureBox
            {
                Size = new Size(58, 58),
                Location = new Point(16, 14),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            BrandLogoGenerator.LoadLogoIntoPictureBox(pbLogo, categoryKey, brandDetectText);
            card.Controls.Add(pbLogo);

            int textStartX = 88;

            Label lblTitle = new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = accent,
                Location = new Point(textStartX, 10),
                AutoSize = true
            };
            card.Controls.Add(lblTitle);

            int yPos = 38;
            foreach (var row in rows)
            {
                Label lblKey = new Label
                {
                    Text = row.Key,
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                    ForeColor = IsDark ? Color.FromArgb(161, 161, 170) : Color.FromArgb(100, 116, 139),
                    Location = new Point(textStartX, yPos),
                    Size = new Size(165, 20)
                };
                card.Controls.Add(lblKey);

                int valX = textStartX + 170;

                if (row.HealthPercent >= 0)
                {
                    Panel healthBar = CreateHealthBarPanel(row.HealthPercent, row.ValueColor);
                    healthBar.Location = new Point(valX, yPos + 2);
                    card.Controls.Add(healthBar);

                    Label lblVal = new Label
                    {
                        Text = row.Value,
                        Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                        ForeColor = row.IsHighlighted ? row.ValueColor : (IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42)),
                        Location = new Point(valX + healthBar.Width + 10, yPos - 1),
                        AutoSize = true,
                        MaximumSize = new Size(cardWidth - (valX + healthBar.Width + 24), 0)
                    };
                    card.Controls.Add(lblVal);

                    yPos += Math.Max(26, lblVal.PreferredHeight + 8);
                }
                else
                {
                    Label lblVal = new Label
                    {
                        Text = row.Value,
                        Font = new Font("Segoe UI", 9.5F, row.IsHighlighted ? FontStyle.Bold : FontStyle.Regular),
                        ForeColor = row.IsHighlighted ? row.ValueColor : (IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42)),
                        Location = new Point(valX, yPos - 1),
                        AutoSize = true,
                        MaximumSize = new Size(cardWidth - (valX + 20), 0)
                    };
                    card.Controls.Add(lblVal);

                    yPos += Math.Max(24, lblVal.PreferredHeight + 7);
                }
            }

            card.Height = Math.Max(86, yPos + 8);
            flpCards.Controls.Add(card);
        }

        private Panel CreateHealthBarPanel(int percent, Color barColor)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            Panel bar = new Panel
            {
                Size = new Size(92, 16),
                BackColor = IsDark ? Color.FromArgb(39, 39, 48) : Color.FromArgb(226, 232, 240)
            };

            bar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int fillW = (int)Math.Round((bar.Width - 2) * (clamped / 100.0));
                if (fillW > 0)
                {
                    using (SolidBrush br = new SolidBrush(barColor))
                    {
                        e.Graphics.FillRectangle(br, 1, 1, fillW, bar.Height - 2);
                    }
                }
                using (Pen pen = new Pen(IsDark ? Color.FromArgb(75, 85, 99) : Color.FromArgb(148, 163, 184), 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, bar.Width - 1, bar.Height - 1);
                }
            };

            return bar;
        }

        private class HardwareRow
        {
            public string Key { get; private set; }
            public string Value { get; private set; }
            public Color ValueColor { get; private set; }
            public bool IsHighlighted { get; private set; }
            public int HealthPercent { get; private set; }

            public HardwareRow(string key, string value)
            {
                Key = key;
                Value = value;
                ValueColor = Color.FromArgb(244, 244, 245);
                IsHighlighted = false;
                HealthPercent = -1;
            }

            public HardwareRow(string key, string value, Color valueColor, int healthPercent = -1)
            {
                Key = key;
                Value = value;
                ValueColor = valueColor;
                IsHighlighted = true;
                HealthPercent = healthPercent;
            }
        }

        private class HardwareSection
        {
            public string Title { get; private set; }
            public Color AccentColor { get; private set; }
            public string CategoryKey { get; private set; }
            public string BrandDetectText { get; private set; }
            public List<HardwareRow> Rows { get; private set; }
            public bool IsDiskSection { get; private set; }

            public HardwareSection(string title, Color accent, string categoryKey, string brandDetectText, List<HardwareRow> rows, bool isDiskSection = false)
            {
                Title = title;
                AccentColor = accent;
                CategoryKey = categoryKey;
                BrandDetectText = brandDetectText;
                Rows = rows;
                IsDiskSection = isDiskSection;
            }
        }

        private void flpCards_Paint(object sender, PaintEventArgs e)
        {
        }

        private void lblFooterInfo_Click(object sender, EventArgs e)
        {
        }

        private async void btnSettings_Click(object sender, EventArgs e)
        {
            try
            {
                AppLanguage prevLang = _settings != null ? _settings.Language : AppLanguage.Turkish;
                using (var sf = new SettingsForm(_settings))
                {
                    if (sf.ShowDialog(this) == DialogResult.OK && sf.ResultSettings != null)
                    {
                        _settings = sf.ResultSettings;
                        ApplyTheme();
                        if (_settings.Language != prevLang || _allSections.Count == 0)
                            await LoadHardwareInfoAsync();
                        else
                            RenderCardsAndReport();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "W0ltSpecs", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool IsTr { get { return _settings == null || _settings.Language == AppLanguage.Turkish; } }
        private bool IsDark { get { return _settings == null || _settings.Theme == AppTheme.Dark; } }
        private bool IsGrid { get { return _settings != null && _settings.ViewMode == AppViewMode.Grid; } }
        private string T(string tr, string en) { return IsTr ? tr : en; }

        private void ApplyTheme()
        {
            Color mainBg = IsDark ? Color.FromArgb(15, 15, 19) : Color.FromArgb(241, 245, 249);
            Color barBg = IsDark ? Color.FromArgb(24, 24, 30) : Color.White;
            Color badgeBg = IsDark ? Color.FromArgb(39, 39, 48) : Color.FromArgb(241, 245, 249);
            Color titleCol = IsDark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(2, 132, 199);
            Color subCol = IsDark ? Color.FromArgb(161, 161, 170) : Color.FromArgb(100, 116, 139);
            Color btnBg = IsDark ? Color.FromArgb(45, 45, 56) : Color.FromArgb(226, 232, 240);
            Color btnFg = IsDark ? Color.White : Color.FromArgb(15, 23, 42);

            this.BackColor = mainBg;
            flpCards.BackColor = mainBg;
            pnlHeader.BackColor = barBg;
            pnlFooter.BackColor = barBg;
            lblStatusBadge.BackColor = badgeBg;
            lblAppTitle.ForeColor = titleCol;
            lblSubTitle.ForeColor = subCol;
            lblFooterInfo.ForeColor = subCol;
            btnRefresh.BackColor = btnBg;
            btnRefresh.ForeColor = btnFg;
            btnSettings.BackColor = btnBg;
            btnSettings.ForeColor = btnFg;

            this.Text = T("W0ltSpecs — Sistem & Donanım Sağlığı Görüntüleyici", "W0ltSpecs — System & Hardware Health Viewer");
            lblAppTitle.Text = T("W0LTSPECS — SİSTEM & DONANIM ANALİZİ", "W0LTSPECS — SYSTEM & HARDWARE ANALYZER");
            btnRefresh.Text = T("↻ Yenile", "↻ Refresh");
            btnCopy.Text = T("Panoya Kopyala", "Copy");
            btnExportTxt.Text = T("TXT Olarak Kaydet", "Save TXT");
            btnSettings.Text = T("⛯ Ayarlar", "⛯ Settings");
            lblFooterInfo.Text = T("NVMe/SATA SMART • Detaylı Donanım", "NVMe/SATA SMART • Detailed Specs");
        }
    }
}
