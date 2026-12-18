using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace W0ltSpecs
{
    public class SmartDetailsForm : Form
    {
        private readonly DiskHealthResult _disk;
        private readonly bool _isTr;
        private readonly bool _isDark;

        public SmartDetailsForm(DiskHealthResult disk, bool isTr, bool isDark)
        {
            _disk = disk;
            _isTr = isTr;
            _isDark = isDark;
            InitializeUI();
        }

        private void InitializeUI()
        {
            Color bg = _isDark ? Color.FromArgb(18, 18, 24) : Color.FromArgb(248, 250, 252);
            Color cardBg = _isDark ? Color.FromArgb(26, 26, 34) : Color.White;
            Color fg = _isDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42);
            Color muted = _isDark ? Color.FromArgb(161, 161, 170) : Color.FromArgb(100, 116, 139);
            Color gridLine = _isDark ? Color.FromArgb(45, 45, 56) : Color.FromArgb(226, 232, 240);
            Color accent = Color.FromArgb(244, 63, 94);

            this.Text = (_isTr ? "SMART Ayrıntıları — " : "SMART Details — ") + (_disk != null ? _disk.Model : "");
            this.Size = new Size(820, 560);
            this.MinimumSize = new Size(680, 420);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = bg;
            this.ForeColor = fg;
            this.Font = new Font("Segoe UI", 9F);

            Panel pnlTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = cardBg,
                Padding = new Padding(16, 10, 16, 10)
            };

            Label lblTitle = new Label
            {
                Text = _disk.Model + "  (" + _disk.SizeGb + " GB • " + _disk.MediaType + " / " + _disk.BusType + ")",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = accent,
                Location = new Point(16, 10),
                AutoSize = true
            };

            string healthTxt = _isTr ? ("Sağlık: %" + _disk.HealthPercent) : ("Health: " + _disk.HealthPercent + "%");
            string sub = healthTxt
                + "  •  " + (_isTr ? _disk.StatusLabelTr : _disk.StatusLabelEn)
                + "  •  " + (_isTr ? "Kaynak: " : "Source: ") + _disk.SmartReadMethod;
            if (!string.IsNullOrEmpty(_disk.SerialNumber))
                sub += "  •  SN: " + _disk.SerialNumber;

            Label lblSub = new Label
            {
                Text = sub,
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = muted,
                Location = new Point(16, 36),
                AutoSize = true
            };

            pnlTop.Controls.Add(lblTitle);
            pnlTop.Controls.Add(lblSub);

            Panel pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                BackColor = cardBg
            };

            Button btnCopy = new Button
            {
                Text = _isTr ? "SMART Tablosunu Kopyala" : "Copy SMART Table",
                Size = new Size(185, 32),
                Location = new Point(16, 10),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(2, 132, 199),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) => CopySmartTable();

            Button btnClose = new Button
            {
                Text = _isTr ? "Kapat" : "Close",
                Size = new Size(95, 32),
                Location = new Point(700, 10),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                FlatStyle = FlatStyle.Flat,
                BackColor = _isDark ? Color.FromArgb(45, 45, 56) : Color.FromArgb(226, 232, 240),
                ForeColor = fg,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => this.Close();

            pnlBottom.Controls.Add(btnCopy);
            pnlBottom.Controls.Add(btnClose);

            DataGridView grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = bg,
                GridColor = gridLine,
                BorderStyle = BorderStyle.None,
                EnableHeadersVisualStyles = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };

            grid.ColumnHeadersDefaultCellStyle.BackColor = _isDark ? Color.FromArgb(32, 32, 42) : Color.FromArgb(226, 232, 240);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = fg;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            grid.ColumnHeadersHeight = 32;

            grid.DefaultCellStyle.BackColor = cardBg;
            grid.DefaultCellStyle.ForeColor = fg;
            grid.DefaultCellStyle.SelectionBackColor = _isDark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(219, 234, 254);
            grid.DefaultCellStyle.SelectionForeColor = fg;
            grid.AlternatingRowsDefaultCellStyle.BackColor = _isDark ? Color.FromArgb(22, 22, 29) : Color.FromArgb(248, 250, 252);
            grid.RowTemplate.Height = 26;

            grid.Columns.Add("Id", "ID");
            grid.Columns.Add("Name", _isTr ? "Öznitelik Adı" : "Attribute Name");
            grid.Columns.Add("Current", _isTr ? "Güncel" : "Current");
            grid.Columns.Add("Worst", _isTr ? "En Kötü" : "Worst");
            grid.Columns.Add("Threshold", _isTr ? "Eşik" : "Threshold");
            grid.Columns.Add("Raw", _isTr ? "Ham Değer" : "Raw Value");
            grid.Columns.Add("Hex", "Hex");
            grid.Columns.Add("Status", _isTr ? "Durum" : "Status");

            grid.Columns["Id"].FillWeight = 8;
            grid.Columns["Name"].FillWeight = 34;
            grid.Columns["Current"].FillWeight = 10;
            grid.Columns["Worst"].FillWeight = 10;
            grid.Columns["Threshold"].FillWeight = 10;
            grid.Columns["Raw"].FillWeight = 14;
            grid.Columns["Hex"].FillWeight = 14;
            grid.Columns["Status"].FillWeight = 10;

            if (_disk != null && _disk.Attributes != null)
            {
                foreach (var a in _disk.Attributes)
                {
                    int rIdx = grid.Rows.Add(
                        a.HexId + " (" + a.Id + ")",
                        a.Name,
                        a.Current,
                        a.Worst,
                        a.Threshold,
                        string.IsNullOrEmpty(a.DisplayRaw) ? a.RawValue.ToString() : a.DisplayRaw,
                        a.RawHex,
                        a.Status);

                    if (a.Status == "Bad")
                        grid.Rows[rIdx].Cells["Status"].Style.ForeColor = Color.FromArgb(248, 113, 113);
                    else if (a.Status == "Caution")
                        grid.Rows[rIdx].Cells["Status"].Style.ForeColor = Color.FromArgb(250, 204, 21);
                    else
                        grid.Rows[rIdx].Cells["Status"].Style.ForeColor = Color.FromArgb(74, 222, 128);
                }
            }

            this.Controls.Add(grid);
            this.Controls.Add(pnlTop);
            this.Controls.Add(pnlBottom);
        }

        private void CopySmartTable()
        {
            if (_disk == null || _disk.Attributes == null) return;
            var sb = new StringBuilder();
            sb.AppendLine(_disk.Model + " (" + _disk.SizeGb + " GB • " + _disk.MediaType + "/" + _disk.BusType + ")");
            sb.AppendLine("Health: " + _disk.HealthPercent + "% | Source: " + _disk.SmartReadMethod);
            sb.AppendLine("ID\tName\tCurrent\tWorst\tThreshold\tRaw\tHex\tStatus");
            foreach (var a in _disk.Attributes)
            {
                sb.AppendLine(string.Format("{0} ({1})\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}",
                    a.HexId, a.Id, a.Name, a.Current, a.Worst, a.Threshold,
                    string.IsNullOrEmpty(a.DisplayRaw) ? a.RawValue.ToString() : a.DisplayRaw,
                    a.RawHex, a.Status));
            }
            Clipboard.SetText(sb.ToString());
            MessageBox.Show(
                _isTr ? "SMART tablosu panoya kopyalandı." : "SMART table copied to clipboard.",
                "W0ltSpecs", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
