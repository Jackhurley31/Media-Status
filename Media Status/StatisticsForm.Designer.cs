using System.Drawing;
using System.Windows.Forms;

namespace MediaControlApp
{
    partial class StatisticsForm
    {
        private System.ComponentModel.IContainer components = null;

        private Panel topPanel;
        private Label lblUser;
        private ComboBox cmbUserFilter;
        private RichTextBox rtbSummary;
        private Label lblBreakdown;
        private ListView lvShows;
        private ColumnHeader colShow;
        private ColumnHeader colEpisodes;
        private ColumnHeader colWatched;
        private ColumnHeader colRewatches;
        private ColumnHeader colCompletion;
        private ColumnHeader colRemaining;
        private Panel bottomPanel;
        private Button btnClose;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(StatisticsForm));
            topPanel = new Panel();
            lblUser = new Label();
            cmbUserFilter = new ComboBox();
            rtbSummary = new RichTextBox();
            lblBreakdown = new Label();
            lvShows = new ListView();
            colShow = new ColumnHeader();
            colEpisodes = new ColumnHeader();
            colWatched = new ColumnHeader();
            colRewatches = new ColumnHeader();
            colCompletion = new ColumnHeader();
            colRemaining = new ColumnHeader();
            bottomPanel = new Panel();
            btnClose = new Button();
            topPanel.SuspendLayout();
            bottomPanel.SuspendLayout();
            SuspendLayout();
            // 
            // topPanel
            // 
            topPanel.Controls.Add(lblUser);
            topPanel.Controls.Add(cmbUserFilter);
            topPanel.Dock = DockStyle.Top;
            topPanel.Location = new Point(0, 0);
            topPanel.Name = "topPanel";
            topPanel.Padding = new Padding(12, 8, 12, 8);
            topPanel.Size = new Size(664, 44);
            topPanel.TabIndex = 3;
            // 
            // lblUser
            // 
            lblUser.AutoSize = true;
            lblUser.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            lblUser.Location = new Point(12, 12);
            lblUser.Name = "lblUser";
            lblUser.Size = new Size(84, 17);
            lblUser.TabIndex = 0;
            lblUser.Text = "User Profile:";
            // 
            // cmbUserFilter
            // 
            cmbUserFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbUserFilter.Font = new Font("Segoe UI", 9.5F);
            cmbUserFilter.Location = new Point(105, 9);
            cmbUserFilter.Name = "cmbUserFilter";
            cmbUserFilter.Size = new Size(180, 25);
            cmbUserFilter.TabIndex = 1;
            cmbUserFilter.SelectedIndexChanged += cmbUserFilter_SelectedIndexChanged;
            // 
            // rtbSummary
            // 
            rtbSummary.BorderStyle = BorderStyle.None;
            rtbSummary.Dock = DockStyle.Top;
            rtbSummary.Font = new Font("Segoe UI", 9.75F);
            rtbSummary.Location = new Point(0, 44);
            rtbSummary.Name = "rtbSummary";
            rtbSummary.ReadOnly = true;
            rtbSummary.Size = new Size(664, 235);
            rtbSummary.TabIndex = 2;
            rtbSummary.Text = "";
            // 
            // lblBreakdown
            // 
            lblBreakdown.Dock = DockStyle.Top;
            lblBreakdown.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            lblBreakdown.Location = new Point(0, 279);
            lblBreakdown.Name = "lblBreakdown";
            lblBreakdown.Padding = new Padding(12, 4, 0, 0);
            lblBreakdown.Size = new Size(664, 26);
            lblBreakdown.TabIndex = 1;
            lblBreakdown.Text = "Show Breakdown (by Watch Progress)";
            // 
            // lvShows
            // 
            lvShows.BorderStyle = BorderStyle.FixedSingle;
            lvShows.Columns.AddRange(new ColumnHeader[] { colShow, colEpisodes, colWatched, colRewatches, colCompletion, colRemaining });
            lvShows.Dock = DockStyle.Fill;
            lvShows.Font = new Font("Segoe UI", 9.25F);
            lvShows.FullRowSelect = true;
            lvShows.Location = new Point(0, 305);
            lvShows.Name = "lvShows";
            lvShows.Size = new Size(664, 170);
            lvShows.TabIndex = 0;
            lvShows.UseCompatibleStateImageBehavior = false;
            lvShows.View = View.Details;
            // 
            // colShow
            // 
            colShow.Text = "Show";
            colShow.Width = 220;
            // 
            // colEpisodes
            // 
            colEpisodes.Text = "Episodes";
            colEpisodes.Width = 85;
            // 
            // colWatched
            // 
            colWatched.Text = "Watched";
            colWatched.Width = 85;
            // 
            // colRewatches
            // 
            colRewatches.Text = "Rewatches";
            colRewatches.Width = 85;
            // 
            // colCompletion
            // 
            colCompletion.Text = "Completion";
            colCompletion.Width = 90;
            // 
            // colRemaining
            // 
            colRemaining.Text = "Remaining Time";
            colRemaining.Width = 130;
            // 
            // bottomPanel
            // 
            bottomPanel.Controls.Add(btnClose);
            bottomPanel.Dock = DockStyle.Bottom;
            bottomPanel.Location = new Point(0, 475);
            bottomPanel.Name = "bottomPanel";
            bottomPanel.Padding = new Padding(10);
            bottomPanel.Size = new Size(664, 46);
            bottomPanel.TabIndex = 4;
            // 
            // btnClose
            // 
            btnClose.DialogResult = DialogResult.OK;
            btnClose.Dock = DockStyle.Right;
            btnClose.Location = new Point(559, 10);
            btnClose.Name = "btnClose";
            btnClose.Size = new Size(95, 26);
            btnClose.TabIndex = 0;
            btnClose.Text = "Close";
            // 
            // StatisticsForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(664, 521);
            Controls.Add(lvShows);
            Controls.Add(lblBreakdown);
            Controls.Add(rtbSummary);
            Controls.Add(topPanel);
            Controls.Add(bottomPanel);
            Icon = (Icon)resources.GetObject("$this.Icon");
            MinimizeBox = false;
            MinimumSize = new Size(560, 440);
            Name = "StatisticsForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Library & Watch Statistics";
            topPanel.ResumeLayout(false);
            topPanel.PerformLayout();
            bottomPanel.ResumeLayout(false);
            ResumeLayout(false);
        }
    }
}