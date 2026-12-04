using MediaControlApp;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Media_Status
{
    public partial class AboutForm : Form
    {
        private bool _darkMode;

        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd,
            int attr,
            ref int attrValue,
            int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        public AboutForm(bool darkMode)
        {
            InitializeComponent();

            _darkMode = darkMode;

            ApplyDarkMode(_darkMode);

            var settings = AppConfig.Load();

            try
            {
                OptionsForm.FontHelper.ApplyFontToForm(
                    this,
                    settings.UIFontSize,
                    settings.UIFontFamily);
            }
            catch
            {
                // Fallback if font settings fail
            }

            lblVersion.Text = $"Version: {Application.ProductVersion.Split('+')[0]}";

            lblInfo.Text =
@"Built by Jack Hurley

Media Status is a lightweight media library manager designed for VLC Media Player. It helps organise local media collections, track watch progress, 
manage resume positions, and maintain a structured library without requiring a media server.

Features
• Multi-user watched tracking • Resume playback support 
• VLC integration 
• Automatic poster artwork 
• Auto Rename tools 
• Media organisation utilities 
• Continue, Recently Added and Watched library views

Metadata Providers
• TVMaze (TV Shows) 
• TMDb (Films)

Attribution
This product uses the TVMaze API but is not endorsed or certified by TVMaze.
This product uses the TMDb API but is not endorsed or certified by TMDb.

Support Development
If you enjoy using Media Status and would like to support future development, consider buying me a tea.
";
        }

        private void ApplyDarkMode(bool enabled)
        {
            Color backColor =
                enabled
                    ? Color.FromArgb(30, 30, 30)
                    : SystemColors.Control;

            Color textColor =
                enabled
                    ? Color.White
                    : Color.Black;

            Color buttonBackColor =
                enabled
                    ? Color.FromArgb(50, 50, 50)
                    : SystemColors.ControlLight;

            Color buttonBorderColor =
                enabled
                    ? Color.FromArgb(70, 70, 70)
                    : Color.Gray;

            BackColor = backColor;

            lblTitle.ForeColor = textColor;
            lblVersion.ForeColor = textColor;

            lblInfo.BackColor =
                enabled
                    ? Color.FromArgb(45, 45, 45)
                    : Color.White;

            lblInfo.ForeColor = textColor;

            btnClose.FlatStyle =
                enabled
                    ? FlatStyle.Flat
                    : FlatStyle.Standard;

            btnClose.BackColor = buttonBackColor;
            btnClose.ForeColor = textColor;

            btnClose.FlatAppearance.BorderColor =
                buttonBorderColor;

            btnClose.FlatAppearance.MouseOverBackColor =
                Color.FromArgb(65, 65, 65);

            btnClose.FlatAppearance.MouseDownBackColor =
                Color.FromArgb(80, 80, 80);

            // Dark title bar like OptionsForm
            if (Environment.OSVersion.Platform == PlatformID.Win32NT &&
                Environment.OSVersion.Version.Major >= 10)
            {
                int darkModeEnabled = enabled ? 1 : 0;

                if (DwmSetWindowAttribute(
                        this.Handle,
                        DWMWA_USE_IMMERSIVE_DARK_MODE,
                        ref darkModeEnabled,
                        sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(
                        this.Handle,
                        DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1,
                        ref darkModeEnabled,
                        sizeof(int));
                }
            }
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void btnSupport_Click(object sender, EventArgs e)
        {
            //Ko-fi username link
            string url = "https://ko-fi.com/jackhurley";

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(
                    this,
                    $"Could not open browser: {ex.Message}",
                    "Error",
                    MessageBoxButtons.OK,
                    _darkMode
                );
            }
        }
    }
}