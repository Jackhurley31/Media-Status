using Media_Status;
using Media_Status.Properties;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;


namespace MediaStatus
{
    public partial class AutoRenameSettingsForm : Form
    {
        public string CustomFormatPattern => txtCustomFormat.Text;
        public bool IncludeShow => itemIncludeShow.Checked;
        public bool PadNumbers => itemPadNumbers.Checked;
        public bool ReplaceWithSpaces => itemReplaceWithSpaces.Checked;
        public bool ReplaceDots => itemReplaceDots.Checked;
        public bool RemoveSpecial => itemRemoveSpecial.Checked;



        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private void ApplyTitleBarDarkMode(bool enabled)
        {
            if (!IsHandleCreated) return;

            int useImmersiveDarkMode = enabled ? 1 : 0;
            IntPtr hwnd = this.Handle;

            if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useImmersiveDarkMode, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useImmersiveDarkMode, sizeof(int));
            }
        }





        public AutoRenameSettingsForm(bool darkMode = false)
        {
            InitializeComponent();

            if (darkMode)
            {
                HandleCreated += (s, e) => ApplyTitleBarDarkMode(true);
                ApplyTitleBarDarkMode(true);
                ApplyDarkModeToSettingsForm(this);
            }

            AttachEvents();
            UpdatePreview();
        }

        private void AttachEvents()
        {
            btnTagShow.Click += (s, e) => InsertTag("{Show}");
            btnTagSeason.Click += (s, e) => InsertTag("{Season}");
            btnTagEpisode.Click += (s, e) => InsertTag("{Episode}");
            btnTagTitle.Click += (s, e) => InsertTag("{Title}");

            txtCustomFormat.TextChanged += (s, e) => UpdatePreview();
            itemIncludeShow.CheckedChanged += (s, e) => UpdatePreview();
            itemPadNumbers.CheckedChanged += (s, e) => UpdatePreview();
            itemReplaceWithSpaces.CheckedChanged += (s, e) => UpdatePreview();
            itemReplaceDots.CheckedChanged += (s, e) => UpdatePreview();
            itemRemoveSpecial.CheckedChanged += (s, e) => UpdatePreview();
        }

        public void InsertTag(string tag)
        {
            int selectionStart = txtCustomFormat.SelectionStart;
            txtCustomFormat.Text = txtCustomFormat.Text.Insert(selectionStart, tag);
            txtCustomFormat.SelectionStart = selectionStart + tag.Length;
            txtCustomFormat.Focus();
        }

        private void UpdatePreview()
        {
            string show = itemIncludeShow.Checked ? "Breaking Bad" : string.Empty;
            int season = 1;
            int episode = 3;
            string title = "And_the_Bag's_in_the_River";
            string ext = ".mkv";

            string seasonStr = itemPadNumbers.Checked ? season.ToString("D2") : season.ToString();
            string episodeStr = itemPadNumbers.Checked ? episode.ToString("D2") : episode.ToString();

            string format = string.IsNullOrWhiteSpace(txtCustomFormat.Text)
                ? "{Show} - S{Season}E{Episode} - {Title}"
                : txtCustomFormat.Text;

            string formattedName = format
                .Replace("{Show}", show)
                .Replace("{Season}", seasonStr)
                .Replace("{Episode}", episodeStr)
                .Replace("{Title}", title);

            if (itemReplaceWithSpaces.Checked)
            {
                formattedName = formattedName.Replace('_', ' ');
            }

            if (itemReplaceDots.Checked)
            {
                formattedName = formattedName.Replace('.', ' ');
            }

            if (itemRemoveSpecial.Checked)
            {
                foreach (char invalidChar in Path.GetInvalidFileNameChars())
                {
                    formattedName = formattedName.Replace(invalidChar.ToString(), string.Empty);
                }
            }

            formattedName = Regex.Replace(formattedName, @"\s+", " ").Trim();
            lblPreviewOutput.Text = $"Result:   {formattedName}{ext}";
        }

        private void ApplyDarkModeToSettingsForm(Control parent)
        {
            Color darkBg = Color.FromArgb(32, 32, 32);      // Main background
            Color textFg = Color.FromArgb(240, 240, 240);   // Primary text
            Color buttonBg = Color.FromArgb(60, 60, 65);    // Button background
            Color buttonHover = Color.FromArgb(80, 80, 85); // Button hover background
            Color borderColor = Color.FromArgb(90, 90, 90); // Subtle borders

            this.BackColor = darkBg;
            this.ForeColor = textFg;

            foreach (Control control in parent.Controls)
            {
                switch (control)
                {
                    case GroupBox gb:
                        gb.ForeColor = textFg;
                        gb.BackColor = darkBg;
                        ApplyDarkModeToSettingsForm(gb);
                        break;

                    case Button btn:
                        btn.FlatStyle = FlatStyle.Flat;
                        btn.BackColor = buttonBg;
                        btn.ForeColor = textFg;
                        btn.FlatAppearance.BorderColor = borderColor;
                        btn.FlatAppearance.BorderSize = 1;
                        btn.FlatAppearance.MouseOverBackColor = buttonHover;
                        break;

                    case TextBox txt:
                        txt.BackColor = Color.FromArgb(24, 24, 24);
                        txt.ForeColor = textFg;
                        txt.BorderStyle = BorderStyle.FixedSingle;
                        break;

                    case CheckBox chk:
                        chk.ForeColor = textFg;
                        chk.BackColor = Color.Transparent;
                        break;

                    case Label lbl:
                        if (lbl.ForeColor == Color.Black || lbl.ForeColor == SystemColors.ControlText)
                        {
                            lbl.ForeColor = textFg;
                        }
                        break;

                    case Panel pnl:
                        pnl.BackColor = darkBg;
                        ApplyDarkModeToSettingsForm(pnl);
                        break;

                    case ListBox lst:
                        lst.BackColor = Color.FromArgb(24, 24, 24);
                        lst.ForeColor = textFg;
                        lst.BorderStyle = BorderStyle.FixedSingle;
                        break;
                }

                if (control.HasChildren && !(control is GroupBox) && !(control is Panel))
                {
                    ApplyDarkModeToSettingsForm(control);
                }
            }
        }

        private void AutoRenameSettingsForm_Load(object? sender, EventArgs e)
        {
            var settings = Media_Status.AppConfig.Load();

            txtCustomFormat.Text = string.IsNullOrWhiteSpace(settings.RenameFormatPattern)
                ? "{Show} - S{Season}E{Episode} - {Title}"
                : settings.RenameFormatPattern;

            itemIncludeShow.Checked = settings.RenameIncludeShow;
            itemPadNumbers.Checked = settings.RenamePadNumbers;
            itemReplaceWithSpaces.Checked = settings.RenameReplaceWithSpaces;
            itemReplaceDots.Checked = settings.RenameReplaceDots;
            itemRemoveSpecial.Checked = settings.RenameRemoveSpecial;



            lstJunkTags.Items.Clear();

            foreach (string tag in JunkTagManager.Load())
            {
                lstJunkTags.Items.Add(tag);
            }



            UpdatePreview();
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            var settings = Media_Status.AppConfig.Load();

            settings.RenameFormatPattern = txtCustomFormat.Text;
            settings.RenameIncludeShow = itemIncludeShow.Checked;
            settings.RenamePadNumbers = itemPadNumbers.Checked;
            settings.RenameReplaceWithSpaces = itemReplaceWithSpaces.Checked;
            settings.RenameReplaceDots = itemReplaceDots.Checked;
            settings.RenameRemoveSpecial = itemRemoveSpecial.Checked;






            Media_Status.AppConfig.Save(settings);
            Media_Status.JunkTagManager.Save(
                lstJunkTags.Items
                    .Cast<string>()
                    .ToList());

            // Persists cleanly to local C: drive JSON
        }




    

        private void btnAddJunk_Click_1(object sender, EventArgs e)
        {
            string tag = txtJunkTag.Text.Trim();

            if (string.IsNullOrWhiteSpace(tag))
                return;

            if (!lstJunkTags.Items.Contains(tag))
            {
                lstJunkTags.Items.Add(tag);
            }

            txtJunkTag.Clear();
            txtJunkTag.Focus();
        }

        private void btnRemoveJunk_Click_1(object sender, EventArgs e)
        {
            if (lstJunkTags.SelectedItem == null)
                return;

            string tag = lstJunkTags.SelectedItem.ToString();

            if (DarkMessageBox.Show(
                this,
                $"Are you sure you want to remove '{tag}'?",
                "Remove Junk Tag",
                MessageBoxButtons.YesNo,
                true) == DialogResult.Yes)
            {
                lstJunkTags.Items.Remove(lstJunkTags.SelectedItem);
            }
        }
    }
}