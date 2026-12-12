namespace Media_Status
{
    partial class RestoreBackupForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(RestoreBackupForm));
            lblInfo = new Label();
            lstBackups = new ListBox();
            chkUseAsMaster = new CheckBox();
            btnRestore = new Button();
            btnCancel = new Button();
            SuspendLayout();
            // 
            // lblInfo
            // 
            lblInfo.AutoSize = true;
            lblInfo.Location = new Point(15, 15);
            lblInfo.Name = "lblInfo";
            lblInfo.Size = new Size(399, 15);
            lblInfo.TabIndex = 0;
            lblInfo.Text = "Select a backup file to restore your watched history, favorites, and settings:";
            // 
            // lstBackups
            // 
            lstBackups.FormattingEnabled = true;
            lstBackups.Location = new Point(15, 40);
            lstBackups.Name = "lstBackups";
            lstBackups.Size = new Size(475, 244);
            lstBackups.TabIndex = 1;
            // 
            // chkUseAsMaster
            // 
            chkUseAsMaster.AutoSize = true;
            chkUseAsMaster.Checked = true;
            chkUseAsMaster.CheckState = CheckState.Checked;
            chkUseAsMaster.Location = new Point(15, 295);
            chkUseAsMaster.Name = "chkUseAsMaster";
            chkUseAsMaster.Size = new Size(299, 19);
            chkUseAsMaster.TabIndex = 2;
            chkUseAsMaster.Text = "Overwrite & set this backup as active Master database";
            chkUseAsMaster.UseVisualStyleBackColor = true;
            // 
            // btnRestore
            // 
            btnRestore.Location = new Point(305, 335);
            btnRestore.Name = "btnRestore";
            btnRestore.Size = new Size(90, 30);
            btnRestore.TabIndex = 3;
            btnRestore.Text = "Restore";
            btnRestore.UseVisualStyleBackColor = true;
            btnRestore.Click += btnRestore_Click;
            // 
            // btnCancel
            // 
            btnCancel.Location = new Point(400, 335);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new Size(90, 30);
            btnCancel.TabIndex = 4;
            btnCancel.Text = "Cancel";
            btnCancel.UseVisualStyleBackColor = true;
            btnCancel.Click += btnCancel_Click;
            // 
            // RestoreBackupForm
            // 
            AcceptButton = btnRestore;
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = btnCancel;
            ClientSize = new Size(510, 385);
            Controls.Add(btnCancel);
            Controls.Add(btnRestore);
            Controls.Add(chkUseAsMaster);
            Controls.Add(lstBackups);
            Controls.Add(lblInfo);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Icon = (Icon)resources.GetObject("$this.Icon");
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "RestoreBackupForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Restore Database Backup";
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.Label lblInfo;
        private System.Windows.Forms.ListBox lstBackups;
        private System.Windows.Forms.CheckBox chkUseAsMaster;
        private System.Windows.Forms.Button btnRestore;
        private System.Windows.Forms.Button btnCancel;
    }
}