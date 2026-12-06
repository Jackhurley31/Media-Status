using System.Drawing;
using System.Windows.Forms;

namespace MediaControlApp.Forms
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        private SplitContainer splitMain;
        private TreeView treeShows;
        private ListView listEpisodes;

        private ColumnHeader colName;
        private ColumnHeader colSeason;
        private ColumnHeader colEpisode;
        private ColumnHeader colDuration;
        private ColumnHeader colWatched;
        private ColumnHeader colDateModified;

        private TableLayoutPanel layoutBottomPanel;
        private FlowLayoutPanel flowLayoutPanel1;
        private FlowLayoutPanel flowLayoutPanel2;
        private FlowLayoutPanel flowLayoutPanel3;
        private GroupBox gbActions;
        private FlowLayoutPanel flowActionsInner;

        private Button btnRefresh;
        private Button OpenFileLocation;
        private Label label1;
        private TextBox txtSearch;
        private Button btnCollapseAll;
        private Button BtnFavourite;
        private Button btnMarkWatched;
        private Button btnArchive;
        private Button btnDelete;
        private Button btnPlay;
        private Label lblStatus;
        private Button btnStop;
        private Button btnOrganiz;
        private Button btnResume;
        private Button btnoptions;
        private Button btnShutdownOptions;
        private CheckBox chkSubtitles;

        protected override void Dispose(bool disposing)
        {
            if (disposing && components != null)
                components.Dispose(); base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            GroupBox groupBox1;
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            tableLayoutPanel1 = new TableLayoutPanel();
            label4 = new Label();
            lblCurrentUser = new Label();
            version = new Label();
            lbl_External_Links = new Label();
            BtnCheckTVMAZE = new Button();
            BtnCheckIMDb = new Button();
            label3 = new Label();
            label2 = new Label();
            splitMain = new SplitContainer();
            splitContainer1 = new SplitContainer();
            picPoster = new PictureBox();
            treeShows = new TreeView();
            listEpisodes = new ListView();
            colName = new ColumnHeader();
            colSeason = new ColumnHeader();
            colEpisode = new ColumnHeader();
            colDuration = new ColumnHeader();
            colWatched = new ColumnHeader();
            colDateModified = new ColumnHeader();
            txtEpisodeSummary = new RichTextBox();
            layoutBottomPanel = new TableLayoutPanel();
            flowLayoutPanel2 = new FlowLayoutPanel();
            label1 = new Label();
            txtSearch = new TextBox();
            OpenFileLocation = new Button();
            flowLayoutPanel3 = new FlowLayoutPanel();
            btnDelete = new Button();
            btnArchive = new Button();
            btnMarkWatched = new Button();
            btnResume = new Button();
            btnPlay = new Button();
            btnStop = new Button();
            flowLayoutPanel1 = new FlowLayoutPanel();
            btnCollapseAll = new Button();
            btnoptions = new Button();
            BtnFavourite = new Button();
            btnRefresh = new Button();
            btnOrganiz = new Button();
            lblStatus = new Label();
            btnRandomPick = new Button();
            btnRewatch = new Button();
            BtnAutoRename = new Button();
            btnAbout = new Button();
            gbActions = new GroupBox();
            flowActionsInner = new FlowLayoutPanel();
            gb_action_setting2 = new GroupBox();
            BtnSwitchUser = new Button();
            btnShutdownOptions = new Button();
            gb_action_setting1 = new GroupBox();
            chkFullscreen = new CheckBox();
            chkSubtitles = new CheckBox();
            cmbScreens = new ComboBox();
            groupBox1 = new GroupBox();
            groupBox1.SuspendLayout();
            tableLayoutPanel1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)splitMain).BeginInit();
            splitMain.Panel1.SuspendLayout();
            splitMain.Panel2.SuspendLayout();
            splitMain.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();
            splitContainer1.Panel1.SuspendLayout();
            splitContainer1.Panel2.SuspendLayout();
            splitContainer1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)picPoster).BeginInit();
            layoutBottomPanel.SuspendLayout();
            flowLayoutPanel2.SuspendLayout();
            flowLayoutPanel3.SuspendLayout();
            flowLayoutPanel1.SuspendLayout();
            gbActions.SuspendLayout();
            flowActionsInner.SuspendLayout();
            gb_action_setting2.SuspendLayout();
            gb_action_setting1.SuspendLayout();
            SuspendLayout();
            // 
            // groupBox1
            // 
            groupBox1.AutoSize = true;
            groupBox1.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            groupBox1.Controls.Add(tableLayoutPanel1);
            groupBox1.Dock = DockStyle.Bottom;
            groupBox1.Location = new Point(0, 388);
            groupBox1.Name = "groupBox1";
            groupBox1.Size = new Size(327, 137);
            groupBox1.TabIndex = 8;
            groupBox1.TabStop = false;
            // 
            // tableLayoutPanel1
            // 
            tableLayoutPanel1.AutoSize = true;
            tableLayoutPanel1.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tableLayoutPanel1.BackColor = Color.Transparent;
            tableLayoutPanel1.CellBorderStyle = TableLayoutPanelCellBorderStyle.Single;
            tableLayoutPanel1.ColumnCount = 2;
            tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle());
            tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle());
            tableLayoutPanel1.Controls.Add(label4, 1, 1);
            tableLayoutPanel1.Controls.Add(lblCurrentUser, 1, 0);
            tableLayoutPanel1.Controls.Add(version, 0, 0);
            tableLayoutPanel1.Controls.Add(lbl_External_Links, 0, 1);
            tableLayoutPanel1.Controls.Add(BtnCheckTVMAZE, 0, 2);
            tableLayoutPanel1.Controls.Add(BtnCheckIMDb, 0, 3);
            tableLayoutPanel1.Controls.Add(label3, 1, 2);
            tableLayoutPanel1.Controls.Add(label2, 1, 3);
            tableLayoutPanel1.Dock = DockStyle.Fill;
            tableLayoutPanel1.ForeColor = Color.Black;
            tableLayoutPanel1.Location = new Point(3, 19);
            tableLayoutPanel1.Name = "tableLayoutPanel1";
            tableLayoutPanel1.RowCount = 6;
            tableLayoutPanel1.RowStyles.Add(new RowStyle());
            tableLayoutPanel1.RowStyles.Add(new RowStyle());
            tableLayoutPanel1.RowStyles.Add(new RowStyle());
            tableLayoutPanel1.RowStyles.Add(new RowStyle());
            tableLayoutPanel1.RowStyles.Add(new RowStyle());
            tableLayoutPanel1.RowStyles.Add(new RowStyle());
            tableLayoutPanel1.Size = new Size(321, 115);
            tableLayoutPanel1.TabIndex = 9;
            // 
            // label4
            // 
            label4.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            label4.AutoSize = true;
            label4.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            label4.Location = new Point(139, 17);
            label4.Name = "label4";
            label4.RightToLeft = RightToLeft.No;
            label4.Size = new Size(110, 15);
            label4.TabIndex = 12;
            label4.Text = "Metadata Sources:";
            // 
            // lblCurrentUser
            // 
            lblCurrentUser.AutoSize = true;
            lblCurrentUser.BackColor = Color.Transparent;
            lblCurrentUser.Location = new Point(139, 1);
            lblCurrentUser.Name = "lblCurrentUser";
            lblCurrentUser.Size = new Size(70, 15);
            lblCurrentUser.TabIndex = 7;
            lblCurrentUser.Text = "CurrentUser";
            // 
            // version
            // 
            version.AutoSize = true;
            version.BackColor = Color.Transparent;
            version.Location = new Point(4, 1);
            version.Name = "version";
            version.Size = new Size(45, 15);
            version.TabIndex = 8;
            version.Text = "version";
            // 
            // lbl_External_Links
            // 
            lbl_External_Links.AutoSize = true;
            lbl_External_Links.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lbl_External_Links.Location = new Point(4, 17);
            lbl_External_Links.Name = "lbl_External_Links";
            lbl_External_Links.Size = new Size(87, 15);
            lbl_External_Links.TabIndex = 9;
            lbl_External_Links.Text = "External Links:";
            // 
            // BtnCheckTVMAZE
            // 
            BtnCheckTVMAZE.AutoSize = true;
            BtnCheckTVMAZE.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BtnCheckTVMAZE.BackColor = SystemColors.Control;
            BtnCheckTVMAZE.Cursor = Cursors.Hand;
            BtnCheckTVMAZE.FlatStyle = FlatStyle.Flat;
            BtnCheckTVMAZE.Font = new Font("Arial", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            BtnCheckTVMAZE.ForeColor = SystemColors.ControlText;
            BtnCheckTVMAZE.Location = new Point(7, 36);
            BtnCheckTVMAZE.Margin = new Padding(6, 3, 6, 3);
            BtnCheckTVMAZE.MinimumSize = new Size(120, 28);
            BtnCheckTVMAZE.Name = "BtnCheckTVMAZE";
            BtnCheckTVMAZE.Padding = new Padding(6, 3, 6, 3);
            BtnCheckTVMAZE.Size = new Size(122, 33);
            BtnCheckTVMAZE.TabIndex = 5;
            BtnCheckTVMAZE.Text = "Search TVMAZE";
            BtnCheckTVMAZE.UseVisualStyleBackColor = false;
            BtnCheckTVMAZE.Click += BtnCheckTVMAZE_Click;
            // 
            // BtnCheckIMDb
            // 
            BtnCheckIMDb.AutoSize = true;
            BtnCheckIMDb.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BtnCheckIMDb.BackgroundImageLayout = ImageLayout.Center;
            BtnCheckIMDb.Cursor = Cursors.Hand;
            BtnCheckIMDb.FlatStyle = FlatStyle.Flat;
            BtnCheckIMDb.Font = new Font("Arial", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            BtnCheckIMDb.Location = new Point(7, 76);
            BtnCheckIMDb.Margin = new Padding(6, 3, 6, 3);
            BtnCheckIMDb.MinimumSize = new Size(120, 28);
            BtnCheckIMDb.Name = "BtnCheckIMDb";
            BtnCheckIMDb.Padding = new Padding(6, 3, 6, 3);
            BtnCheckIMDb.Size = new Size(120, 33);
            BtnCheckIMDb.TabIndex = 4;
            BtnCheckIMDb.Text = "Search IMDb";
            BtnCheckIMDb.Click += BtnCheckIMDb_Click;
            // 
            // label3
            // 
            label3.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            label3.AutoSize = true;
            label3.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            label3.Location = new Point(139, 42);
            label3.Name = "label3";
            label3.RightToLeft = RightToLeft.No;
            label3.Size = new Size(117, 30);
            label3.TabIndex = 11;
            label3.Text = "\r\nTVMaze (TV Shows)\r\n";
            // 
            // label2
            // 
            label2.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            label2.AutoSize = true;
            label2.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            label2.Location = new Point(139, 97);
            label2.Name = "label2";
            label2.RightToLeft = RightToLeft.No;
            label2.Size = new Size(80, 15);
            label2.TabIndex = 10;
            label2.Text = "TMDb (Films)";
            // 
            // splitMain
            // 
            splitMain.Dock = DockStyle.Fill;
            splitMain.FixedPanel = FixedPanel.Panel1;
            splitMain.Location = new Point(0, 0);
            splitMain.Name = "splitMain";
            // 
            // splitMain.Panel1
            // 
            splitMain.Panel1.Controls.Add(splitContainer1);
            splitMain.Panel1MinSize = 327;
            // 
            // splitMain.Panel2
            // 
            splitMain.Panel2.Controls.Add(listEpisodes);
            splitMain.Panel2.Controls.Add(txtEpisodeSummary);
            splitMain.Panel2.Controls.Add(layoutBottomPanel);
            splitMain.Panel2MinSize = 900;
            splitMain.Size = new Size(1340, 736);
            splitMain.SplitterDistance = 327;
            splitMain.TabIndex = 0;
            // 
            // splitContainer1
            // 
            splitContainer1.Dock = DockStyle.Fill;
            splitContainer1.FixedPanel = FixedPanel.Panel1;
            splitContainer1.Location = new Point(0, 0);
            splitContainer1.Name = "splitContainer1";
            splitContainer1.Orientation = Orientation.Horizontal;
            // 
            // splitContainer1.Panel1
            // 
            splitContainer1.Panel1.Controls.Add(picPoster);
            splitContainer1.Panel1MinSize = 50;
            // 
            // splitContainer1.Panel2
            // 
            splitContainer1.Panel2.Controls.Add(treeShows);
            splitContainer1.Panel2.Controls.Add(groupBox1);
            splitContainer1.Panel2MinSize = 20;
            splitContainer1.Size = new Size(327, 736);
            splitContainer1.SplitterDistance = 207;
            splitContainer1.TabIndex = 0;
            // 
            // picPoster
            // 
            picPoster.BackColor = SystemColors.Control;
            picPoster.Dock = DockStyle.Fill;
            picPoster.Location = new Point(0, 0);
            picPoster.Margin = new Padding(0);
            picPoster.Name = "picPoster";
            picPoster.Size = new Size(327, 207);
            picPoster.SizeMode = PictureBoxSizeMode.Zoom;
            picPoster.TabIndex = 1;
            picPoster.TabStop = false;
            // 
            // treeShows
            // 
            treeShows.Dock = DockStyle.Fill;
            treeShows.Font = new Font("Arial", 9F, FontStyle.Bold);
            treeShows.HideSelection = false;
            treeShows.Location = new Point(0, 0);
            treeShows.Name = "treeShows";
            treeShows.Size = new Size(327, 388);
            treeShows.TabIndex = 0;
            treeShows.AfterSelect += treeShows_AfterSelect;
            // 
            // listEpisodes
            // 
            listEpisodes.Columns.AddRange(new ColumnHeader[] { colName, colSeason, colEpisode, colDuration, colWatched, colDateModified });
            listEpisodes.Dock = DockStyle.Fill;
            listEpisodes.Font = new Font("Arial", 9F, FontStyle.Bold);
            listEpisodes.FullRowSelect = true;
            listEpisodes.GridLines = true;
            listEpisodes.Location = new Point(0, 0);
            listEpisodes.Name = "listEpisodes";
            listEpisodes.Size = new Size(1009, 405);
            listEpisodes.TabIndex = 0;
            listEpisodes.UseCompatibleStateImageBehavior = false;
            listEpisodes.View = View.Details;
            listEpisodes.SelectedIndexChanged += listEpisodes_SelectedIndexChanged;
            // 
            // colName
            // 
            colName.Text = "Episode";
            colName.Width = 260;
            // 
            // colSeason
            // 
            colSeason.Text = "Season";
            colSeason.Width = 70;
            // 
            // colEpisode
            // 
            colEpisode.Text = "Ep";
            colEpisode.Width = 50;
            // 
            // colDuration
            // 
            colDuration.Text = "Duration";
            colDuration.Width = 80;
            // 
            // colWatched
            // 
            colWatched.Text = "Watched";
            colWatched.Width = 80;
            // 
            // colDateModified
            // 
            colDateModified.Text = "Date Modified";
            colDateModified.Width = 120;
            // 
            // txtEpisodeSummary
            // 
            txtEpisodeSummary.Dock = DockStyle.Bottom;
            txtEpisodeSummary.Location = new Point(0, 405);
            txtEpisodeSummary.Name = "txtEpisodeSummary";
            txtEpisodeSummary.Size = new Size(1009, 160);
            txtEpisodeSummary.TabIndex = 7;
            txtEpisodeSummary.Text = "";
            txtEpisodeSummary.Visible = false;
            // 
            // layoutBottomPanel
            // 
            layoutBottomPanel.AutoSize = true;
            layoutBottomPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layoutBottomPanel.ColumnCount = 2;
            layoutBottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            layoutBottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            layoutBottomPanel.Controls.Add(flowLayoutPanel2, 0, 0);
            layoutBottomPanel.Controls.Add(flowLayoutPanel3, 1, 0);
            layoutBottomPanel.Controls.Add(flowLayoutPanel1, 0, 1);
            layoutBottomPanel.Controls.Add(gbActions, 1, 1);
            layoutBottomPanel.Dock = DockStyle.Bottom;
            layoutBottomPanel.Font = new Font("Arial", 9F, FontStyle.Bold);
            layoutBottomPanel.Location = new Point(0, 565);
            layoutBottomPanel.Name = "layoutBottomPanel";
            layoutBottomPanel.RowCount = 2;
            layoutBottomPanel.RowStyles.Add(new RowStyle());
            layoutBottomPanel.RowStyles.Add(new RowStyle());
            layoutBottomPanel.Size = new Size(1009, 171);
            layoutBottomPanel.TabIndex = 1;
            // 
            // flowLayoutPanel2
            // 
            flowLayoutPanel2.AutoSize = true;
            flowLayoutPanel2.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flowLayoutPanel2.Controls.Add(label1);
            flowLayoutPanel2.Controls.Add(txtSearch);
            flowLayoutPanel2.Controls.Add(OpenFileLocation);
            flowLayoutPanel2.Dock = DockStyle.Fill;
            flowLayoutPanel2.Location = new Point(3, 3);
            flowLayoutPanel2.Name = "flowLayoutPanel2";
            flowLayoutPanel2.Size = new Size(498, 31);
            flowLayoutPanel2.TabIndex = 0;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.FlatStyle = FlatStyle.Popup;
            label1.Location = new Point(3, 8);
            label1.Margin = new Padding(3, 8, 0, 0);
            label1.Name = "label1";
            label1.Size = new Size(51, 15);
            label1.TabIndex = 1;
            label1.Text = "Search:";
            // 
            // txtSearch
            // 
            txtSearch.Location = new Point(57, 3);
            txtSearch.Name = "txtSearch";
            txtSearch.Size = new Size(130, 21);
            txtSearch.TabIndex = 2;
            txtSearch.TextChanged += txtSearch_TextChanged;
            // 
            // OpenFileLocation
            // 
            OpenFileLocation.AutoSize = true;
            OpenFileLocation.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            OpenFileLocation.Location = new Point(193, 3);
            OpenFileLocation.Name = "OpenFileLocation";
            OpenFileLocation.Size = new Size(121, 25);
            OpenFileLocation.TabIndex = 3;
            OpenFileLocation.Text = "Open File Location";
            OpenFileLocation.Visible = false;
            OpenFileLocation.Click += OpenFileLocation_Click;
            // 
            // flowLayoutPanel3
            // 
            flowLayoutPanel3.AutoSize = true;
            flowLayoutPanel3.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flowLayoutPanel3.Controls.Add(btnDelete);
            flowLayoutPanel3.Controls.Add(btnArchive);
            flowLayoutPanel3.Controls.Add(btnRewatch);
            flowLayoutPanel3.Controls.Add(btnMarkWatched);
            flowLayoutPanel3.Controls.Add(btnResume);
            flowLayoutPanel3.Controls.Add(btnPlay);
            flowLayoutPanel3.Controls.Add(btnStop);
            flowLayoutPanel3.Dock = DockStyle.Fill;
            flowLayoutPanel3.Location = new Point(507, 3);
            flowLayoutPanel3.Name = "flowLayoutPanel3";
            flowLayoutPanel3.Size = new Size(499, 31);
            flowLayoutPanel3.TabIndex = 1;
            // 
            // btnDelete
            // 
            btnDelete.AutoSize = true;
            btnDelete.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnDelete.Location = new Point(3, 3);
            btnDelete.Name = "btnDelete";
            btnDelete.Size = new Size(53, 25);
            btnDelete.TabIndex = 0;
            btnDelete.Text = "Delete";
            btnDelete.Click += btnDelete_Click;
            // 
            // btnArchive
            // 
            btnArchive.AutoSize = true;
            btnArchive.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnArchive.Location = new Point(62, 3);
            btnArchive.Name = "btnArchive";
            btnArchive.Size = new Size(60, 25);
            btnArchive.TabIndex = 1;
            btnArchive.Text = "Archive";
            btnArchive.Click += btnArchive_Click;
            // 
            // btnMarkWatched
            // 
            btnMarkWatched.AutoSize = true;
            btnMarkWatched.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnMarkWatched.Location = new Point(236, 3);
            btnMarkWatched.Name = "btnMarkWatched";
            btnMarkWatched.Size = new Size(46, 25);
            btnMarkWatched.TabIndex = 2;
            btnMarkWatched.Text = "Mark";
            btnMarkWatched.Click += btnMarkWatched_Click;
            // 
            // btnResume
            // 
            btnResume.AutoSize = true;
            btnResume.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnResume.Location = new Point(288, 3);
            btnResume.Name = "btnResume";
            btnResume.Size = new Size(64, 25);
            btnResume.TabIndex = 3;
            btnResume.Text = "Resume";
            btnResume.Visible = false;
            btnResume.Click += btnResume_Click;
            btnResume.MouseDown += btnResume_MouseDown;
            btnResume.MouseUp += btnResume_MouseUp;
            // 
            // btnPlay
            // 
            btnPlay.AutoSize = true;
            btnPlay.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnPlay.Location = new Point(358, 3);
            btnPlay.Name = "btnPlay";
            btnPlay.Size = new Size(41, 25);
            btnPlay.TabIndex = 4;
            btnPlay.Text = "Play";
            btnPlay.Click += btnPlay_Click;
            // 
            // btnStop
            // 
            btnStop.AutoSize = true;
            btnStop.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnStop.Location = new Point(405, 3);
            btnStop.Name = "btnStop";
            btnStop.Size = new Size(43, 25);
            btnStop.TabIndex = 5;
            btnStop.Text = "Stop";
            btnStop.Click += btnStop_Click;
            // 
            // flowLayoutPanel1
            // 
            flowLayoutPanel1.AutoSize = true;
            flowLayoutPanel1.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flowLayoutPanel1.Controls.Add(btnCollapseAll);
            flowLayoutPanel1.Controls.Add(btnoptions);
            flowLayoutPanel1.Controls.Add(BtnFavourite);
            flowLayoutPanel1.Controls.Add(btnRefresh);
            flowLayoutPanel1.Controls.Add(btnOrganiz);
            flowLayoutPanel1.Controls.Add(lblStatus);
            flowLayoutPanel1.Controls.Add(btnRandomPick);
            flowLayoutPanel1.Controls.Add(BtnAutoRename);
            flowLayoutPanel1.Controls.Add(btnAbout);
            flowLayoutPanel1.Dock = DockStyle.Fill;
            flowLayoutPanel1.Location = new Point(3, 40);
            flowLayoutPanel1.Name = "flowLayoutPanel1";
            flowLayoutPanel1.Size = new Size(498, 128);
            flowLayoutPanel1.TabIndex = 2;
            // 
            // btnCollapseAll
            // 
            btnCollapseAll.AutoSize = true;
            btnCollapseAll.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnCollapseAll.Location = new Point(3, 3);
            btnCollapseAll.Name = "btnCollapseAll";
            btnCollapseAll.Size = new Size(83, 25);
            btnCollapseAll.TabIndex = 0;
            btnCollapseAll.Text = "Collapse All";
            btnCollapseAll.Click += btnCollapseAll_Click;
            // 
            // btnoptions
            // 
            btnoptions.AutoSize = true;
            btnoptions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnoptions.Location = new Point(92, 3);
            btnoptions.Name = "btnoptions";
            btnoptions.Size = new Size(61, 25);
            btnoptions.TabIndex = 0;
            btnoptions.Text = "Options";
            btnoptions.Click += btnoptions_Click;
            // 
            // BtnFavourite
            // 
            BtnFavourite.AutoSize = true;
            BtnFavourite.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BtnFavourite.Location = new Point(159, 3);
            BtnFavourite.Name = "BtnFavourite";
            BtnFavourite.Size = new Size(69, 25);
            BtnFavourite.TabIndex = 1;
            BtnFavourite.Text = "Favourite";
            BtnFavourite.Click += BtnFavourite_Click;
            // 
            // btnRefresh
            // 
            btnRefresh.AutoSize = true;
            btnRefresh.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnRefresh.Location = new Point(234, 3);
            btnRefresh.Name = "btnRefresh";
            btnRefresh.Size = new Size(62, 25);
            btnRefresh.TabIndex = 2;
            btnRefresh.Text = "Refresh";
            btnRefresh.Click += btnRefresh_Click;
            // 
            // btnOrganiz
            // 
            btnOrganiz.AutoSize = true;
            btnOrganiz.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnOrganiz.Location = new Point(302, 3);
            btnOrganiz.Name = "btnOrganiz";
            btnOrganiz.Size = new Size(97, 25);
            btnOrganiz.TabIndex = 3;
            btnOrganiz.Text = "Organize Files";
            btnOrganiz.Click += btnOrganiz_Click;
            // 
            // lblStatus
            // 
            lblStatus.AutoSize = true;
            flowLayoutPanel1.SetFlowBreak(lblStatus, true);
            lblStatus.Location = new Point(405, 8);
            lblStatus.Margin = new Padding(3, 8, 3, 0);
            lblStatus.Name = "lblStatus";
            lblStatus.Size = new Size(19, 15);
            lblStatus.TabIndex = 4;
            lblStatus.Text = "---";
            lblStatus.Click += lblStatus_Click;
            // 
            // btnRandomPick
            // 
            btnRandomPick.AutoSize = true;
            btnRandomPick.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnRandomPick.Location = new Point(3, 34);
            btnRandomPick.Name = "btnRandomPick";
            btnRandomPick.Size = new Size(92, 25);
            btnRandomPick.TabIndex = 6;
            btnRandomPick.Text = "Random Pick";
            btnRandomPick.Click += btnRandomPick_Click;
            // 
            // btnRewatch
            // 
            btnRewatch.AutoSize = true;
            btnRewatch.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnRewatch.Location = new Point(128, 3);
            btnRewatch.Name = "btnRewatch";
            btnRewatch.Size = new Size(102, 25);
            btnRewatch.TabIndex = 8;
            btnRewatch.Text = "Rewatch Show";
            btnRewatch.Click += btnRewatch_Click;
            // 
            // BtnAutoRename
            // 
            BtnAutoRename.Location = new Point(101, 34);
            BtnAutoRename.Name = "BtnAutoRename";
            BtnAutoRename.Size = new Size(102, 23);
            BtnAutoRename.TabIndex = 5;
            BtnAutoRename.Text = "Auto Rename";
            BtnAutoRename.UseVisualStyleBackColor = true;
            BtnAutoRename.Click += BtnAutoRename_Click;
            // 
            // btnAbout
            // 
            btnAbout.AutoSize = true;
            btnAbout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnAbout.Location = new Point(209, 34);
            btnAbout.Name = "btnAbout";
            btnAbout.Size = new Size(50, 25);
            btnAbout.TabIndex = 7;
            btnAbout.Text = "About";
            btnAbout.Click += btnAbout_Click;
            // 
            // gbActions
            // 
            gbActions.AutoSize = true;
            gbActions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            gbActions.Controls.Add(flowActionsInner);
            gbActions.Dock = DockStyle.Fill;
            gbActions.Location = new Point(507, 40);
            gbActions.Name = "gbActions";
            gbActions.Size = new Size(499, 128);
            gbActions.TabIndex = 3;
            gbActions.TabStop = false;
            gbActions.Text = "Actions";
            // 
            // flowActionsInner
            // 
            flowActionsInner.AutoSize = true;
            flowActionsInner.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flowActionsInner.Controls.Add(gb_action_setting2);
            flowActionsInner.Controls.Add(gb_action_setting1);
            flowActionsInner.Dock = DockStyle.Fill;
            flowActionsInner.Location = new Point(3, 17);
            flowActionsInner.Name = "flowActionsInner";
            flowActionsInner.Size = new Size(493, 108);
            flowActionsInner.TabIndex = 0;
            // 
            // gb_action_setting2
            // 
            gb_action_setting2.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            gb_action_setting2.Controls.Add(BtnSwitchUser);
            gb_action_setting2.Controls.Add(btnShutdownOptions);
            gb_action_setting2.Location = new Point(3, 3);
            gb_action_setting2.Name = "gb_action_setting2";
            gb_action_setting2.Size = new Size(147, 102);
            gb_action_setting2.TabIndex = 7;
            gb_action_setting2.TabStop = false;
            // 
            // BtnSwitchUser
            // 
            BtnSwitchUser.AutoSize = true;
            BtnSwitchUser.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BtnSwitchUser.Location = new Point(3, 41);
            BtnSwitchUser.Name = "BtnSwitchUser";
            BtnSwitchUser.Size = new Size(86, 25);
            BtnSwitchUser.TabIndex = 4;
            BtnSwitchUser.Text = "Switch User";
            BtnSwitchUser.Click += BtnSwitchUser_Click;
            // 
            // btnShutdownOptions
            // 
            btnShutdownOptions.AutoSize = true;
            btnShutdownOptions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnShutdownOptions.Location = new Point(3, 71);
            btnShutdownOptions.Name = "btnShutdownOptions";
            btnShutdownOptions.Size = new Size(90, 25);
            btnShutdownOptions.TabIndex = 0;
            btnShutdownOptions.Text = "Power Timer";
            btnShutdownOptions.Click += btnShutdownOptions_Click;
            // 
            // gb_action_setting1
            // 
            gb_action_setting1.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            gb_action_setting1.Controls.Add(chkFullscreen);
            gb_action_setting1.Controls.Add(chkSubtitles);
            gb_action_setting1.Controls.Add(cmbScreens);
            gb_action_setting1.Location = new Point(156, 3);
            gb_action_setting1.Name = "gb_action_setting1";
            gb_action_setting1.Size = new Size(284, 102);
            gb_action_setting1.TabIndex = 6;
            gb_action_setting1.TabStop = false;
            // 
            // chkFullscreen
            // 
            chkFullscreen.AutoSize = true;
            chkFullscreen.Checked = true;
            chkFullscreen.CheckState = CheckState.Checked;
            chkFullscreen.Location = new Point(11, 23);
            chkFullscreen.Margin = new Padding(8, 6, 3, 3);
            chkFullscreen.Name = "chkFullscreen";
            chkFullscreen.Size = new Size(85, 19);
            chkFullscreen.TabIndex = 3;
            chkFullscreen.Text = "Fullscreen";
            chkFullscreen.UseVisualStyleBackColor = true;
            chkFullscreen.CheckedChanged += chkFullscreen_CheckedChanged;
            // 
            // chkSubtitles
            // 
            chkSubtitles.AutoSize = true;
            chkSubtitles.Location = new Point(11, 41);
            chkSubtitles.Margin = new Padding(8, 6, 3, 3);
            chkSubtitles.Name = "chkSubtitles";
            chkSubtitles.Size = new Size(76, 19);
            chkSubtitles.TabIndex = 1;
            chkSubtitles.Text = "Subtitles";
            chkSubtitles.UseVisualStyleBackColor = true;
            chkSubtitles.CheckedChanged += chkSubtitles_CheckedChanged;
            // 
            // cmbScreens
            // 
            cmbScreens.FormattingEnabled = true;
            cmbScreens.Location = new Point(120, 23);
            cmbScreens.Name = "cmbScreens";
            cmbScreens.Size = new Size(151, 23);
            cmbScreens.TabIndex = 2;
            cmbScreens.SelectedIndexChanged += cmbScreens_SelectedIndexChanged;
            // 
            // MainForm
            // 
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1340, 736);
            Controls.Add(splitMain);
            Icon = (Icon)resources.GetObject("$this.Icon");
            MinimumSize = new Size(1356, 775);
            Name = "MainForm";
            Text = "Media Control";
            WindowState = FormWindowState.Maximized;
            FormClosing += MainForm_FormClosing;
            Load += MainForm_Load;
            groupBox1.ResumeLayout(false);
            groupBox1.PerformLayout();
            tableLayoutPanel1.ResumeLayout(false);
            tableLayoutPanel1.PerformLayout();
            splitMain.Panel1.ResumeLayout(false);
            splitMain.Panel2.ResumeLayout(false);
            splitMain.Panel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)splitMain).EndInit();
            splitMain.ResumeLayout(false);
            splitContainer1.Panel1.ResumeLayout(false);
            splitContainer1.Panel2.ResumeLayout(false);
            splitContainer1.Panel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();
            splitContainer1.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)picPoster).EndInit();
            layoutBottomPanel.ResumeLayout(false);
            layoutBottomPanel.PerformLayout();
            flowLayoutPanel2.ResumeLayout(false);
            flowLayoutPanel2.PerformLayout();
            flowLayoutPanel3.ResumeLayout(false);
            flowLayoutPanel3.PerformLayout();
            flowLayoutPanel1.ResumeLayout(false);
            flowLayoutPanel1.PerformLayout();
            gbActions.ResumeLayout(false);
            gbActions.PerformLayout();
            flowActionsInner.ResumeLayout(false);
            gb_action_setting2.ResumeLayout(false);
            gb_action_setting2.PerformLayout();
            gb_action_setting1.ResumeLayout(false);
            gb_action_setting1.PerformLayout();
            ResumeLayout(false);
        }

        private Button BtnCheckIMDb;
        private ComboBox cmbScreens;
        private CheckBox chkFullscreen;
        private PictureBox picPoster;
        private SplitContainer splitContainer1;
        private Button BtnAutoRename;
        private Button BtnSwitchUser;
        private GroupBox gb_action_setting1;
        private GroupBox gb_action_setting2;
        private RichTextBox txtEpisodeSummary;
        private Button btnRandomPick;
        private GroupBox groupBox1;
        private Label version;
        private TableLayoutPanel tableLayoutPanel1;
        private Label lblCurrentUser;
        private Button BtnCheckTVMAZE;
        private Label lbl_External_Links;
        private Label label2;
        private Label label3;
        private Label label4;
        private Button btnAbout;
        private Button btnRewatch;
    }
}