namespace Media_Status
{
    partial class AboutForm
    {
        private System.ComponentModel.IContainer components = null;

        private System.Windows.Forms.Label lblTitle;
        private System.Windows.Forms.Label lblVersion;
        private System.Windows.Forms.RichTextBox lblInfo;
        private System.Windows.Forms.Button btnClose;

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
            lblTitle = new Label();
            lblVersion = new Label();
            lblInfo = new RichTextBox();
            btnClose = new Button();
            btnSupport = new Button();
            SuspendLayout();
            // 
            // lblTitle
            // 
            lblTitle.AutoSize = true;
            lblTitle.Font = new Font("Segoe UI", 16F, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(20, 9);
            lblTitle.Name = "lblTitle";
            lblTitle.Size = new Size(148, 30);
            lblTitle.TabIndex = 0;
            lblTitle.Text = "Media Status";
            // 
            // lblVersion
            // 
            lblVersion.AutoSize = true;
            lblVersion.Font = new Font("Segoe UI", 10F);
            lblVersion.ForeColor = Color.Gainsboro;
            lblVersion.Location = new Point(22, 49);
            lblVersion.Name = "lblVersion";
            lblVersion.Size = new Size(54, 19);
            lblVersion.TabIndex = 1;
            lblVersion.Text = "Version";
            // 
            // lblInfo
            // 
            lblInfo.BackColor = Color.FromArgb(45, 45, 48);
            lblInfo.BorderStyle = BorderStyle.None;
            lblInfo.Font = new Font("Segoe UI", 10F);
            lblInfo.ForeColor = Color.White;
            lblInfo.Location = new Point(29, 76);
            lblInfo.Name = "lblInfo";
            lblInfo.ReadOnly = true;
            lblInfo.Size = new Size(668, 452);
            lblInfo.TabIndex = 2;
            lblInfo.TabStop = false;
            lblInfo.Text = "";
            // 
            // btnClose
            // 
            btnClose.BackColor = Color.FromArgb(60, 64, 67);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.ForeColor = Color.White;
            btnClose.Location = new Point(597, 551);
            btnClose.Name = "btnClose";
            btnClose.Size = new Size(100, 32);
            btnClose.TabIndex = 3;
            btnClose.Text = "Close";
            btnClose.UseVisualStyleBackColor = false;
            btnClose.Click += btnClose_Click;
            // 
            // btnSupport
            // 
            btnSupport.BackColor = Color.FromArgb(60, 64, 67);
            btnSupport.FlatStyle = FlatStyle.Flat;
            btnSupport.ForeColor = Color.White;
            btnSupport.Location = new Point(387, 551);
            btnSupport.Name = "btnSupport";
            btnSupport.Size = new Size(194, 32);
            btnSupport.TabIndex = 4;
            btnSupport.Text = "Support (buy me a tea)";
            btnSupport.UseVisualStyleBackColor = false;
            btnSupport.Click += btnSupport_Click;
            // 
            // AboutForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = Color.FromArgb(45, 45, 48);
            ClientSize = new Size(719, 595);
            Controls.Add(btnSupport);
            Controls.Add(lblTitle);
            Controls.Add(lblVersion);
            Controls.Add(lblInfo);
            Controls.Add(btnClose);
            ForeColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "AboutForm";
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = "About Media Status";
            ResumeLayout(false);
            PerformLayout();
        }

        private Button btnSupport;
    }
}