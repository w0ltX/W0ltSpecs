using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace W0ltSpecs
{
    public static class BrandLogoGenerator
    {
        private static readonly ConcurrentDictionary<string, Image> MemoryCache = new ConcurrentDictionary<string, Image>();
        private static readonly ConcurrentDictionary<string, Task<Image>> InFlightDownloads = new ConcurrentDictionary<string, Task<Image>>();
        private static readonly string CacheDir = Path.Combine(Path.GetTempPath(), "W0ltSpecsLogos");

        static BrandLogoGenerator()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                ServicePointManager.DefaultConnectionLimit = 32;
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.UseNagleAlgorithm = false;
            }
            catch { }
        }

        public static void LoadLogoIntoPictureBox(PictureBox pb, string category, string hardwareText)
        {
            if (pb == null) return;

            string brandKey = DetectBrandKey(category, (hardwareText ?? "").ToLowerInvariant());
            pb.Tag = brandKey;

            // 1. Önce bellek önbelleğindeki gerçek logoya bak (0 ms)
            Image cachedReal;
            if (MemoryCache.TryGetValue("real_" + brandKey, out cachedReal) && cachedReal != null)
            {
                pb.Image = (Image)cachedReal.Clone();
                return;
            }

            // 2. Yerel "logos/<brandKey>.png" dosyası veya %TEMP% önbelleği varsa hemen yükle
            Image localOrDiskCached = LoadFromLocalOrDiskCache(brandKey);
            if (localOrDiskCached != null)
            {
                MemoryCache["real_" + brandKey] = localOrDiskCached;
                pb.Image = (Image)localOrDiskCached.Clone();
                return;
            }

            // Çizim (vektör/metin) logo kullanılmıyor; gerçek logo gelene kadar boş başlat
            pb.Image = null;

            string domain = GetBrandDomain(brandKey);
            if (string.IsNullOrEmpty(domain)) return;

            Task<Image> downloadTask = InFlightDownloads.GetOrAdd(brandKey, _ =>
                Task.Run(() => FetchRealLogoFromWeb(brandKey, domain)));

            downloadTask.ContinueWith(t =>
            {
                Task<Image> removed;
                InFlightDownloads.TryRemove(brandKey, out removed);

                if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return;
                if (pb.IsDisposed || !pb.IsHandleCreated) return;

                try
                {
                    pb.BeginInvoke((Action)(() =>
                    {
                        if (!pb.IsDisposed && (pb.Tag as string) == brandKey && t.Result != null)
                        {
                            pb.Image = (Image)t.Result.Clone();
                        }
                    }));
                }
                catch { }
            }, TaskScheduler.Default);
        }

        private static Image LoadFromLocalOrDiskCache(string brandKey)
        {
            string[] candidatePaths = new string[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logos", brandKey + ".png"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logos", brandKey + ".jpg"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logos", brandKey + ".ico"),
                Path.Combine(CacheDir, brandKey + ".png")
            };

            foreach (string path in candidatePaths)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    FileInfo fi = new FileInfo(path);
                    if (fi.Length < 100) continue;

                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var raw = Image.FromStream(fs))
                    {
                        if (raw.Width >= 16 && raw.Height >= 16)
                        {
                            return NormalizeRealLogo(raw);
                        }
                    }
                }
                catch { }
            }

            return null;
        }

        private static Image FetchRealLogoFromWeb(string brandKey, string domain)
        {
            Image cached;
            if (MemoryCache.TryGetValue("real_" + brandKey, out cached) && cached != null)
                return cached;

            string[] urls = new string[]
            {
                "https://logo.clearbit.com/" + domain + "?size=128",
                "https://www.google.com/s2/favicons?domain=" + domain + "&sz=128"
            };

            foreach (string url in urls)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = 1500;
                    req.ReadWriteTimeout = 1500;
                    req.KeepAlive = true;
                    req.Proxy = null;
                    req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream stream = resp.GetResponseStream())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        if (stream == null) continue;
                        stream.CopyTo(ms);
                        byte[] data = ms.ToArray();
                        if (data.Length < 150) continue;

                        ms.Position = 0;
                        using (Image rawImg = Image.FromStream(ms))
                        {
                            if (rawImg.Width < 16 || rawImg.Height < 16) continue;

                            Bitmap normalized = NormalizeRealLogo(rawImg);
                            try
                            {
                                Directory.CreateDirectory(CacheDir);
                                string cacheFile = Path.Combine(CacheDir, brandKey + ".png");
                                normalized.Save(cacheFile, System.Drawing.Imaging.ImageFormat.Png);
                            }
                            catch { }

                            MemoryCache["real_" + brandKey] = normalized;
                            return normalized;
                        }
                    }
                }
                catch { }
            }

            return null;
        }

        private static Bitmap NormalizeRealLogo(Image source)
        {
            int size = 64;
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);

                Rectangle bgRect = new Rectangle(2, 2, size - 5, size - 5);
                using (GraphicsPath path = CreateRoundedRect(bgRect, 12))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 245, 248)))
                using (Pen border = new Pen(Color.FromArgb(70, 80, 95), 1.5f))
                {
                    g.FillPath(bg, path);
                    g.SetClip(path);
                    g.DrawImage(source, new Rectangle(7, 7, size - 14, size - 14));
                    g.ResetClip();
                    g.DrawPath(border, path);
                }
            }
            return bmp;
        }

        private static string GetBrandDomain(string brandKey)
        {
            switch (brandKey)
            {
                case "amd":
                case "amd_radeon": return "amd.com";
                case "intel":
                case "intel_gpu": return "intel.com";
                case "nvidia": return "nvidia.com";
                case "zotac": return "zotac.com";
                case "sapphire": return "sapphiretech.com";
                case "xfx": return "xfxforce.com";
                case "powercolor": return "powercolor.com";
                case "evga": return "evga.com";
                case "asus": return "asus.com";
                case "msi": return "msi.com";
                case "gigabyte": return "gigabyte.com";
                case "asrock": return "asrock.com";
                case "biostar": return "biostar.com.tw";
                case "lenovo": return "lenovo.com";
                case "hp": return "hp.com";
                case "dell": return "dell.com";
                case "acer": return "acer.com";
                case "monster": return "monsternotebook.com.tr";
                case "casper": return "casper.com.tr";
                case "sony": return "sony.com";
                case "apple": return "apple.com";
                case "win11":
                case "win10": return "microsoft.com";
                case "corsair": return "corsair.com";
                case "gskill": return "gskill.com";
                case "kingston": return "kingston.com";
                case "crucial": return "crucial.com";
                case "samsung": return "samsung.com";
                case "hynix": return "skhynix.com";
                case "xpg": return "adata.com";
                case "teamgroup": return "teamgroupinc.com";
                case "patriot": return "patriotmemory.com";
                case "wd": return "westerndigital.com";
                case "seagate": return "seagate.com";
                case "kioxia": return "kioxia.com";
                case "sandisk": return "sandisk.com";
                case "lexar": return "lexar.com";
                case "realtek": return "realtek.com";
                case "broadcom": return "broadcom.com";
                case "qualcomm": return "qualcomm.com";
                case "mediatek": return "mediatek.com";
                case "logitech": return "logitech.com";
                case "razer": return "razer.com";
                case "steelseries": return "steelseries.com";
                case "creative": return "creative.com";
                case "hyperx": return "hyperx.com";
                default: return null;
            }
        }

        public static string DetectBrandKey(string category, string info)
        {
            if (category == "CPU")
            {
                if (info.Contains("ryzen") || info.Contains("amd") || info.Contains("epyc") || info.Contains("athlon") || info.Contains("threadripper")) return "amd";
                if (info.Contains("intel") || info.Contains("core") || info.Contains("xeon") || info.Contains("celeron") || info.Contains("pentium")) return "intel";
                return "cpu_generic";
            }

            if (category == "GPU")
            {
                if (info.Contains("zotac")) return "zotac";
                if (info.Contains("sapphire")) return "sapphire";
                if (info.Contains("xfx")) return "xfx";
                if (info.Contains("powercolor")) return "powercolor";
                if (info.Contains("evga")) return "evga";
                if (info.Contains("asus") || info.Contains("rog") || info.Contains("tuf")) return "asus";
                if (info.Contains("msi")) return "msi";
                if (info.Contains("gigabyte") || info.Contains("aorus")) return "gigabyte";
                if (info.Contains("nvidia") || info.Contains("geforce") || info.Contains("rtx") || info.Contains("gtx") || info.Contains("quadro")) return "nvidia";
                if (info.Contains("radeon") || info.Contains("amd") || info.Contains("rx ")) return "amd_radeon";
                if (info.Contains("intel") || info.Contains("arc") || info.Contains("uhd") || info.Contains("iris")) return "intel_gpu";
                return "gpu_generic";
            }

            if (category == "SYSTEM")
            {
                if (info.Contains("asus") || info.Contains("rog") || info.Contains("tuf")) return "asus";
                if (info.Contains("msi") || info.Contains("micro-star")) return "msi";
                if (info.Contains("gigabyte") || info.Contains("aorus")) return "gigabyte";
                if (info.Contains("asrock")) return "asrock";
                if (info.Contains("biostar")) return "biostar";
                if (info.Contains("lenovo") || info.Contains("thinkpad") || info.Contains("ideapad") || info.Contains("legion")) return "lenovo";
                if (info.Contains("hp") || info.Contains("hewlett") || info.Contains("pavilion") || info.Contains("omen") || info.Contains("victus")) return "hp";
                if (info.Contains("dell") || info.Contains("alienware")) return "dell";
                if (info.Contains("acer") || info.Contains("predator") || info.Contains("nitro")) return "acer";
                if (info.Contains("monster")) return "monster";
                if (info.Contains("casper") || info.Contains("excalibur")) return "casper";
                if (info.Contains("sony") || info.Contains("vaio")) return "sony";
                if (info.Contains("apple") || info.Contains("mac")) return "apple";
                if (info.Contains("windows 11")) return "win11";
                if (info.Contains("windows")) return "win10";
                return "pc_generic";
            }

            if (category == "RAM")
            {
                if (info.Contains("corsair") || info.Contains("cmk") || info.Contains("cmw") || info.Contains("vengeance") || info.Contains("dominator")) return "corsair";
                if (info.Contains("g.skill") || info.Contains("gskill") || info.Contains("f4-") || info.Contains("f5-") || info.Contains("trident")) return "gskill";
                if (info.Contains("kingston") || info.Contains("hyperx") || info.Contains("fury") || info.Contains("kf4") || info.Contains("kf5")) return "kingston";
                if (info.Contains("crucial") || info.Contains("micron")) return "crucial";
                if (info.Contains("samsung") || info.Contains("m378") || info.Contains("m471")) return "samsung";
                if (info.Contains("sk hynix") || info.Contains("hynix") || info.Contains("hma") || info.Contains("hmcg")) return "hynix";
                if (info.Contains("xpg") || info.Contains("adata")) return "xpg";
                if (info.Contains("team") || info.Contains("t-force")) return "teamgroup";
                if (info.Contains("patriot") || info.Contains("viper")) return "patriot";
                if (info.Contains("lexar")) return "lexar";
                return "ram_generic";
            }

            if (category == "DISK")
            {
                if (info.Contains("samsung") || info.Contains("970") || info.Contains("980") || info.Contains("990") || info.Contains("870") || info.Contains("860")) return "samsung";
                if (info.Contains("kingston") || info.Contains("nv2") || info.Contains("nv3") || info.Contains("kc3000") || info.Contains("sa400") || info.Contains("snvs")) return "kingston";
                if (info.Contains("wd") || info.Contains("western") || info.Contains("wdc") || info.Contains("sn570") || info.Contains("sn580") || info.Contains("sn770") || info.Contains("sn850")) return "wd";
                if (info.Contains("seagate") || info.Contains("st1000") || info.Contains("st2000") || info.Contains("barracuda") || info.Contains("firecuda")) return "seagate";
                if (info.Contains("crucial") || info.Contains("ct500") || info.Contains("ct1000") || info.Contains("ct2000") || info.Contains("p3") || info.Contains("p5") || info.Contains("mx500") || info.Contains("bx500")) return "crucial";
                if (info.Contains("kioxia") || info.Contains("toshiba") || info.Contains("exceria")) return "kioxia";
                if (info.Contains("sandisk")) return "sandisk";
                if (info.Contains("msi") || info.Contains("spatium")) return "msi";
                if (info.Contains("adata") || info.Contains("xpg") || info.Contains("su630") || info.Contains("su650")) return "xpg";
                if (info.Contains("lexar")) return "lexar";
                if (info.Contains("hynix") || info.Contains("p31") || info.Contains("p41")) return "hynix";
                return "disk_generic";
            }

            if (category == "NET")
            {
                if (info.Contains("intel")) return "intel";
                if (info.Contains("realtek")) return "realtek";
                if (info.Contains("broadcom")) return "broadcom";
                if (info.Contains("qualcomm") || info.Contains("atheros")) return "qualcomm";
                if (info.Contains("mediatek")) return "mediatek";
                if (info.Contains("asus")) return "asus";
                if (info.Contains("msi")) return "msi";
                return "net_generic";
            }

            if (category == "AUDIO")
            {
                if (info.Contains("realtek")) return "realtek";
                if (info.Contains("nvidia")) return "nvidia";
                if (info.Contains("amd") || info.Contains("radeon")) return "amd_radeon";
                if (info.Contains("intel")) return "intel";
                if (info.Contains("creative") || info.Contains("sound blaster")) return "creative";
                if (info.Contains("logitech")) return "logitech";
                if (info.Contains("razer")) return "razer";
                if (info.Contains("steelseries")) return "steelseries";
                if (info.Contains("hyperx")) return "hyperx";
                if (info.Contains("corsair")) return "corsair";
                return "win10";
            }

            if (category == "BATTERY")
            {
                if (info.Contains("asus") || info.Contains("rog") || info.Contains("tuf")) return "asus";
                if (info.Contains("msi")) return "msi";
                if (info.Contains("lenovo") || info.Contains("thinkpad") || info.Contains("legion")) return "lenovo";
                if (info.Contains("hp") || info.Contains("omen") || info.Contains("victus")) return "hp";
                if (info.Contains("dell") || info.Contains("alienware")) return "dell";
                if (info.Contains("acer") || info.Contains("nitro") || info.Contains("predator")) return "acer";
                if (info.Contains("monster")) return "monster";
                if (info.Contains("apple") || info.Contains("mac")) return "apple";
                return "win11";
            }

            if (category == "SECURITY")
            {
                return "win11";
            }

            return "pc_generic";
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
