using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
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

        // Disk / HDD bolumundeki adim gecis durumu:
        // 0 = Tum Diskler Ozeti (Tanimli diskler 1, 2, 3, 4, 5... butonlariyla secilebilir)
        // 1 = 1. Disk (Ana SSD)
        // 2 = 2. Disk (2. SSD)
        // 3..N = 3, 4, 5... diye sirayla ilerleyen diskler
        private int _selectedDiskIndex = 0;
        private AppSettings _settings = new AppSettings();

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
            SetStatus("● Kopyalandı", Color.FromArgb(56, 189, 248));
        }

        private void btnExportTxt_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_plainTextReport)) return;

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "Metin Dosyası (*.txt)|*.txt";
                sfd.FileName = "W0ltSpecs_" + Environment.MachineName + ".txt";
                SetStatus("✓ Kaydedildi", Color.FromArgb(56, 189, 248));
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, _plainTextReport, Encoding.UTF8);
                    MessageBox.Show("Sistem özellikleri başarıyla kaydedildi.", "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void flpCards_SizeChanged(object sender, EventArgs e)
        {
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

        private void SetStatus(string text, Color color)
        {
            lblStatusBadge.Text = text;
            lblStatusBadge.ForeColor = color;
        }

        private async Task LoadHardwareInfoAsync()
        {
            btnRefresh.Enabled = false;
            SetStatus("● Taranıyor...", Color.FromArgb(250, 204, 21));
            flpCards.Controls.Clear();

            List<DiskHealthResult> disksSnapshot = null;
            var sections = await Task.Run(() => CollectHardwareData(out disksSnapshot));

            _allSections = sections;
            _detectedDisks = disksSnapshot ?? new List<DiskHealthResult>();

            if (_selectedDiskIndex > _detectedDisks.Count)
                _selectedDiskIndex = 0;

            RenderCardsAndReport();

            SetStatus("● Hazır", Color.FromArgb(74, 222, 128));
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
            StringBuilder reportBuilder = new StringBuilder();
            flpCards.SuspendLayout();

            // Eski kartlardaki PictureBox nesnelerinin Image referansini temizle ki
            // Controls.Clear() / Dispose() sirasinda onbellekteki logolar dispose edilmesin.
            foreach (Control existing in flpCards.Controls)
            {
                DetachPictureBoxImages(existing);
            }
            flpCards.Controls.Clear();

            foreach (var sec in _allSections)
            {
                if (sec.IsDiskSection)
                {
                    HardwareSection activeDiskSection = BuildDiskStepSection(_selectedDiskIndex);
                    AddDiskInteractiveCard(activeDiskSection, _selectedDiskIndex, _detectedDisks.Count);

                    reportBuilder.AppendLine("[" + activeDiskSection.Title + "]");
                    foreach (var row in activeDiskSection.Rows)
                    {
                        reportBuilder.AppendLine("  " + row.Key.PadRight(20) + ": " + row.Value);
                    }
                    reportBuilder.AppendLine();
                }
                else
                {
                    AddHardwareCard(sec.Title, sec.AccentColor, sec.CategoryKey, sec.BrandDetectText, sec.Rows);

                    reportBuilder.AppendLine("[" + sec.Title + "]");
                    foreach (var row in sec.Rows)
                    {
                        reportBuilder.AppendLine("  " + row.Key.PadRight(20) + ": " + row.Value);
                    }
                    reportBuilder.AppendLine();
                }
            }

            flpCards.ResumeLayout();
            _plainTextReport = reportBuilder.ToString().Trim();
        }

        private HardwareSection BuildDiskStepSection(int stepIndex)
        {
            Color accent = Color.FromArgb(244, 63, 94);
            var rows = new List<HardwareRow>();

            if (_detectedDisks.Count == 0)
            {
                rows.Add(new HardwareRow("Disk Durumu", "Sistemde algılanan disk bulunamadı."));
                return new HardwareSection(T("DEPOLAMA & DİSK SAĞLIĞI (SMART %)", "STORAGE & DISK HEALTH (SMART %)"), accent, "DISK", "disk_generic", rows, true);
            }

            // stepIndex == 0: Genel Disk Ozeti (1, 2, 3, 4, 5... butonlariyla adim adim giris)
            if (stepIndex == 0)
            {
                rows.Add(new HardwareRow("Disk Adımları", "1, 2, 3, 4, 5... = Sıradaki Diskler (Toplam " + _detectedDisks.Count + " disk)"));
                for (int i = 0; i < _detectedDisks.Count; i++)
                {
                    var d = _detectedDisks[i];
                    string roleTag = (i + 1) + ". Disk";
                    string partInfo = string.IsNullOrEmpty(d.DriveLetters) ? "" : ("  •  Birimler: " + d.DriveLetters);
                    Color hColor = d.HealthPercent >= 80
                        ? Color.FromArgb(74, 222, 128)
                        : (d.HealthPercent >= 50 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(248, 113, 113));

                    rows.Add(new HardwareRow(
                        "[" + (i + 1) + "] " + roleTag,
                        d.Model + " (" + d.SizeGb + " GB • " + d.MediaType + "/" + d.BusType + ")  •  %" + d.HealthPercent + " " + d.StatusLabel + partInfo,
                        hColor,
                        d.HealthPercent
                    ));
                }
                return new HardwareSection("DEPOLAMA & DİSK SAĞLIĞI — TÜM DİSKLER (1 → 2 → 3...)", accent, "DISK", _detectedDisks[0].Model, rows, true);
            }

            // stepIndex >= 1: Secili Disk Detayi (1 -> Ana SSD, 2 -> 2. SSD, 3 -> 3. Disk, 4 -> 4. Disk, 5 -> 5. Disk...)
            int idx = stepIndex - 1;
            var disk = _detectedDisks[idx];
            string stepTitleRole = stepIndex + ". DİSK DETAYI";

            string fwPart = string.IsNullOrEmpty(disk.Firmware) ? "" : ("  •  FW: " + disk.Firmware);
            rows.Add(new HardwareRow("Disk Modeli", disk.Model + "  (" + disk.SizeGb + " GB • " + disk.MediaType + " / " + disk.BusType + ")" + fwPart));

            if (!string.IsNullOrEmpty(disk.DriveLetters))
                rows.Add(new HardwareRow("Sürücü Harfleri", disk.DriveLetters));

            Color barCol = disk.HealthPercent >= 80
                ? Color.FromArgb(74, 222, 128)
                : (disk.HealthPercent >= 50 ? Color.FromArgb(250, 204, 21) : Color.FromArgb(248, 113, 113));

            string summaryText = "%" + disk.HealthPercent + " — " + disk.StatusLabel + "  (" + disk.HealthSource + ")";
            if (disk.TemperatureC > 0) summaryText += "  •  Sıcaklık: " + disk.TemperatureC + " °C";
            if (disk.PowerOnHours > 0) summaryText += "  •  Çalışma: " + disk.PowerOnHours + " saat";

            rows.Add(new HardwareRow("Sağlık Durumu", summaryText, barCol, disk.HealthPercent));

            string sectorsText = "Yeniden Tahsis (ID 5): " + disk.ReallocatedSectors
                + "  •  Bekleyen (ID 197): " + disk.PendingSectors
                + "  •  Okuma/Yazma Hatası: " + disk.ReadErrors + "/" + disk.WriteErrors;
            rows.Add(new HardwareRow("SMART Sayaçları", sectorsText));

            string nextHint = stepIndex < _detectedDisks.Count
                ? ("Sonraki adıma geçmek için [" + (stepIndex + 1) + "] veya 'Sonraki →' butonuna basın.")
                : "Son disk gösteriliyor. Tüm disklere dönmek için 'Tümü (0)' butonuna basın.";
            rows.Add(new HardwareRow("Adım Navigasyonu", nextHint));

            return new HardwareSection("DEPOLAMA & DİSK SAĞLIĞI — " + stepTitleRole + " [" + stepIndex + "/" + _detectedDisks.Count + "]", accent, "DISK", disk.Model, rows, true);
        }

        private string GetProp(ManagementBaseObject obj, string prop)
        {
            try
            {
                object val = obj[prop];
                return val == null ? "" : val.ToString().Trim();
            }
            catch
            {
                return "";
            }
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
            catch
            {
            }
            return list;
        }

        private long GetRegistryVramBytes(string gpuName)
        {
            const string baseKeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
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

                        object raw = subKey.GetValue("HardwareInformation.qwMemorySize");
                        if (raw != null)
                        {
                            try
                            {
                                long bytes = Convert.ToInt64(raw);
                                if (bytes > 0) return bytes;
                            }
                            catch { }
                        }
                    }
                }
            }
            return 0;
        }

        private List<HardwareSection> CollectHardwareData(out List<DiskHealthResult> disksOut)
        {
            var result = new List<HardwareSection>();

            // 1. SİSTEM & ANAKART
            var sysRows = new List<HardwareRow>();
            string osCaption = "Windows", osArch = "", osBuild = "", lastBootStr = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Caption, OSArchitecture, BuildNumber, LastBootUpTime FROM Win32_OperatingSystem"))
            {
                osCaption = GetProp(obj, "Caption");
                osArch = GetProp(obj, "OSArchitecture");
                osBuild = GetProp(obj, "BuildNumber");
                string rawBoot = GetProp(obj, "LastBootUpTime");
                if (!string.IsNullOrEmpty(rawBoot))
                {
                    try
                    {
                        DateTime bootTime = ManagementDateTimeConverter.ToDateTime(rawBoot);
                        TimeSpan up = DateTime.Now - bootTime;
                        lastBootStr = (int)up.TotalDays + " gün " + up.Hours + " saat " + up.Minutes + " dk";
                    }
                    catch { }
                }
            }
            sysRows.Add(new HardwareRow("İşletim Sistemi", osCaption + " (" + osArch + " • Build " + osBuild + ")"));
            if (!string.IsNullOrEmpty(lastBootStr))
                sysRows.Add(new HardwareRow("Açık Kalma Süresi", lastBootStr));

            string sysMan = "", sysModel = "";
            double totalRamBytes = 0;
            foreach (ManagementObject obj in QueryWmi("SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem"))
            {
                sysMan = GetProp(obj, "Manufacturer");
                sysModel = GetProp(obj, "Model");
                double.TryParse(GetProp(obj, "TotalPhysicalMemory"), out totalRamBytes);
            }
            sysRows.Add(new HardwareRow("Sistem Modeli", (sysMan + " " + sysModel).Trim()));

            this.Invoke((Action)(() =>
            {
                lblSubTitle.Text = Environment.MachineName + "  •  " + osCaption + " (" + osArch + ")";
                BrandLogoGenerator.LoadLogoIntoPictureBox(pbOsLogo, "SYSTEM", osCaption);
            }));

            string mbFull = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
            {
                string mbMan = GetProp(obj, "Manufacturer");
                string mbProd = GetProp(obj, "Product");
                mbFull = (mbMan + " " + mbProd).Trim();
                sysRows.Add(new HardwareRow("Anakart", mbFull));
            }

            foreach (ManagementObject obj in QueryWmi("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"))
            {
                string bios = GetProp(obj, "SMBIOSBIOSVersion");
                sysRows.Add(new HardwareRow("BIOS Sürümü", string.IsNullOrEmpty(bios) ? "-" : bios));
            }

            result.Add(new HardwareSection(T("SİSTEM & ANAKART", "SYSTEM & MOTHERBOARD"), Color.FromArgb(56, 189, 248), "SYSTEM", mbFull + " " + sysMan + " " + sysModel, sysRows));

            // 2. İŞLEMCİ (CPU)
            var cpuRows = new List<HardwareRow>();
            string cpuDetect = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Name, Manufacturer, SocketDesignation, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L3CacheSize FROM Win32_Processor"))
            {
                string name = GetProp(obj, "Name");
                string man = GetProp(obj, "Manufacturer");
                string socket = GetProp(obj, "SocketDesignation");
                string cores = GetProp(obj, "NumberOfCores");
                string threads = GetProp(obj, "NumberOfLogicalProcessors");
                string mhz = GetProp(obj, "MaxClockSpeed");
                string l3 = GetProp(obj, "L3CacheSize");

                cpuDetect += " " + name + " " + man;
                cpuRows.Add(new HardwareRow("İşlemci Modeli", string.IsNullOrEmpty(name) ? "-" : name));
                cpuRows.Add(new HardwareRow("Çekirdek / İzlek", cores + " Çekirdek / " + threads + " İzlek  •  Max " + mhz + " MHz"));
                string cacheAndSocket = string.IsNullOrEmpty(socket) ? "" : ("Soket: " + socket);
                int l3Kb = 0;
                if (int.TryParse(l3, out l3Kb) && l3Kb > 0)
                {
                    cacheAndSocket += (string.IsNullOrEmpty(cacheAndSocket) ? "" : "  •  ") + "L3 Önbellek: " + (l3Kb / 1024) + " MB";
                }
                if (!string.IsNullOrEmpty(cacheAndSocket))
                    cpuRows.Add(new HardwareRow("Mimari & Önbellek", cacheAndSocket));
            }
            result.Add(new HardwareSection(T("İŞLEMCİ (CPU)", "PROCESSOR (CPU)"), Color.FromArgb(245, 158, 11), "CPU", cpuDetect, cpuRows));

            // 3. EKRAN KARTI (GPU)
            var gpuRows = new List<HardwareRow>();
            string gpuDetect = "";
            int gpuIdx = 1;
            foreach (ManagementObject obj in QueryWmi("SELECT Name, AdapterCompatibility, AdapterRAM, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"))
            {
                string name = GetProp(obj, "Name");
                string compat = GetProp(obj, "AdapterCompatibility");
                string drv = GetProp(obj, "DriverVersion");
                string resW = GetProp(obj, "CurrentHorizontalResolution");
                string resH = GetProp(obj, "CurrentVerticalResolution");
                string hz = GetProp(obj, "CurrentRefreshRate");

                double vramBytes = GetRegistryVramBytes(name);
                if (vramBytes <= 0)
                    double.TryParse(GetProp(obj, "AdapterRAM"), out vramBytes);
                string vramStr = vramBytes > 0 ? ("  •  VRAM: " + Math.Round(vramBytes / (1024.0 * 1024.0 * 1024.0), 1) + " GB") : "";

                if (name.ToLowerInvariant().Contains("nvidia") || name.ToLowerInvariant().Contains("geforce") || name.ToLowerInvariant().Contains("radeon"))
                    gpuDetect = name + " " + compat + " " + gpuDetect;
                else
                    gpuDetect += " " + name + " " + compat;

                gpuRows.Add(new HardwareRow("GPU #" + gpuIdx, (string.IsNullOrEmpty(name) ? "-" : name) + vramStr));
                string extra = "Sürücü: " + drv;
                if (!string.IsNullOrEmpty(resW) && !string.IsNullOrEmpty(resH))
                {
                    extra += "  •  Ekran: " + resW + "x" + resH + " @ " + hz + "Hz";
                }
                gpuRows.Add(new HardwareRow("Detay", extra));
                gpuIdx++;
            }
            result.Add(new HardwareSection(T("EKRAN KARTI (GPU)", "GRAPHICS CARD (GPU)"), Color.FromArgb(168, 85, 247), "GPU", gpuDetect, gpuRows));

            // 4. BELLEK (RAM - TİPİ, HIZI, FORM FAKTÖRÜ, SLOT SAYISI)
            var ramRows = new List<HardwareRow>();
            string ramDetect = "";
            double totalRamGb = Math.Round(totalRamBytes / (1024.0 * 1024 * 1024), 2);
            int totalSlots = 0;
            foreach (ManagementObject obj in QueryWmi("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray"))
            {
                int.TryParse(GetProp(obj, "MemoryDevices"), out totalSlots);
            }

            int usedSlots = 0;
            string detectedDdrType = "Bilinmiyor";
            string detectedFormFactor = "";
            int slotIdx = 1;

            foreach (ManagementObject obj in QueryWmi("SELECT Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, MemoryType, FormFactor, Manufacturer, PartNumber, DeviceLocator FROM Win32_PhysicalMemory"))
            {
                usedSlots++;
                double capBytes = 0;
                double.TryParse(GetProp(obj, "Capacity"), out capBytes);
                double capGb = Math.Round(capBytes / (1024.0 * 1024 * 1024), 0);

                string speed = GetProp(obj, "ConfiguredClockSpeed");
                if (string.IsNullOrEmpty(speed) || speed == "0") speed = GetProp(obj, "Speed");

                string man = GetProp(obj, "Manufacturer");
                string part = GetProp(obj, "PartNumber");
                string locator = GetProp(obj, "DeviceLocator");

                int smbiosType = 0, memType = 0, formFactor = 0;
                int.TryParse(GetProp(obj, "SMBIOSMemoryType"), out smbiosType);
                int.TryParse(GetProp(obj, "MemoryType"), out memType);
                int.TryParse(GetProp(obj, "FormFactor"), out formFactor);

                string ddrStr = ResolveRamType(smbiosType, memType, speed, part);
                string ffStr = ResolveFormFactor(formFactor);
                if (detectedDdrType == "Bilinmiyor" && ddrStr != "Bilinmiyor") detectedDdrType = ddrStr;
                if (string.IsNullOrEmpty(detectedFormFactor) && !string.IsNullOrEmpty(ffStr)) detectedFormFactor = ffStr;

                ramDetect += " " + man + " " + part;

                string slotLabel = string.IsNullOrEmpty(locator) ? ("Slot #" + slotIdx) : ("Slot #" + slotIdx + " (" + locator + ")");
                string rowVal = capGb + " GB  •  " + ddrStr + " @ " + speed + " MHz";
                if (!string.IsNullOrEmpty(ffStr)) rowVal += " (" + ffStr + ")";
                if (!string.IsNullOrEmpty(man) || !string.IsNullOrEmpty(part))
                    rowVal += "  •  " + (man + " " + part).Trim();

                ramRows.Add(new HardwareRow(slotLabel, rowVal));
                slotIdx++;
            }

            string slotSummary = totalSlots > 0 ? (usedSlots + " / " + totalSlots + " Slot Dolu") : (usedSlots + " Modül Takılı");
            ramRows.Insert(0, new HardwareRow("RAM Özeti", totalRamGb + " GB  •  Tip: " + detectedDdrType + (string.IsNullOrEmpty(detectedFormFactor) ? "" : " (" + detectedFormFactor + ")") + "  •  " + slotSummary));

            result.Add(new HardwareSection(T("BELLEK (RAM - ", "MEMORY (RAM - ") + detectedDdrType + ")", Color.FromArgb(16, 185, 129), "RAM", ramDetect, ramRows));

            // 5. DEPOLAMA & DİSK SAĞLIĞI (% YÜZDELİK + ADIMLI DİSK SEÇİMİ 1 -> 2 -> 3...)
            disksOut = SmartHealthReader.ReadAllDisks();
            var diskRows = new List<HardwareRow>();
            string diskDetect = "";
            foreach (var d in disksOut)
            {
                diskDetect += " " + d.Model;
            }
            result.Add(new HardwareSection(T("DEPOLAMA & DİSK SAĞLIĞI (SMART %)", "STORAGE & DISK HEALTH (SMART %)"), Color.FromArgb(244, 63, 94), "DISK", diskDetect, diskRows, true));

            // 6. AĞ & BAĞLANTI ÖZETİ
            var netRows = new List<HardwareRow>();
            string netDetect = "";
            foreach (ManagementObject obj in QueryWmi("SELECT Name, Manufacturer, Speed, MACAddress, NetConnectionStatus FROM Win32_NetworkAdapter WHERE PhysicalAdapter = True AND NetConnectionStatus = 2"))
            {
                string nName = GetProp(obj, "Name");
                string nMan = GetProp(obj, "Manufacturer");
                string mac = GetProp(obj, "MACAddress");
                double linkSpd = 0;
                double.TryParse(GetProp(obj, "Speed"), out linkSpd);
                string spdStr = linkSpd > 0 ? (Math.Round(linkSpd / 1000000.0, 0) + " Mbps") : "Bağlı";

                netDetect += " " + nName + " " + nMan;
                netRows.Add(new HardwareRow("Aktif Bağdaştırıcı", nName + "  •  Hız: " + spdStr + "  •  MAC: " + mac));
            }
            if (netRows.Count > 0)
            {
                result.Add(new HardwareSection(T("AĞ & BAĞLANTI", "NETWORK & CONNECTIVITY"), Color.FromArgb(14, 165, 233), "NET", netDetect, netRows));
            }

            return result;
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
            return "Bilinmiyor";
        }

        private string ResolveFormFactor(int formFactor)
        {
            switch (formFactor)
            {
                case 8: return "DIMM (Masaüstü)";
                case 12: return "SODIMM (Laptop)";
                default: return "";
            }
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

            // 1 -> 2 -> 3 -> 4 -> 5... adim butonlari
            FlowLayoutPanel navBar = new FlowLayoutPanel
            {
                Location = new Point(textStartX, 34),
                Size = new Size(cardWidth - textStartX - 24, 32),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent
            };

            Button btnAll = CreateStepButton("Tümü", currentStep == 0, Color.FromArgb(63, 63, 70), () => SelectDiskStep(0));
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
                    : (exists ? Color.FromArgb(39, 39, 48) : Color.FromArgb(28, 28, 34));

                Button b = CreateStepButton(btnLabel, isActive, btnColor, () =>
                {
                    if (exists)
                        SelectDiskStep(targetNum);
                });
                b.Enabled = exists;
                if (!exists)
                    b.ForeColor = Color.FromArgb(113, 113, 122);

                navBar.Controls.Add(b);
            }

            if (totalDisks > 0)
            {
                Button btnNext = CreateStepButton("Sonraki →", false, Color.FromArgb(2, 132, 199), () =>
                {
                    int next = currentStep + 1;
                    if (next > totalDisks) next = 1;
                    SelectDiskStep(next);
                });
                navBar.Controls.Add(btnNext);
            }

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
                    Size = new Size(155, 20)
                };
                card.Controls.Add(lblKey);

                int valX = textStartX + 160;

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
                    Size = new Size(145, 20)
                };
                card.Controls.Add(lblKey);

                int valX = textStartX + 150;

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
                BackColor = Color.FromArgb(39, 39, 48)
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
                using (Pen pen = new Pen(Color.FromArgb(75, 85, 99), 1f))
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
                using (var sf = new SettingsForm(_settings))
                {
                    if (sf.ShowDialog(this) == DialogResult.OK && sf.ResultSettings != null)
                    {
                        _settings = sf.ResultSettings;
                        ApplyTheme();
                        await LoadHardwareInfoAsync();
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
        }
    }
}