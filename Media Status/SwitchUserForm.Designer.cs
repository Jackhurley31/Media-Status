namespace Media_Status
{
    partial class SwitchUserForm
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
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(SwitchUserForm));
            grpUser = new GroupBox();
            cmbUsers = new ComboBox();
            lblSelect = new Label();
            btnAdd = new Button();
            btnRemove = new Button();
            btnSwitch = new Button();
            btnCancel = new Button();
            grpUser.SuspendLayout();
            SuspendLayout();
            // 
            // grpUser
            // 
            grpUser.Controls.Add(cmbUsers);
            grpUser.Controls.Add(lblSelect);
            grpUser.Location = new Point(14, 14);
            grpUser.Margin = new Padding(4, 3, 4, 3);
            grpUser.Name = "grpUser";
            grpUser.Padding = new Padding(4, 3, 4, 3);
            grpUser.Size = new Size(390, 95);
            grpUser.TabIndex = 0;
            grpUser.TabStop = false;
            grpUser.Text = "Active Profile";
            // 
            // cmbUsers
            // 
            cmbUsers.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbUsers.FormattingEnabled = true;
            cmbUsers.Location = new Point(21, 50);
            cmbUsers.Margin = new Padding(4, 3, 4, 3);
            cmbUsers.Name = "cmbUsers";
            cmbUsers.Size = new Size(348, 23);
            cmbUsers.TabIndex = 1;
            // 
            // lblSelect
            // 
            lblSelect.AutoSize = true;
            lblSelect.Location = new Point(18, 27);
            lblSelect.Margin = new Padding(4, 0, 4, 0);
            lblSelect.Name = "lblSelect";
            lblSelect.Size = new Size(115, 15);
            lblSelect.TabIndex = 0;
            lblSelect.Text = "Select User Account:";
            // 
            // btnAdd
            // 
            btnAdd.Location = new Point(14, 125);
            btnAdd.Margin = new Padding(4, 3, 4, 3);
            btnAdd.Name = "btnAdd";
            btnAdd.Size = new Size(80, 29);
            btnAdd.TabIndex = 1;
            btnAdd.Text = "Add User";
            btnAdd.UseVisualStyleBackColor = true;
            // 
            // btnRemove
            // 
            btnRemove.Location = new Point(101, 125);
            btnRemove.Margin = new Padding(4, 3, 4, 3);
            btnRemove.Name = "btnRemove";
            btnRemove.Size = new Size(80, 29);
            btnRemove.TabIndex = 2;
            btnRemove.Text = "Remove";
            btnRemove.UseVisualStyleBackColor = true;
            // 
            // btnSwitch
            // 
            btnSwitch.DialogResult = DialogResult.OK;
            btnSwitch.Location = new Point(226, 125);
            btnSwitch.Margin = new Padding(4, 3, 4, 3);
            btnSwitch.Name = "btnSwitch";
            btnSwitch.Size = new Size(88, 29);
            btnSwitch.TabIndex = 3;
            btnSwitch.Text = "Switch";
            btnSwitch.UseVisualStyleBackColor = true;
            // 
            // btnCancel
            // 
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Location = new Point(321, 125);
            btnCancel.Margin = new Padding(4, 3, 4, 3);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new Size(88, 29);
            btnCancel.TabIndex = 4;
            btnCancel.Text = "Cancel";
            btnCancel.UseVisualStyleBackColor = true;
            // 
            // SwitchUserForm
            // 
            AcceptButton = btnSwitch;
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = btnCancel;
            ClientSize = new Size(418, 166);
            Controls.Add(btnCancel);
            Controls.Add(btnSwitch);
            Controls.Add(btnRemove);
            Controls.Add(btnAdd);
            Controls.Add(grpUser);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Icon = (Icon)resources.GetObject("$this.Icon");
            Margin = new Padding(4, 3, 4, 3);
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "SwitchUserForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Switch User Profile";
            grpUser.ResumeLayout(false);
            grpUser.PerformLayout();
            ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.GroupBox grpUser;
        private System.Windows.Forms.Label lblSelect;
        private System.Windows.Forms.ComboBox cmbUsers;
        private System.Windows.Forms.Button btnAdd;
        private System.Windows.Forms.Button btnRemove;
        private System.Windows.Forms.Button btnSwitch;
        private System.Windows.Forms.Button btnCancel;
    }
}