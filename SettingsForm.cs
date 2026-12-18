using System;
using System.Drawing;
using System.Windows.Forms;

namespace W0ltSpecs
{
    public class SettingsForm : Form
    {
        private AppSettings _settings;
        private bool _isUpdating;
        private ComboBox cmbLanguage;
        private ComboBox cmbTheme;
        private ComboBox cmbViewMode;
        private Button btnSave;
        private Button btnCancel;
        private Label lblTitle;
        private Label lblLanguage;
        private Label lblTheme;
        private Label lblViewMode;

        public AppSettings ResultSettings { get; private set; }

        public SettingsForm(AppSettings current)
        {
            _settings = new AppSettings
            {
                Language = current != null ? current.Language : AppLanguage.Turkish,
                Theme = current != null ? current.Theme : AppTheme.Dark,
                ViewMode = current != null ? current.ViewMode : AppViewMode.List
            };
            ResultSettings = _settings;

            InitializeUI();
            RefreshTextsAndTheme();
        }

        private void InitializeUI()
        {
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(375, 255);
            this.Font = new Font("Segoe UI", 9.5F);

            lblTitle = new Label
            {
                Location = new Point(20, 16),
                AutoSize = true,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold)
            };

            lblLanguage = new Label
            {
                Location = new Point(20, 58),
                Size = new Size(125, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };

            cmbLanguage = new ComboBox
            {
                Location = new Point(150, 56),
                Size = new Size(203, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cmbLanguage.Items.AddRange(new object[] { "Türkçe", "English" });
            cmbLanguage.SelectedIndex = _settings.Language == AppLanguage.Turkish ? 0 : 1;
            cmbLanguage.SelectedIndexChanged += (s, e) =>
            {
                if (_isUpdating || cmbLanguage.SelectedIndex < 0) return;
                _settings.Language = cmbLanguage.SelectedIndex == 0 ? AppLanguage.Turkish : AppLanguage.English;
                RefreshTextsAndTheme();
            };

            lblTheme = new Label
            {
                Location = new Point(20, 98),
                Size = new Size(125, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };

            cmbTheme = new ComboBox
            {
                Location = new Point(150, 96),
                Size = new Size(203, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cmbTheme.Items.AddRange(new object[] { "Koyu (Dark)", "Açık (Light)" });
            cmbTheme.SelectedIndex = _settings.Theme == AppTheme.Dark ? 0 : 1;
            cmbTheme.SelectedIndexChanged += (s, e) =>
            {
                if (_isUpdating || cmbTheme.SelectedIndex < 0) return;
                _settings.Theme = cmbTheme.SelectedIndex == 0 ? AppTheme.Dark : AppTheme.Light;
                RefreshTextsAndTheme();
            };

            lblViewMode = new Label
            {
                Location = new Point(20, 138),
                Size = new Size(125, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };

            cmbViewMode = new ComboBox
            {
                Location = new Point(150, 136),
                Size = new Size(203, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cmbViewMode.Items.AddRange(new object[] { "Liste (Alt Alta)", "Kare Kare (Izgara)" });
            cmbViewMode.SelectedIndex = _settings.ViewMode == AppViewMode.Grid ? 1 : 0;
            cmbViewMode.SelectedIndexChanged += (s, e) =>
            {
                if (_isUpdating || cmbViewMode.SelectedIndex < 0) return;
                _settings.ViewMode = cmbViewMode.SelectedIndex == 1 ? AppViewMode.Grid : AppViewMode.List;
                RefreshTextsAndTheme();
            };

            btnSave = new Button
            {
                Location = new Point(163, 194),
                Size = new Size(92, 34),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) =>
            {
                _settings.Save();
                ResultSettings = _settings;
                this.DialogResult = DialogResult.OK;
                this.Close();
            };

            btnCancel = new Button
            {
                Location = new Point(261, 194),
                Size = new Size(92, 34),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Click += (s, e) =>
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            this.Controls.Add(lblTitle);
            this.Controls.Add(lblLanguage);
            this.Controls.Add(cmbLanguage);
            this.Controls.Add(lblTheme);
            this.Controls.Add(cmbTheme);
            this.Controls.Add(lblViewMode);
            this.Controls.Add(cmbViewMode);
            this.Controls.Add(btnSave);
            this.Controls.Add(btnCancel);
        }

        private void RefreshTextsAndTheme()
        {
            _isUpdating = true;
            try
            {
                bool isTr = _settings.Language == AppLanguage.Turkish;
                bool isDark = _settings.Theme == AppTheme.Dark;
                bool isGrid = _settings.ViewMode == AppViewMode.Grid;

                this.Text = isTr ? "W0ltSpecs — Ayarlar" : "W0ltSpecs — Settings";
                lblTitle.Text = isTr ? "Ayarlar" : "Settings";
                lblLanguage.Text = isTr ? "Dil:" : "Language:";
                lblTheme.Text = isTr ? "Tema:" : "Theme:";
                lblViewMode.Text = isTr ? "Görünüm:" : "View Mode:";
                btnSave.Text = isTr ? "Kaydet" : "Save";
                btnCancel.Text = isTr ? "İptal" : "Cancel";

                cmbTheme.Items[0] = isTr ? "Koyu (Dark)" : "Dark";
                cmbTheme.Items[1] = isTr ? "Açık (Light)" : "Light";
                cmbTheme.SelectedIndex = isDark ? 0 : 1;

                cmbViewMode.Items[0] = isTr ? "Liste (Alt Alta)" : "List (Vertical)";
                cmbViewMode.Items[1] = isTr ? "Kare Kare (Izgara)" : "Grid (Tiles)";
                cmbViewMode.SelectedIndex = isGrid ? 1 : 0;

                cmbLanguage.SelectedIndex = isTr ? 0 : 1;

                Color bg = isDark ? Color.FromArgb(24, 24, 30) : Color.FromArgb(248, 250, 252);
                Color fg = isDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(15, 23, 42);
                Color acc = isDark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(2, 132, 199);
                Color inp = isDark ? Color.FromArgb(39, 39, 48) : Color.White;
                Color canBg = isDark ? Color.FromArgb(45, 45, 56) : Color.FromArgb(226, 232, 240);

                this.BackColor = bg;
                lblTitle.ForeColor = acc;
                lblLanguage.ForeColor = fg;
                lblTheme.ForeColor = fg;
                lblViewMode.ForeColor = fg;
                cmbLanguage.BackColor = inp;
                cmbLanguage.ForeColor = fg;
                cmbTheme.BackColor = inp;
                cmbTheme.ForeColor = fg;
                cmbViewMode.BackColor = inp;
                cmbViewMode.ForeColor = fg;
                btnSave.BackColor = Color.FromArgb(2, 132, 199);
                btnSave.ForeColor = Color.White;
                btnCancel.BackColor = canBg;
                btnCancel.ForeColor = fg;
            }
            finally
            {
                _isUpdating = false;
            }
        }
    }
}
