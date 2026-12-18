using Media_Status;
using MediaControlApp.Models;
using MediaStatus;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

using static MediaControlApp.OptionsForm;


namespace MediaControlApp.Forms
{


    public partial class MainForm : Form
    {
        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private const int WM_QUERYENDSESSION = 0x0011;

        private List<MediaItem> currentEpisodes = new();

        private List<MediaItem> items = new();

        private bool darkMode = false;

        private UserSettings _userSettings;

        private static readonly VideoSettings _videoSettings = new VideoSettings();

        private static string[] VideoExtensions => _videoSettings.ExtensionsArray;


        private bool _isRefreshing = false;

        private readonly object _saveLock = new object();
        private Task _backgroundSaveTask = Task.CompletedTask;

        private Process currentPlayingProcess;

        private CancellationTokenSource _playbackCts;

        private CancellationTokenSource _posterCancellationTokenSource;

        private bool _isFavouriting = false;

        private bool _isPlaying = false;

        private bool _userStoppedPlayback = false;


        private System.Threading.Timer _autoSaveTimer;
        private readonly object _dirtyLock = new object();
        private bool _isDirty = false;

        private string _cachedRootFolder = null;


        public string RootFolder
        {
            get
            {
                if (_cachedRootFolder != null) return _cachedRootFolder;

                // 1. Check if a redirect configuration file exists next to the executable
                string redirectFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "media_state_redirect.txt");
                if (File.Exists(redirectFile))
                {
                    try
                    {
                        string redirectedPath = File.ReadAllText(redirectFile).Trim();
                        if (!string.IsNullOrWhiteSpace(redirectedPath) && Directory.Exists(redirectedPath))
                        {
                            _cachedRootFolder = redirectedPath;
                            return _cachedRootFolder;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to read media_state_redirect.txt: {ex.Message}");
                    }
                }

                // 2. Default fallback: folder where the executable is stored
                _cachedRootFolder = AppDomain.CurrentDomain.BaseDirectory;
                return _cachedRootFolder;
            }
        }

        public string JsonPath => Path.Combine(RootFolder, "media_state.json");




        public MainForm()
        {
            InitializeComponent();


            // Runs every 3 minutes after an initial 3-minute delay
            _autoSaveTimer = new System.Threading.Timer(AutoSaveCallback, null, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(3));


            // Allows the form to catch key events before focused controls capture them
            this.KeyPreview = true;


            _userSettings = AppConfig.Load();
            chkSubtitles.Checked = _userSettings.EnableSubtitles;
            AppConfig.SyncStartupPath(_userSettings);



            // Update current user label on start
            UpdateCurrentUserLabel();



            listEpisodes.MouseDoubleClick += listEpisodes_MouseDoubleClick;


            // Enable double buffering smoothly without invalid flags
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            this.UpdateStyles();

            btnStop.Enabled = false;


            // Load saved settings
            LoadSettings();
            SetPlaybackState(false);
            ApplyDarkMode(darkMode);
            UserSettings userSettings = AppConfig.Load();



            ApplyButtonStyle(btnResume, Color.FromArgb(0, 122, 204), Color.White);   // Accent Blue (Continue/Resume)
            ApplyButtonStyle(btnPlay, Color.FromArgb(20, 50, 25), Color.White);    // Action Green (Start Playback)
            ApplyButtonStyle(btnStop, Color.FromArgb(40, 25, 25), Color.White);    // Alert Red (Stop Playback)



            var menu = new ContextMenuStrip();

            menu.Opening += ContextMenu_Opening; // Wire up the Opening event
            menu.Items.Add("Open File Location", null, OpenFileLocation_Click);
            menu.Items.Add("Favourite", null, BtnFavourite_Click);
            menu.Items.Add("Rewatch Show/Film", null, btnRewatch_Click);// Wire up TreeRewatch_Click
            menu.Items.Add("Archive", null, TreeArchive_Click); // Wire up TreeArchive_Click
            menu.Items.Add("Delete Show/Film", null, btnDelete_Click);   // Wire up btnDelete_Click (or populate TreeDelete_Click)

            treeShows.ContextMenuStrip = menu;

            // Inside MainForm() constructor:
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Auto-Fix Episode Names (Web API)", null, BtnAutoRename_Click);
            menu.Items.Add("Change TVMaze Series Match...", null, ChangeTvMazeMatch_Click);


            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Overwrite Poster Cache...", null, OverwritePosterCache_Click);
            menu.Items.Add("Add Custom Poster & Folder...", null, AddCustomPosterAndFolder_Click);


            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Overwrite Text Summary Cache...", null, OverwriteTextSummaryCache_Click);
            menu.Items.Add("Add Custom Text Summary && Folder...", null, AddCustomTextSummaryAndFolder_Click);





            treeShows.NodeMouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    treeShows.SelectedNode = e.Node;
                    listEpisodes.SelectedItems.Clear(); // Clear list selection so right-click targets tree

                    // Dynamic menu label based on node level
                    var favMenuItem = treeShows.ContextMenuStrip?.Items.OfType<ToolStripMenuItem>()
                        .FirstOrDefault(i => i.Text.Contains("Favourite"));
                    if (favMenuItem != null)
                    {
                        favMenuItem.Text = e.Node.Parent == null ? "Favourite Entire Show" : "Favourite";
                    }
                }
            };


            treeShows.AllowDrop = true;
            treeShows.DragEnter += TreeShows_DragEnter;
            treeShows.DragDrop += TreeShows_DragDrop;
            treeShows.AfterSelect += TreeShows_AfterSelect;



            // 1. Load instantly from the local JSON cache first so the UI opens immediately
            items = MediaCache.Load(JsonPath);
            foreach (var it in items)
            {
                if (string.IsNullOrWhiteSpace(it.CachedSeriesName))
                    it.CacheParsed();
            }
            BuildShowTree();

            // 2. Run the slow network scan asynchronously in the background after startup
            _ = InitializeBackgroundScanAsync();
        }

        private async Task InitializeBackgroundScanAsync()
        {
            // Fetch junk tags from GitHub (with local fallback) asynchronously on startup
            List<string> currentTags = await JunkTagManager.LoadAsync();


            await Task.Run(() =>
            {

                ScanDiskAndMerge();
            });

            this.Invoke((MethodInvoker)delegate
            {
                BuildShowTree();
            });
        }




        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_QUERYENDSESSION)
            {
                SaveCurrentPlaybackPosition();
            }

            base.WndProc(ref m);
        }




        private void SaveCurrentPlaybackPosition()
        {
            try
            {
                string currentUser = AppConfig.CurrentUser ?? "Default";

                if (_currentPlayingItem != null)
                {
                    _currentPlayingItem.SetSavedPosition(currentUser, _currentVlcTime);

                    var masterItem = items.FirstOrDefault(i =>
                        string.Equals(
                            i.FilePath,
                            _currentPlayingItem.FilePath,
                            StringComparison.OrdinalIgnoreCase));

                    if (masterItem != null)
                    {
                        masterItem.SetSavedPosition(currentUser, _currentVlcTime);
                    }
                }

                MediaCache.Save(JsonPath, items);
                MediaCache.SaveLocal(items);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Playback save failed: {ex.Message}");
            }
        }





        private void ApplyButtonStyle(Button btn, Color backColor, Color foreColor)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.BackColor = backColor;
            btn.ForeColor = foreColor;
            btn.FlatAppearance.BorderSize = 2;
            btn.FlatAppearance.BorderColor = Color.White;

            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.Padding = new Padding(6, 3, 6, 3);
        }


        private void ApplyTextBoxStyle(TextBox txt, Color backColor, Color foreColor, int targetHeight)
        {
            txt.BackColor = backColor;
            txt.ForeColor = foreColor;
            txt.BorderStyle = BorderStyle.FixedSingle;
            txt.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular); // Match button font size

            // Force height to match buttons
            txt.Multiline = true;
            txt.Height = targetHeight;
            txt.Multiline = false;
        }





        private UserSettings userSettings = new UserSettings();

        private void LoadSettings()
        {
            userSettings = AppConfig.Load();
            darkMode = userSettings.DarkMode;

            // Wrap the font application to prevent poster and UI layout bugs
            this.SuspendLayout();
            try
            {
                // Only apply custom font settings if they have actually been saved/configured
                if (!string.IsNullOrEmpty(userSettings.UIFontFamily) && userSettings.UIFontSize > 0)
                {
                    FontHelper.ApplyFontToForm(this, userSettings.UIFontSize, userSettings.UIFontFamily);
                }

                // Ensure poster scaling remains stable if applicable
                if (picPoster != null)
                {
                    picPoster.SizeMode = PictureBoxSizeMode.Zoom;
                }
                this.PerformLayout();
            }
            finally
            {
                this.ResumeLayout(true);
            }

            // Load saved window size, state, and position
            LoadScreenSettings();
        }

        private void LoadScreenSettings()
        {
            cmbScreens.Items.Clear();
            cmbScreens.Items.Add("Default / Unlocked (Follow Windows)");

            var classifiedScreens = ScreenLayoutClassifier.GetClassifiedScreens();

            foreach (var info in classifiedScreens)
            {
                cmbScreens.Items.Add(info.Label);
            }

            cmbScreens.DropDownWidth = 340;

            int targetIndex = _userSettings.TargetScreenIndex;
            if (targetIndex >= 0 && targetIndex < classifiedScreens.Count)
            {
                cmbScreens.SelectedIndex = targetIndex + 1;
            }
            else
            {
                cmbScreens.SelectedIndex = 0;
            }

            chkFullscreen.Checked = _userSettings.EnableFullscreen;



            splitContainer1.FixedPanel = FixedPanel.Panel1;

        }




        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (_userSettings != null)
            {
                // Set outer split (Left / Right)
                if (_userSettings.SplitMainDistance > 0 && _userSettings.SplitMainDistance < splitMain.Width)
                {
                    splitMain.SplitterDistance = _userSettings.SplitMainDistance;
                }

                // Set inner split (Poster Panel 1 / Tree Panel 2) with safety clamping
                if (_userSettings.SplitContainer1Distance > 0)
                {
                    int minAllowed = splitContainer1.Panel1MinSize;
                    int maxAllowed = splitContainer1.Height - splitContainer1.Panel2MinSize;

                    if (_userSettings.SplitContainer1Distance >= minAllowed && _userSettings.SplitContainer1Distance <= maxAllowed)
                    {
                        splitContainer1.SplitterDistance = _userSettings.SplitContainer1Distance;
                    }
                    else if (_userSettings.SplitContainer1Distance > maxAllowed && maxAllowed > minAllowed)
                    {
                        splitContainer1.SplitterDistance = maxAllowed;
                    }
                }
            }
        }





        private void cmbScreens_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cmbScreens.SelectedIndex >= 0)
            {
                // Dropdown index 0 -> TargetScreenIndex = -1 (Unlocked)
                // Dropdown index 1 -> TargetScreenIndex = 0 (Display 1)
                // Dropdown index 2 -> TargetScreenIndex = 1 (Display 2)
                _userSettings.TargetScreenIndex = cmbScreens.SelectedIndex - 1;
                SaveScreenSettings();
            }
        }

        private void chkFullscreen_CheckedChanged(object sender, EventArgs e)
        {
            SaveScreenSettings();
        }

        private void SaveScreenSettings()
        {
            _userSettings.TargetScreenIndex = cmbScreens.SelectedIndex - 1;
            _userSettings.EnableFullscreen = chkFullscreen.Checked;
            AppConfig.Save(_userSettings);
        }


        private string BuildFullPath(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return string.Empty;

            // Fix single-slash UNC corruption immediately (\ShareDrive -> \\ShareDrive)
            if (filePath.StartsWith("\\") && !filePath.StartsWith("\\\\"))
            {
                filePath = "\\" + filePath;
            }

            // If the path has a duplicated root bug, fix it
            string doubleRoot = RootFolder + RootFolder;
            while (filePath.Contains(doubleRoot, StringComparison.OrdinalIgnoreCase))
            {
                filePath = filePath.Replace(doubleRoot, RootFolder, StringComparison.OrdinalIgnoreCase);
            }

            // If it already starts with the RootFolder, return it directly
            if (filePath.StartsWith(RootFolder, StringComparison.OrdinalIgnoreCase))
            {
                return filePath;
            }

            // If it's a rooted path (UNC or absolute drive like C:\), return it as-is
            if (Path.IsPathRooted(filePath))
            {
                return RemapToRoot(filePath);
            }

            // Otherwise, it's a relative path inside RootFolder
            string cleanRelativePath = filePath.TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.Combine(RootFolder, cleanRelativePath);
        }



        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _pathRemapCache
    = new(StringComparer.OrdinalIgnoreCase);

        private string RemapToRoot(string path)
        {
            if (_pathRemapCache.TryGetValue(path, out var cached))
                return cached;

            // If the original path exists just use it immediately.
            try
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    _pathRemapCache[path] = path;
                    return path;
                }
            }
            catch { }

            string result = path;

            try
            {
                var parts = path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);

                int startIndex = Math.Max(parts.Length - 4, 1);

                for (int i = startIndex; i < parts.Length; i++)
                {
                    string candidate = Path.Combine(RootFolder, string.Join("\\", parts.Skip(i)));

                    if (File.Exists(candidate) || Directory.Exists(candidate))
                    {
                        result = candidate;
                        break;
                    }
                }
            }
            catch { }

            _pathRemapCache[path] = result;
            return result;
        }





        private MediaItem GetSelectedTargetMediaItem()
        {
            if (listEpisodes.SelectedItems.Count > 0 && listEpisodes.SelectedItems[0].Tag is MediaItem listMedia)
                return listMedia;

            var node = treeShows.SelectedNode;
            if (node == null) return null;

            if (node.Tag is List<MediaItem> list && list.Any())
                return list.FirstOrDefault();

            if (node.Tag is MediaItem single)
                return single;

            string showName = node.Text.Replace("★ ", "").Trim();
            return items.FirstOrDefault(i =>
                string.Equals(i.CachedSeriesName, showName, StringComparison.OrdinalIgnoreCase));
        }

        private void RefreshActiveSummaryDisplay()
        {
            if (listEpisodes.SelectedItems.Count > 0)
            {
                listEpisodes_SelectedIndexChanged(listEpisodes, EventArgs.Empty);
            }
            else if (listEpisodes.Items.Count > 0)
            {
                listEpisodes.Items[0].Selected = true;
            }
        }

        private async void OverwriteTextSummaryCache_Click(object sender, EventArgs e)
        {
            MediaItem targetItem = GetSelectedTargetMediaItem();
            if (targetItem == null)
            {
                DarkMessageBox.Show(
                    this,
                    "Please select a show, season, episode, or film.",
                    "Invalid Selection",
                    MessageBoxButtons.OK,
                    darkMode);
                return;
            }

            bool isFilm = IsFilmItem(targetItem);
            string targetTitle = isFilm ? GetFilmTitle(targetItem) : targetItem.CachedSeriesName;
            string fullPath = BuildFullPath(targetItem.FilePath);

            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = isFilm
                    ? $"Select Text Summary for {targetTitle}"
                    : $"Select Text Summary for {targetTitle} (S{targetItem.CachedSeason:D2}E{targetItem.CachedEpisode:D2})";
                dlg.Filter = "Text Files|*.txt;*.md;*.nfo|All Files|*.*";

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    string rawText = await File.ReadAllTextAsync(dlg.FileName, System.Text.Encoding.UTF8);
                    string cacheDestPath;

                    if (isFilm)
                    {
                        string year = Regex.Match($"{targetItem.FilePath} {targetTitle}", @"\b(19\d{2}|20\d{2})\b").Value;
                        string cleanFilmTitle = Regex.Replace(targetTitle, @"\b(19|20)\d{2}\b", "").Trim();
                        cacheDestPath = TextSummaryLoader.GetFilmCacheFilePath(RootFolder, fullPath, cleanFilmTitle, year);
                    }
                    else
                    {
                        cacheDestPath = TextSummaryLoader.GetTvCacheFilePath(
                            RootFolder,
                            fullPath,
                            targetTitle,
                            targetItem.CachedSeason,
                            targetItem.CachedEpisode);
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(cacheDestPath));
                    await File.WriteAllTextAsync(cacheDestPath, rawText.Trim(), new System.Text.UTF8Encoding(false));

                    RefreshActiveSummaryDisplay();

                    ShowAutoClosingBox(
                        this,
                        "Text summary cache updated successfully!",
                        "Success",
                        3000,
                        darkMode);
                }
                catch (Exception ex)
                {
                    DarkMessageBox.Show(
                        this,
                        $"Failed to update text summary cache: {ex.Message}",
                        "Error",
                        MessageBoxButtons.OK,
                        darkMode);
                }
            }
        }

        private async void AddCustomTextSummaryAndFolder_Click(object sender, EventArgs e)
        {
            MediaItem media = GetSelectedTargetMediaItem();
            if (media == null)
            {
                DarkMessageBox.Show(
                    this,
                    "Please select a movie or show.",
                    "Invalid Selection",
                    MessageBoxButtons.OK,
                    darkMode);
                return;
            }

            bool isFilm = IsFilmItem(media);
            string targetTitle = isFilm ? GetFilmTitle(media) : media.CachedSeriesName;
            string fullPath = BuildFullPath(media.FilePath);

            if (!File.Exists(fullPath))
            {
                DarkMessageBox.Show(
                    this,
                    $"File not found:\n{fullPath}",
                    "Error",
                    MessageBoxButtons.OK,
                    darkMode);
                return;
            }

            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = $"Select Text Summary for {targetTitle}";
                dlg.Filter = "Text Files|*.txt;*.md;*.nfo|All Files|*.*";

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    string rawText = await File.ReadAllTextAsync(dlg.FileName, System.Text.Encoding.UTF8);
                    string summaryFolder = null;

                    if (isFilm)
                    {
                        string currentDir = Path.GetDirectoryName(fullPath);
                        string movieName = Path.GetFileNameWithoutExtension(fullPath);

                        string existingSidecar =
                            PosterManager.FindLocalPosterFile(currentDir) ??
                            TextSummaryLoader.FindLocalSummaryFile(currentDir, targetTitle);

                        if (!string.IsNullOrEmpty(existingSidecar))
                        {
                            summaryFolder = Path.GetDirectoryName(existingSidecar);
                        }
                        else
                        {
                            summaryFolder = Path.Combine(currentDir, movieName);
                            if (!Directory.Exists(summaryFolder))
                            {
                                Directory.CreateDirectory(summaryFolder);
                                string movedMovie = Path.Combine(summaryFolder, Path.GetFileName(fullPath));
                                File.Move(fullPath, movedMovie);

                                media.FilePath = Path.GetRelativePath(RootFolder, movedMovie);
                                await SaveAndMergeState();
                            }
                        }

                        string year = Regex.Match($"{media.FilePath} {targetTitle}", @"\b(19\d{2}|20\d{2})\b").Value;
                        string cleanFilmTitle = Regex.Replace(targetTitle, @"\b(19|20)\d{2}\b", "").Trim();

                        TextSummaryLoader.SaveCustomFilmSummary(summaryFolder, RootFolder, cleanFilmTitle, rawText, year);
                    }
                    else
                    {
                        string seasonDir = Path.GetDirectoryName(fullPath);
                        string seasonName = Path.GetFileName(seasonDir);

                        summaryFolder = seasonName.StartsWith("Season ", StringComparison.OrdinalIgnoreCase)
                            ? Directory.GetParent(seasonDir)?.FullName
                            : seasonDir;

                        if (string.IsNullOrEmpty(summaryFolder))
                            throw new Exception($"Could not locate show folder for '{targetTitle}'.");

                        TextSummaryLoader.SaveCustomTvEpisodeSummary(
                            summaryFolder,
                            RootFolder,
                            targetTitle,
                            media.CachedSeason,
                            media.CachedEpisode,
                            rawText);
                    }

                    RefreshActiveSummaryDisplay();

                    ShowAutoClosingBox(
                        this,
                        "Custom text summary added successfully!",
                        "Success",
                        3000,
                        darkMode);
                }
                catch (Exception ex)
                {
                    DarkMessageBox.Show(
                        this,
                        $"Failed to add text summary: {ex.Message}",
                        "Error",
                        MessageBoxButtons.OK,
                        darkMode);
                }
            }
        }














        private async void OverwritePosterCache_Click(object sender, EventArgs e)
        {
            var node = treeShows.SelectedNode;
            if (node == null) return;

            MediaItem targetItem = null;

            if (node.Tag is List<MediaItem> list && list.Any())
            {
                targetItem = list.FirstOrDefault();
            }
            else if (node.Tag is MediaItem single)
            {
                targetItem = single;
            }

            if (targetItem == null)
            {
                DarkMessageBox.Show(
                    this,
                    "Please select a show, season, or film.",
                    "Invalid Selection",
                    MessageBoxButtons.OK,
                    darkMode);

                return;
            }

            bool isFilm = IsFilmItem(targetItem);

            string targetTitle = isFilm
                ? GetFilmTitle(targetItem)
                : targetItem.CachedSeriesName;

            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = $"Select Poster for {targetTitle}";
                dlg.Filter = "Image Files|*.jpg;*.jpeg;*.png;*.bmp";

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    string cleanTitle =
                        PosterManager.CleanTitle(targetTitle);

                    string masterCacheDir =
                        PosterManager.GetMasterCacheDir(RootFolder);

                    Directory.CreateDirectory(masterCacheDir);

                    string safeFileName =
                        string.Join("_",
                            cleanTitle.Split(Path.GetInvalidFileNameChars()));

                    string masterCachedPath =
                        Path.Combine(masterCacheDir, safeFileName + ".jpg");

                    File.Copy(
                        dlg.FileName,
                        masterCachedPath,
                        overwrite: true);

                    if (isFilm)
                    {
                        await LoadAutoFilmPosterAsync(targetTitle);
                    }
                    else
                    {
                        await LoadAutoOnlinePosterAsync(targetTitle);
                    }

                    ShowAutoClosingBox(
                        this,
                        "Poster cache updated successfully!",
                        "Success",
                        3000,
                        darkMode);
                }
                catch (Exception ex)
                {
                    DarkMessageBox.Show(
                        this,
                        $"Failed to update poster cache: {ex.Message}",
                        "Error",
                        MessageBoxButtons.OK,
                        darkMode);
                }
            }
        }



        private async void AddCustomPosterAndFolder_Click(object sender, EventArgs e)
        {
            var node = treeShows.SelectedNode;
            if (node == null) return;

            MediaItem media = null;

            if (node.Tag is List<MediaItem> list && list.Any())
            {
                media = list.FirstOrDefault();
            }
            else if (node.Tag is MediaItem single)
            {
                media = single;
            }
            else
            {
                string showName = node.Text.Replace("★ ", "").Trim();

                media = items.FirstOrDefault(i =>
                    string.Equals(
                        i.CachedSeriesName,
                        showName,
                        StringComparison.OrdinalIgnoreCase));
            }

            if (media == null)
            {
                DarkMessageBox.Show(
                    this,
                    "Please select a movie or show.",
                    "Invalid Selection",
                    MessageBoxButtons.OK,
                    darkMode);

                return;
            }

            bool isFilm = IsFilmItem(media);

            string targetTitle = isFilm
                ? GetFilmTitle(media)
                : media.CachedSeriesName;

            string fullPath = BuildFullPath(media.FilePath);

            if (!File.Exists(fullPath))
            {
                DarkMessageBox.Show(
                    this,
                    $"File not found:\n{fullPath}",
                    "Error",
                    MessageBoxButtons.OK,
                    darkMode);

                return;
            }

            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = $"Select Poster for {targetTitle}";
                dlg.Filter = "Image Files|*.jpg;*.jpeg;*.png;*.bmp";

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    string posterFolder = null;

                    if (isFilm)
                    {
                        string currentDir =
                            Path.GetDirectoryName(fullPath);

                        string movieName =
                            Path.GetFileNameWithoutExtension(fullPath);

                        string existingPoster =
                            PosterManager.FindLocalPosterFile(currentDir);

                        if (!string.IsNullOrEmpty(existingPoster))
                        {
                            posterFolder =
                                Path.GetDirectoryName(existingPoster);
                        }
                        else
                        {
                            posterFolder =
                                Path.Combine(currentDir, movieName);

                            if (!Directory.Exists(posterFolder))
                            {
                                Directory.CreateDirectory(posterFolder);

                                string movedMovie =
                                    Path.Combine(
                                        posterFolder,
                                        Path.GetFileName(fullPath));

                                File.Move(fullPath, movedMovie);

                                media.FilePath =
                                    Path.GetRelativePath(
                                        RootFolder,
                                        movedMovie);

                                await SaveAndMergeState();
                            }
                        }
                    }
                    else
                    {
                        string seasonDir =
                            Path.GetDirectoryName(fullPath);

                        string seasonName =
                            Path.GetFileName(seasonDir);

                        if (seasonName.StartsWith("Season ",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            posterFolder =
                                Directory.GetParent(seasonDir)?.FullName;
                        }
                        else
                        {
                            posterFolder = seasonDir;
                        }

                        if (string.IsNullOrEmpty(posterFolder))
                        {
                            throw new Exception(
                                $"Could not locate show folder for '{targetTitle}'.");
                        }
                    }

                    string cleanTitle =
                        PosterManager.CleanTitle(targetTitle);

                    string masterCacheDir =
                        PosterManager.GetMasterCacheDir(RootFolder);

                    string safeFileName =
                        string.Join("_",
                            cleanTitle.Split(Path.GetInvalidFileNameChars()));

                    string masterCachedPath =
                        Path.Combine(
                            masterCacheDir,
                            safeFileName + ".jpg");

                    if (File.Exists(masterCachedPath))
                    {
                        try
                        {
                            File.Delete(masterCachedPath);
                        }
                        catch { }
                    }

                    string posterDest =
                        Path.Combine(
                            posterFolder,
                            "poster.jpg");

                    File.Copy(
                        dlg.FileName,
                        posterDest,
                        true);

                    if (isFilm)
                    {
                        await LoadAutoFilmPosterAsync(targetTitle);
                    }
                    else
                    {
                        await LoadAutoOnlinePosterAsync(targetTitle);
                    }

                    ShowAutoClosingBox(
                        this,
                        "Poster added successfully!",
                        "Success",
                        3000,
                        darkMode);
                }
                catch (Exception ex)
                {
                    DarkMessageBox.Show(
                        this,
                        $"Failed to add poster: {ex.Message}",
                        "Error",
                        MessageBoxButtons.OK,
                        darkMode);
                }
            }
        }



        private async void RefreshAll()
        {
            // 1. Load JSON and perform the heavy disk scan entirely in the background
            await Task.Run(() =>
            {
                items = MediaCache.Load(JsonPath);

                foreach (var it in items)
                {
                    if (string.IsNullOrWhiteSpace(it.CachedSeriesName))
                        it.CacheParsed();
                }

                ScanDiskAndMerge();
            });

            // 2. Safely rebuild the UI on the main thread once background work finishes
            BuildShowTree();
        }



        private async void listEpisodes_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            // Prevent starting new playback if something is already playing
            if (_isPlaying)
            {
                return;
            }

            // Ensure the user double-clicked an actual item, not empty space
            ListViewHitTestInfo info = listEpisodes.HitTest(e.Location);
            if (info.Item != null && info.Item.Tag is MediaItem clickedEpisode)
            {
                int clickedIndex = info.Item.Index;

                // Bypass auto-play prompt if the item is a film
                bool isFilm = IsFilmItem(clickedEpisode);
                bool hasNextEpisodes = !isFilm && (clickedIndex < listEpisodes.Items.Count - 1);

                List<MediaItem> playbackQueue = new();

                if (hasNextEpisodes)
                {
                    // Ask user if they want to auto-play subsequent episodes in this list
                    DialogResult autoPlayResult = DarkMessageBox.Show(
                        this,
                        "Would you like to auto-play subsequent episodes in this list?",
                        "Auto Play",
                        MessageBoxButtons.YesNo,
                        darkMode // Passes true for dark, false for light
                    );

                    // If the user closed the window with X, stop playback execution
                    if (autoPlayResult == DialogResult.Cancel)
                    {
                        return;
                    }

                    _isPlaying = true;

                    if (autoPlayResult == DialogResult.Yes)
                    {
                        // Enqueue starting from double-clicked episode through the end of season
                        playbackQueue = listEpisodes.Items
                            .Cast<ListViewItem>()
                            .Skip(clickedIndex)
                            .Select(li => li.Tag as MediaItem)
                            .Where(m => m != null)
                            .ToList();
                    }
                    else
                    {
                        // User selected 'No': Play only the double-clicked episode
                        playbackQueue = new List<MediaItem> { clickedEpisode };
                    }
                }
                else
                {
                    // Film or last episode in season: play single item without prompting
                    _isPlaying = true;
                    playbackQueue = new List<MediaItem> { clickedEpisode };
                }

                await PlayEpisodesQueueAsync(playbackQueue);
            }
        }


        private ProcessStartInfo GetVlcStartInfo(string filePath, double startSeconds = 0)
        {
            var settings = _userSettings ?? AppConfig.Load();

            // 1. Custom path from Options, 2. auto-detect
            string vlcPath = null;
            if (!string.IsNullOrWhiteSpace(settings.CustomPlayerPath) && File.Exists(settings.CustomPlayerPath.Trim()))
                vlcPath = settings.CustomPlayerPath.Trim();
            else
                vlcPath = FindVlcPath();

            if (vlcPath == null)
            {
                MessageBox.Show(
                    "VLC was not found on this computer.\nSet the VLC path in Options.",
                    "VLC not found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }

            string safePath = filePath.Replace("\"", "\\\"");
            string startTimeArg = startSeconds > 5 ? $" --start-time={Math.Floor(startSeconds)}" : "";
            string httpArgs = " --extraintf=http --http-password=mediacontrol --play-and-exit";

            string subArgs = settings.EnableSubtitles ? " --sub-track=0" : " --no-sub-autodetect --sub-track=-1";
            string darkPaletteArg = settings.DarkMode ? " --qt-dark-palette" : "";
            string fullscreenArg = settings.EnableFullscreen ? " --fullscreen" : "";
            string screenArg = "";

            // DO NOT SORT. Match native Screen.AllScreens exactly as the UI does.
            if (settings.TargetScreenIndex >= 0 && settings.TargetScreenIndex < Screen.AllScreens.Length)
            {
                var targetScreen = Screen.AllScreens[settings.TargetScreenIndex];
                int winDispNumber = GetDisplayNumber(targetScreen.DeviceName);

                screenArg = $" --video-x={targetScreen.Bounds.X} --video-y={targetScreen.Bounds.Y}" +
                            $" --qt-fullscreen-screennumber={winDispNumber}" +
                            $" --directx-device=\\\\.\\DISPLAY{winDispNumber}";
            }

            return new ProcessStartInfo
            {
                FileName = vlcPath,
                Arguments = $"\"{safePath}\"{fullscreenArg}{screenArg}{startTimeArg}{httpArgs}{subArgs}{darkPaletteArg}",
                UseShellExecute = false,
                CreateNoWindow = false
            };
        }

        private string FindVlcPath()
        {
            string[] candidates =
            {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"VideoLAN\VLC\vlc.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"VideoLAN\VLC\vlc.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\VideoLAN\VLC\vlc.exe")
    };
            foreach (var c in candidates)
                if (File.Exists(c)) return c;

            foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
            {
                using var key = hive.OpenSubKey(@"SOFTWARE\VideoLAN\VLC");
                if (key?.GetValue("InstallDir") is string dir)
                {
                    string p = Path.Combine(dir, "vlc.exe");
                    if (File.Exists(p)) return p;
                }
            }
            return null;
        }


        private int GetDisplayNumber(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return 1;
            var match = System.Text.RegularExpressions.Regex.Match(deviceName, @"\d+");
            return match.Success && int.TryParse(match.Value, out int num) ? num : 1;
        }



        private async Task<double> GetVlcCurrentTimeSecondsAsync()
        {
            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.Timeout = TimeSpan.FromMilliseconds(800);

                    // Basic HTTP Auth credentials (username is empty, password is 'mediacontrol')
                    var authBytes = System.Text.Encoding.ASCII.GetBytes(":mediacontrol");
                    client.DefaultRequestHeaders.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(authBytes));

                    string json = await client.GetStringAsync("http://localhost:8080/requests/status.json");

                    using (var doc = JsonDocument.Parse(json))
                    {
                        if (doc.RootElement.TryGetProperty("time", out var timeProp) && timeProp.TryGetDouble(out double seconds))
                        {
                            return seconds;
                        }
                    }
                }
            }
            catch
            {
                // Fail quietly if VLC is closing or not responding
            }

            return -1;
        }




        private void CaptureExpandedNodes(
    TreeNodeCollection nodes,
    HashSet<string> expandedNodes)
        {
            foreach (TreeNode node in nodes)
            {
                if (node.IsExpanded)
                {
                    expandedNodes.Add(node.FullPath);
                }

                CaptureExpandedNodes(
                    node.Nodes,
                    expandedNodes);
            }
        }



        private void RestoreExpandedNodes(
    TreeNodeCollection nodes,
    HashSet<string> expandedNodes)
        {
            foreach (TreeNode node in nodes)
            {
                if (expandedNodes.Contains(node.FullPath))
                {
                    node.Expand();
                }

                RestoreExpandedNodes(
                    node.Nodes,
                    expandedNodes);
            }
        }





        private TreeNode FindNodeByFullPath(
    TreeNodeCollection nodes,
    string targetPath)
        {
            foreach (TreeNode node in nodes)
            {
                if (string.Equals(
                    node.FullPath,
                    targetPath,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return node;
                }

                TreeNode found =
                    FindNodeByFullPath(
                        node.Nodes,
                        targetPath);

                if (found != null)
                    return found;
            }

            return null;
        }





        private List<string> _lastMovedLog = new();

        private void BuildShowTree(string filter = "")
        {
            NormalizeSeriesNames();

            treeShows.BeginUpdate();
            try
            {
                // =========================================================================
                // SECTION 1: Capture expanded states and selected node path before clearing
                // =========================================================================
                var expandedShows = new HashSet<string>(
    StringComparer.OrdinalIgnoreCase);

                CaptureExpandedNodes(
                    treeShows.Nodes,
                    expandedShows);

                string selectedFullPath = treeShows.SelectedNode?.FullPath;



                string selectedRootNode = null;
                string selectedShowName = null;
                string selectedSeasonText = null;

                if (treeShows.SelectedNode != null)
                {
                    TreeNode rootNode = treeShows.SelectedNode;

                    while (rootNode.Parent != null)
                    {
                        rootNode = rootNode.Parent;
                    }

                    selectedRootNode =
                        rootNode.Text
                        .Replace("★ ", "")
                        .Trim();

                    if (treeShows.SelectedNode.Parent != null)
                    {
                        // TV Season node
                        if (treeShows.SelectedNode.Text.StartsWith("Season ",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            selectedShowName =
                                treeShows.SelectedNode.Parent.Text
                                .Replace("★ ", "")
                                .Trim();

                            selectedSeasonText =
                                treeShows.SelectedNode.Text
                                .Replace("★ ", "")
                                .Trim();
                        }
                        else
                        {
                            // Film node or show node under smart folders
                            selectedShowName =
                                treeShows.SelectedNode.Text
                                .Replace("★ ", "")
                                .Trim();

                            selectedSeasonText = null;
                        }
                    }
                    else
                    {
                        selectedShowName =
                            treeShows.SelectedNode.Text
                            .Replace("★ ", "")
                            .Trim();
                    }
                }

                    treeShows.Nodes.Clear();

                // =========================================================================
                // SECTION 2: Filter media items
                // =========================================================================
                string cleanFilter = filter.Trim();

                var itemsToDisplay = string.IsNullOrWhiteSpace(cleanFilter)
                    ? items
                    : items.Where(i =>
                        (i.CachedSeriesName != null && i.CachedSeriesName.Contains(cleanFilter, StringComparison.OrdinalIgnoreCase)) ||
                        (i.FileName != null && i.FileName.Contains(cleanFilter, StringComparison.OrdinalIgnoreCase))).ToList();

                bool MatchesSelectedRoot(TreeNode candidate)
                {
                    if (string.IsNullOrWhiteSpace(selectedRootNode) || candidate == null)
                        return true;

                    TreeNode root = candidate;
                    while (root.Parent != null)
                    {
                        root = root.Parent;
                    }

                    string rootClean = root.Text.Replace("★ ", "").Trim();
                    return string.Equals(rootClean, selectedRootNode, StringComparison.OrdinalIgnoreCase);
                }

                TreeNode nodeToSelect = null;
                // =========================================================================
                // SECTION 3: Root Nodes setup ("Continue", "Recently Added" & "Watched")
                // =========================================================================

                // 1. Define helper to identify film items vs TV show episodes
                bool IsFilmItem(MediaItem item)
                {
                    if (!string.IsNullOrEmpty(item.CachedCategory) &&
                        item.CachedCategory.Contains("Film", StringComparison.OrdinalIgnoreCase))
                        return true;

                    if (!string.IsNullOrEmpty(item.FilePath) &&
                        (item.FilePath.Contains(@"\Films\", StringComparison.OrdinalIgnoreCase) ||
                         item.FilePath.Contains(@"\Film\", StringComparison.OrdinalIgnoreCase)))
                        return true;

                    return false;
                }

                // 2. Separate Films from TV Items first
                var filmItems = itemsToDisplay.Where(IsFilmItem).ToList();
                var tvItems = itemsToDisplay.Except(filmItems).ToList();

                // 3. Create "Continue" node at Index 0 if any show or film has progress, markup data, or an unfinished state
                TreeNode topContinueNode = null;

                // Helper to check if a TV show or film has unfinished progress
                bool HasProgress(List<MediaItem> list)
                {
                    bool hasProgressOrMarkup = list.Any(ep => ep.IsWatched(AppConfig.CurrentUser) || ep.GetSavedPosition(AppConfig.CurrentUser) > 0);
                    bool needsFinishing = list
                        .FirstOrDefault(ep => ep.CachedSeason == 1 && ep.CachedEpisode == 1) is MediaItem firstEp &&
                        firstEp.GetSavedPosition(AppConfig.CurrentUser) > 0 &&
                        !firstEp.IsWatched(AppConfig.CurrentUser);

                    return (hasProgressOrMarkup || needsFinishing) && !list.All(ep => ep.IsWatched(AppConfig.CurrentUser));
                }

                // Check TV shows for continue state
                var tvShowGroups = tvItems.GroupBy(i => i.CachedSeriesName);
                var filmGroups = filmItems.GroupBy(f =>
                {
                    string name = f.CachedSeriesName;
                    if (string.IsNullOrWhiteSpace(name) || name.Equals("Films", StringComparison.OrdinalIgnoreCase) || name.Equals("Film", StringComparison.OrdinalIgnoreCase))
                    {
                        return Path.GetFileNameWithoutExtension(f.FilePath);
                    }
                    return name;
                });

                bool hasContinueItems = tvShowGroups.Any(g => HasProgress(g.ToList())) ||
                                        filmGroups.Any(g => HasProgress(g.ToList()));

                if (hasContinueItems)
                {
                    topContinueNode = new TreeNode("Continue");
                    treeShows.Nodes.Add(topContinueNode); // Index 0
                }

                // 4. Create "Recently Added" node directly BELOW "Continue"
                TreeNode topRecentlyAddedNode = null;

                var recentItems = itemsToDisplay
                    .Where(i => i.CachedDateModified != DateTime.MinValue)
                    .ToList();

                if (recentItems.Any())
                {
                    topRecentlyAddedNode = new TreeNode("Recently Added");
                    treeShows.Nodes.Add(topRecentlyAddedNode);

                    DateTime oldestVisibleMonth = new DateTime(
                        DateTime.Now.AddMonths(-5).Year,
                        DateTime.Now.AddMonths(-5).Month,
                        1);

                    TreeNode olderNode = null;

                    var monthGroups = recentItems
                        .GroupBy(i => new DateTime(
                            i.CachedDateModified.Year,
                            i.CachedDateModified.Month,
                            1))
                        .OrderByDescending(g => g.Key);

                    foreach (var monthGroup in monthGroups)
                    {
                        bool isVisibleMonth = monthGroup.Key >= oldestVisibleMonth;

                        TreeNode monthNode;

                        if (isVisibleMonth)
                        {
                            monthNode = topRecentlyAddedNode.Nodes.Add(
                                monthGroup.Key.ToString("MMMM yyyy"));
                        }
                        else
                        {
                            olderNode ??= topRecentlyAddedNode.Nodes.Add("Older...");

                            monthNode = olderNode.Nodes.Add(
                                monthGroup.Key.ToString("MMMM yyyy"));
                        }

                        // =====================================================
                        // TV SHOWS
                        // =====================================================

                        var recentShows = monthGroup
                            .Where(i => !IsFilmItem(i))
                            .GroupBy(i => i.CachedSeriesName)
                            .OrderBy(g => g.Key);

                        foreach (var show in recentShows)
                        {
                            if (string.IsNullOrWhiteSpace(show.Key))
                                continue;

                            string showNameClean = show.Key;
                            var showItems = show.ToList();

                            var showNode = monthNode.Nodes.Add(showNameClean);
                            showNode.Tag = showItems;

                            var seasons = show
                                .GroupBy(i => i.CachedSeason)
                                .OrderBy(g => g.Key);

                            foreach (var season in seasons)
                            {
                                string seasonLabel = "Season " + season.Key;

                                var seasonNode = showNode.Nodes.Add(seasonLabel);
                                seasonNode.Tag = season.ToList();

                                if (string.Equals(selectedRootNode,"Recently Added",StringComparison.OrdinalIgnoreCase) && string.Equals(selectedShowName,showNameClean,StringComparison.OrdinalIgnoreCase) && string.Equals(selectedSeasonText,seasonLabel,StringComparison.OrdinalIgnoreCase))
                                {
                                    nodeToSelect = seasonNode;
                                }
                            }
                        }

                        // =====================================================
                        // FILMS
                        // =====================================================

                        var recentFilms = monthGroup
                            .Where(IsFilmItem)
                            .GroupBy(f => GetFilmTitle(f))
                            .OrderBy(g => g.Key);

                        foreach (var filmGroup in recentFilms)
                        {
                            string filmTitle = filmGroup.Key;

                            var filmNode = monthNode.Nodes.Add(filmTitle);
                            filmNode.Tag = filmGroup.ToList();

                            if (string.Equals(selectedRootNode,"Recently Added",StringComparison.OrdinalIgnoreCase) && string.Equals(selectedShowName,filmTitle,StringComparison.OrdinalIgnoreCase))
                            {
                                nodeToSelect = filmNode;
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(cleanFilter))
                        {
                            monthNode.Expand();
                        }
                    }

                    if (olderNode != null)
                    {
                        olderNode.Collapse();
                    }

                    if (expandedShows.Contains("Recently Added") ||
                        !string.IsNullOrWhiteSpace(cleanFilter))
                    {
                        topRecentlyAddedNode.Expand();
                    }
                }

                // 5. Create "Watched" node directly BELOW "Recently Added"
                TreeNode topWatchedNode = null;
                var hasWatchedItems = itemsToDisplay.Any(i => i.IsWatched(AppConfig.CurrentUser));
                if (hasWatchedItems)
                {
                    topWatchedNode = new TreeNode("Watched");
                    treeShows.Nodes.Add(topWatchedNode); // Placed right after Recently Added
                }

                // =========================================================================
                // SECTION 4: Process Films (Grouped by Release Year, Favorites & Continue)
                // =========================================================================
                if (filmItems.Any())
                {
                    TreeNode filmsNode = new TreeNode("Films");

                    // Calculate index so Films sits below Continue and Watched
                    int filmsIndex = treeShows.Nodes.Count;
                    treeShows.Nodes.Insert(filmsIndex, filmsNode);

                    // 1. Separate out favorited films for the dedicated Favorites sub-folder
                    var favoriteFilms = filmItems.Where(f => f.FavouriteByUser.GetValueOrDefault(AppConfig.CurrentUser)).ToList();

                    if (favoriteFilms.Any())
                    {
                        TreeNode filmFavoritesNode = new TreeNode("★ Favorites");
                        filmsNode.Nodes.Add(filmFavoritesNode);

                        foreach (var favFilmGroup in favoriteFilms
                            .GroupBy(f => GetFilmTitle(f))
                            .OrderBy(g => g.Key))
                        {
                            var groupList = favFilmGroup.ToList();
                            string filmTitle = favFilmGroup.Key;

                            if (filmTitle.Equals("Films", StringComparison.OrdinalIgnoreCase) ||
                                filmTitle.Equals("Film", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            var filmNode = filmFavoritesNode.Nodes.Add("★ " + filmTitle);
                            filmNode.Tag = groupList;

                            if (groupList.All(f => f.IsWatched(AppConfig.CurrentUser)))
                            {
                                filmNode.ForeColor = darkMode ? Color.FromArgb(120, 220, 140) : Color.DarkGreen;
                            }

                            if (string.Equals(selectedRootNode, "Films", StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(selectedShowName, filmTitle, StringComparison.OrdinalIgnoreCase))
                            {
                                nodeToSelect = filmNode;
                            }
                        }
                    }

                    // 2. Group films by Release Year
                    var filmsByYear = filmItems
                        .GroupBy(f => GetFilmYearGroup(f))
                        .OrderByDescending(g => g.Key);

                    TreeNode watchedFilmsNode = null;

                    TreeNode olderFilmsNode = null;

                    int oldestVisibleYear = DateTime.Now.Year - 3;

                    foreach (var yearGroup in filmsByYear)
                    {
                        string yearLabel = yearGroup.Key;

                        TreeNode yearNode;

                        bool isOlderYear =
                            int.TryParse(yearLabel, out int year) &&
                            year < oldestVisibleYear;

                        if (isOlderYear)
                        {
                            olderFilmsNode ??= filmsNode.Nodes.Add("Older...");
                            yearNode = olderFilmsNode.Nodes.Add(yearLabel);
                        }
                        else
                        {
                            yearNode = filmsNode.Nodes.Add(yearLabel);
                        }

                        // Renamed to mainFilmGroups to avoid any CS0136 conflict
                        var mainFilmGroups = yearGroup
                            .GroupBy(f => GetFilmTitle(f))
                            .OrderBy(g => g.Key);

                        TreeNode watchedYearNode = null;

                        foreach (var filmGroup in mainFilmGroups)
                        {
                            var groupList = filmGroup.ToList();
                            bool isFilmWatched = groupList.All(f => f.IsWatched(AppConfig.CurrentUser));
                            string filmTitle = filmGroup.Key;

                            if (filmTitle.Equals("Films", StringComparison.OrdinalIgnoreCase) ||
                                filmTitle.Equals("Film", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            bool isFav = groupList.Any(f => f.FavouriteByUser.GetValueOrDefault(AppConfig.CurrentUser));
                            string nodeText = isFav ? "★ " + filmTitle : filmTitle;
                            bool hasFilmProgress = groupList.Any(f => f.GetSavedPosition(AppConfig.CurrentUser) > 0);

                            if (isFilmWatched)
                            {
                                if (topWatchedNode == null)
                                {
                                    topWatchedNode = new TreeNode("Watched");
                                    int insertIndex = topContinueNode != null ? 1 : 0;
                                    treeShows.Nodes.Insert(insertIndex, topWatchedNode);
                                }

                                if (watchedFilmsNode == null)
                                {
                                    watchedFilmsNode = new TreeNode("Films");
                                    topWatchedNode.Nodes.Add(watchedFilmsNode);
                                }

                                if (watchedYearNode == null)
                                {
                                    watchedYearNode = watchedFilmsNode.Nodes.Add(yearLabel);
                                }

                                var watchedFilmNode = watchedYearNode.Nodes.Add(nodeText);
                                watchedFilmNode.Tag = groupList;
                                watchedFilmNode.ForeColor = darkMode
                                    ? Color.FromArgb(120, 220, 140)
                                    : Color.DarkGreen;
                                if (MatchesSelectedRoot(watchedFilmNode) &&
                                     string.Equals(selectedShowName, filmTitle, StringComparison.OrdinalIgnoreCase))
                                    nodeToSelect = watchedFilmNode;
                            }
                            else if (hasFilmProgress && topContinueNode != null)
                            {
                                // Route partially watched films to Continue
                                var continueFilmNode = topContinueNode.Nodes.Add(nodeText);
                                continueFilmNode.Tag = groupList;
                                if (MatchesSelectedRoot(continueFilmNode) &&
                                     string.Equals(selectedShowName, filmTitle, StringComparison.OrdinalIgnoreCase))
                                    nodeToSelect = continueFilmNode;
                            }
                            else
                            {
                                var filmNode = yearNode.Nodes.Add(nodeText);
                                filmNode.Tag = groupList;
                                if (MatchesSelectedRoot(filmNode) &&
                                    string.Equals(selectedShowName, filmTitle, StringComparison.OrdinalIgnoreCase))
                                    nodeToSelect = filmNode;
                            }
                        }

                        if (expandedShows.Contains(yearLabel) || !string.IsNullOrWhiteSpace(cleanFilter))
                        {
                            yearNode.Expand();
                        }

                        if (watchedYearNode != null && (expandedShows.Contains(yearLabel) || !string.IsNullOrWhiteSpace(cleanFilter)))
                        {
                            watchedYearNode.Expand();
                        }
                    }

                    if (expandedShows.Contains("Films") || !string.IsNullOrWhiteSpace(cleanFilter))
                    {
                        filmsNode.Expand();
                    }


                    if (olderFilmsNode != null && (expandedShows.Contains("Older...") || !string.IsNullOrWhiteSpace(cleanFilter)))
                    {
                        olderFilmsNode.Expand();
                    }



                    if (watchedFilmsNode != null && (expandedShows.Contains("Watched") || !string.IsNullOrWhiteSpace(cleanFilter)))
                    {
                        watchedFilmsNode.Expand();
                    }
                }

                // =========================================================================
                // SECTION 5: Process TV Shows (Strictly TV/Series items with Seasons)
                // =========================================================================
                TreeNode showsRootNode = new TreeNode("Shows");
                treeShows.Nodes.Add(showsRootNode);



                TreeNode favouriteShowsNode = null;

                bool hasFavouriteShows = tvItems.Any(i =>
                    i.FavouriteByUser.GetValueOrDefault(AppConfig.CurrentUser));

                if (hasFavouriteShows)
                {
                    favouriteShowsNode = new TreeNode("★ Favorites");
                    showsRootNode.Nodes.Add(favouriteShowsNode);
                }




                var shows = tvItems
                    .GroupBy(i => i.CachedSeriesName)
                    .OrderBy(g => g.Key);

                foreach (var show in shows)
                {
                    if (string.IsNullOrWhiteSpace(show.Key)) continue;

                    var allShowItems = show.ToList();
                    bool isShowFav = allShowItems.Any(ep => ep.FavouriteByUser.GetValueOrDefault(AppConfig.CurrentUser));
                    string showNameClean = show.Key;
                    string showNodeText = isShowFav ? "★ " + showNameClean : showNameClean;

                    bool isEntireShowWatched = allShowItems.Count > 0 && allShowItems.All(ep => ep.IsWatched(AppConfig.CurrentUser));
                    bool hasAnyWatchedOrProgress = allShowItems.Any(ep => ep.IsWatched(AppConfig.CurrentUser) || ep.GetSavedPosition(AppConfig.CurrentUser) > 0);

                    bool firstEpNeedsFinishing = allShowItems
                        .FirstOrDefault(ep => ep.CachedSeason == 1 && ep.CachedEpisode == 1) is MediaItem firstEp &&
                        firstEp.GetSavedPosition(AppConfig.CurrentUser) > 0 &&
                        !firstEp.IsWatched(AppConfig.CurrentUser);

                    TreeNode showNode;

                    if (isEntireShowWatched)
                    {
                        if (topWatchedNode == null)
                        {
                            topWatchedNode = new TreeNode("Watched");

                            int insertIndex = topContinueNode != null ? 1 : 0;
                            treeShows.Nodes.Insert(insertIndex, topWatchedNode);
                        }

                        TreeNode watchedShowsNode = topWatchedNode.Nodes
                            .Cast<TreeNode>()
                            .FirstOrDefault(n =>
                                n.Text.Equals("Shows",
                                    StringComparison.OrdinalIgnoreCase));

                        if (watchedShowsNode == null)
                        {
                            watchedShowsNode = new TreeNode("Shows");
                            topWatchedNode.Nodes.Add(watchedShowsNode);
                        }

                        showNode = watchedShowsNode.Nodes.Add(showNodeText);
                        showNode.Tag = allShowItems;
                    }
                    else if ((hasAnyWatchedOrProgress || firstEpNeedsFinishing) && topContinueNode != null)
                    {
                        // Route partially watched or started shows (including Episode 1 with ToFinish markup) to "Continue" at top
                        showNode = topContinueNode.Nodes.Add(showNodeText);
                        showNode.Tag = allShowItems;
                    }
                    else
                    {
                        // Unwatched shows go under Shows
                        showNode = showsRootNode.Nodes.Add(showNodeText);
                        showNode.Tag = allShowItems;



                        showNode.Tag = allShowItems;
                    }

                    var seasons = show
                        .GroupBy(i => i.CachedSeason)
                        .OrderBy(g => g.Key);


                    // Add favourite shortcut node regardless of where the show lives
                    if (isShowFav && favouriteShowsNode != null)
                    {
                        TreeNode favNode = favouriteShowsNode.Nodes.Add(showNodeText);
                        favNode.Tag = allShowItems;

                        if (isEntireShowWatched)
                        {
                            favNode.ForeColor = darkMode ? Color.LimeGreen : Color.DarkGreen;
                        }

                        foreach (var season in show
                            .GroupBy(i => i.CachedSeason)
                            .OrderBy(g => g.Key))
                        {
                            var seasonList = season.ToList();
                            bool isSeasonFav = seasonList.Any(ep =>
                                ep.FavouriteByUser.GetValueOrDefault(AppConfig.CurrentUser));
                            bool isSeasonWatched = seasonList.Count > 0 &&
                                seasonList.All(ep => ep.IsWatched(AppConfig.CurrentUser));

                            string seasonLabel = "Season " + season.Key;
                            string nodeText = isSeasonFav
                                ? "★ " + seasonLabel
                                : seasonLabel;

                            var favSeasonNode = favNode.Nodes.Add(nodeText);
                            favSeasonNode.Tag = seasonList;

                            if (isSeasonWatched)
                            {
                                favSeasonNode.ForeColor = darkMode ? Color.LimeGreen : Color.DarkGreen;
                            }
                        }
                    }


                    foreach (var season in seasons)
                    {
                        var seasonList = season.ToList();
                        bool isSeasonFav = seasonList.Any(ep => ep.FavouriteByUser.GetValueOrDefault(AppConfig.CurrentUser));
                        bool isSeasonWatched = seasonList.Count > 0 && seasonList.All(ep => ep.IsWatched(AppConfig.CurrentUser));

                        string seasonLabel = "Season " + season.Key;
                        string nodeText = isSeasonFav ? "★ " + seasonLabel : seasonLabel;

                        var seasonNode = showNode.Nodes.Add(nodeText);
                        seasonNode.Tag = seasonList;

                        // Apply color when all episodes in the season are watched
                        if (isSeasonWatched)
                        {
                            // DarkGreen for Light Mode, Dim gray or LightGreen for Dark Mode
                            seasonNode.ForeColor = darkMode ? Color.LimeGreen : Color.DarkGreen;
                        }

                        if (MatchesSelectedRoot(seasonNode) &&
                            string.Equals(selectedShowName, showNameClean, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(selectedSeasonText, seasonLabel, StringComparison.OrdinalIgnoreCase))
                        {
                            nodeToSelect = seasonNode;
                        }
                    }

                    bool shouldExpandShow = expandedShows.Contains(showNameClean) ||
                                           string.Equals(selectedShowName, showNameClean, StringComparison.OrdinalIgnoreCase) ||
                                           !string.IsNullOrWhiteSpace(cleanFilter);

                    if (shouldExpandShow)
                    {
                        showNode.Expand();
                    }

                    if (MatchesSelectedRoot(showNode) &&
                        string.Equals(selectedShowName, showNameClean, StringComparison.OrdinalIgnoreCase) &&
                        selectedSeasonText == null)
                    {
                        nodeToSelect = showNode;
                    }
                }

                // =========================================================================
                // SECTION 6: Restore expanded folder states & selected node
                // =========================================================================

                if (topContinueNode != null &&
                    (expandedShows.Contains("Continue") ||
                     !string.IsNullOrWhiteSpace(cleanFilter)))
                {
                    topContinueNode.Expand();
                }

                if (topWatchedNode != null &&
                    (expandedShows.Contains("Watched") ||
                     !string.IsNullOrWhiteSpace(cleanFilter)))
                {
                    topWatchedNode.Expand();
                }

                if (showsRootNode != null &&
                    showsRootNode.Nodes.Count > 0 &&
                    (expandedShows.Contains("Shows") ||
                     !string.IsNullOrWhiteSpace(cleanFilter)))
                {
                    showsRootNode.Expand();
                }


                RestoreExpandedNodes(treeShows.Nodes,expandedShows);


                if (nodeToSelect != null)
                {
                    treeShows.SelectedNode = nodeToSelect;
                    nodeToSelect.EnsureVisible();
                }
            }
            finally
            {
                treeShows.EndUpdate();

                UpdateResumeButtonVisibility();
            }
        }



        private string GetFilmTitle(MediaItem f)
        {
            if (f == null || string.IsNullOrEmpty(f.FilePath)) return "Unknown Film";

            // Fall back to folder name if filename is generic (e.g., "movie.mp4", "films.mp4")
            string fileName = Path.GetFileNameWithoutExtension(f.FilePath);
            if (fileName.Equals("movie", StringComparison.OrdinalIgnoreCase) ||
                fileName.Equals("film", StringComparison.OrdinalIgnoreCase) ||
                fileName.Equals("films", StringComparison.OrdinalIgnoreCase) ||
                fileName.Equals("video", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string parentDir = Path.GetDirectoryName(BuildFullPath(f.FilePath));
                    if (!string.IsNullOrEmpty(parentDir))
                    {
                        string dirName = new DirectoryInfo(parentDir).Name;
                        if (!dirName.StartsWith("Season", StringComparison.OrdinalIgnoreCase) && !dirName.Equals("Films", StringComparison.OrdinalIgnoreCase))
                        {
                            fileName = dirName;
                        }
                    }
                }
                catch { }
            }

            // Clean up brackets, dots, and release tags, but PRESERVE the 4-digit year
            string cleaned = fileName.Replace('.', ' ')
                                     .Replace('_', ' ')
                                     .Replace('-', ' ');

            // Strip quality tags, release tags, multi-disc indicators (including c1/c2 and cd1/cd2), and stray "film/films" labels
            string pattern = @"(?i)\b(1080p|720p|4k|2160p|h264|x264|h265|x265|hevc|web-dl|webrip|bluray|hdtv|xvid|aac|dts|cd\s*\d+|c\s*\d+|disc\s*\d+|part\s*\d+|films?)\b";
            cleaned = Regex.Replace(cleaned, pattern, string.Empty);
            cleaned = Regex.Replace(cleaned, @"[\(\[].*?[\)\]]", string.Empty);

            return Regex.Replace(cleaned, @"\s+", " ").Trim();
        }

        private string GetFilmYearGroup(MediaItem f)
        {
            string title = GetFilmTitle(f);
            string fileName = Path.GetFileNameWithoutExtension(f.FilePath);

            // Search across the title, filename, and file path for a 4-digit year (1900–2099)
            string searchTarget = $"{title} {fileName} {f.FilePath}";
            var match = System.Text.RegularExpressions.Regex.Match(searchTarget, @"\b(19\d{2}|20\d{2})\b");

            return match.Success ? match.Value : "Other";
        }




        private void TreeShows_AfterSelect(object sender, TreeViewEventArgs e)
        {
            if (e.Node == null) return;

            // Clear episode summary whenever a tree node (show/season) is selected
            if (txtEpisodeSummary != null)
            {
                txtEpisodeSummary.Clear();
                txtEpisodeSummary.Visible = false;
            }

            if (e.Node.Tag is List<MediaItem> seasonItems)
            {
                currentEpisodes = seasonItems;
                LoadEpisodes(currentEpisodes);

                // Auto-resize columns to fit both the column header AND the longest item text
                foreach (ColumnHeader column in listEpisodes.Columns)
                {
                    column.Width = -2;
                }

                UpdateButtonStates();
            }
            else
            {
                listEpisodes.Items.Clear();
                currentEpisodes = new List<MediaItem>();

                // Reset title back to original
                this.Text = "Media Control";
            }
        }


        private async void treeShows_AfterSelect(object sender, TreeViewEventArgs e)
        {
            if (e.Node == null) return;

            string nodeText = e.Node.Text.Replace("★ ", "").Trim();

            if (nodeText.Equals("Favorites",
        StringComparison.OrdinalIgnoreCase))
            {
                _posterCancellationTokenSource?.Cancel();
                picPoster.Image = null;

                if (txtEpisodeSummary != null)
                {
                    txtEpisodeSummary.Clear();
                    txtEpisodeSummary.Visible = false;
                }

                return;
            }

            // 1. Check if this node belongs to a Film branch anywhere in its ancestry OR is a film item
            bool isFilmBranch = false;
            TreeNode checkNode = e.Node;
            while (checkNode != null)
            {
                string checkName = checkNode.Text.Trim();
                if (checkName.Equals("Films", StringComparison.OrdinalIgnoreCase) ||
                    checkName.Equals("Film", StringComparison.OrdinalIgnoreCase))
                {
                    if (checkNode != e.Node)
                    {
                        isFilmBranch = true;
                    }
                    break;
                }
                checkNode = checkNode.Parent;
            }

            // Fallback check: If the node's Tag contains film items, treat it as a film branch
            if (!isFilmBranch && e.Node.Tag is List<MediaItem> tagList && tagList.Any(IsFilmItem))
            {
                isFilmBranch = true;
            }
            else if (!isFilmBranch && e.Node.Tag is MediaItem singleTagItem && IsFilmItem(singleTagItem))
            {
                isFilmBranch = true;
            }

            // Walk up to the absolute root node to check the top-level section
            string rootName = e.Node.Text.Trim();

            TreeNode currentNode = e.Node;

            // Walk upwards until we find the actual show node
            while (currentNode.Parent != null)
            {
                string parentText =
                    currentNode.Parent.Text.Replace("★ ", "").Trim();

                if (parentText.Equals("Favorites",
                        StringComparison.OrdinalIgnoreCase))
                {
                    currentNode = currentNode.Parent;
                    continue;
                }


                if (parentText.Equals("Continue",
        StringComparison.OrdinalIgnoreCase) ||
    parentText.Equals("Watched",
        StringComparison.OrdinalIgnoreCase) ||
    parentText.Equals("Recently Added",
        StringComparison.OrdinalIgnoreCase) ||
    parentText.Equals("Older...",
        StringComparison.OrdinalIgnoreCase) ||
    parentText.Equals("Shows",
        StringComparison.OrdinalIgnoreCase) ||
    parentText.Equals("Films",
        StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                rootName = parentText;
                currentNode = currentNode.Parent;
            }

            // 2. Handle Film nodes (whether under Films, Watched, or Continue)
            if (isFilmBranch || rootName.Equals("Films", StringComparison.OrdinalIgnoreCase))
            {
                bool isContainer = e.Node.Tag == null ||
                    nodeText.Equals("Other", StringComparison.OrdinalIgnoreCase) ||
                    nodeText.Equals("Films", StringComparison.OrdinalIgnoreCase) ||
                    nodeText.Equals("Film", StringComparison.OrdinalIgnoreCase) ||
                    nodeText.Equals("Watched", StringComparison.OrdinalIgnoreCase) ||
                    nodeText.Equals("Continue", StringComparison.OrdinalIgnoreCase) ||
                    nodeText.Equals("Favorites", StringComparison.OrdinalIgnoreCase) ||
                    nodeText.Equals("★ Favorites", StringComparison.OrdinalIgnoreCase) ||
                    Regex.IsMatch(nodeText, @"^(19|20)\d{2}$");

                if (isContainer)
                {
                    _posterCancellationTokenSource?.Cancel();
                    picPoster.Image = null;
                    if (txtEpisodeSummary != null)
                    {
                        txtEpisodeSummary.Clear();
                        txtEpisodeSummary.Visible = false;
                    }
                    return;
                }

                // Trigger movie poster loading (the list selection handles the summary text now)
                _ = LoadAutoFilmPosterAsync(nodeText);
                return;
            }

            // 3. Extract the clean show title for TV Shows
            string showTitle = rootName.Replace("★ ", "").Trim();

            // 4. Handle smart/dynamic folders (Continue, Watched, Recently Added) for TV Shows
            bool isUnderSmartFolder = false;
            for (TreeNode anc = e.Node; anc != null; anc = anc.Parent)
            {
                string ancText = anc.Text.Replace("★ ", "").Trim();
                if (ancText.Equals("Continue", StringComparison.OrdinalIgnoreCase) ||
                    ancText.Equals("Watched", StringComparison.OrdinalIgnoreCase) ||
                    ancText.Equals("Recently Added", StringComparison.OrdinalIgnoreCase))
                {
                    isUnderSmartFolder = true;
                    break;
                }
            }

            if (isUnderSmartFolder)
            {
                if (e.Node.Tag is List<MediaItem> tagItems && tagItems.Count > 0 &&
                    !string.IsNullOrWhiteSpace(tagItems[0].CachedSeriesName))
                {
                    showTitle = tagItems[0].CachedSeriesName;
                }
                else if (e.Node.Tag is MediaItem mediaItem && !string.IsNullOrWhiteSpace(mediaItem.CachedSeriesName))
                {
                    showTitle = mediaItem.CachedSeriesName;
                }
                else if (e.Node.Parent != null)
                {
                    // If a Season node is selected, its parent is the Show node
                    TreeNode showCandidate = e.Node.Text.StartsWith("Season ", StringComparison.OrdinalIgnoreCase)
                        ? e.Node.Parent
                        : e.Node;

                    showTitle = showCandidate.Text.Replace("★ ", "").Trim();
                }
                else
                {
                    _posterCancellationTokenSource?.Cancel();
                    picPoster.Image = null;
                    return;
                }
            }

            // Ignore virtual folders and grouping nodes
            if (IsVirtualFolder(showTitle))
            {
                _posterCancellationTokenSource?.Cancel();
                picPoster.Image = null;
                return;
            }

            // Fire asynchronously for TV Shows
            _ = LoadAutoOnlinePosterAsync(showTitle);


        }




        private bool IsVirtualFolder(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return true;

            text = text.Replace("★ ", "").Trim();

            string[] virtualFolders =
            {
        "Top",
        "Continue",
        "Watched",
        "Recently Added",
        "Recently added",
        "Films",
        "Film",
        "Older...",
        "Shows",
        "Favorites"
    };

            if (virtualFolders.Any(v =>
                v.Equals(text, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            string[] monthNames =
{
    "January","February","March","April","May","June",
    "July","August","September","October","November","December"
};

            if (monthNames.Any(m =>
                text.StartsWith(m + " ",
                    StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }





        private async void listEpisodes_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_isProcessingStop) return;

            if (listEpisodes.SelectedItems.Count > 0)
            {
                var selectedMedia = listEpisodes.SelectedItems[0].Tag as MediaItem;
                UpdatePlayButtonText(selectedMedia);

                if (txtEpisodeSummary != null && selectedMedia != null)
                {
                    txtEpisodeSummary.Clear();

                    Color textColor = darkMode ? Color.White : Color.Black;
                    Color accentColor = darkMode ? Color.LightSkyBlue : Color.Navy;
                    Color mutedColor = darkMode ? Color.DarkGray : Color.DimGray;

                    // Determine if the selected media item is a film
                    bool isFilm = (!string.IsNullOrEmpty(selectedMedia.CachedCategory) && selectedMedia.CachedCategory.Contains("Film", StringComparison.OrdinalIgnoreCase)) ||
                                  (!string.IsNullOrEmpty(selectedMedia.FilePath) && (selectedMedia.FilePath.Contains(@"\Films\", StringComparison.OrdinalIgnoreCase) || selectedMedia.FilePath.Contains(@"\Film\", StringComparison.OrdinalIgnoreCase)));

                    string durationStr = selectedMedia.Duration > TimeSpan.Zero
                        ? (selectedMedia.Duration.Hours > 0 ? selectedMedia.Duration.ToString(@"h\:mm\:ss") : selectedMedia.Duration.ToString(@"m\:ss"))
                        : "--:--";

                    // Fix film title resolution: don't use CachedSeriesName ("Films") for movies
                    string cleanTitle;
                    if (isFilm)
                    {
                        var titleProp = selectedMedia.GetType().GetProperty("Title")?.GetValue(selectedMedia) as string;
                        var nameProp = selectedMedia.GetType().GetProperty("Name")?.GetValue(selectedMedia) as string;
                        cleanTitle = !string.IsNullOrEmpty(titleProp) ? titleProp : (!string.IsNullOrEmpty(nameProp) ? nameProp : Path.GetFileNameWithoutExtension(selectedMedia.FilePath));
                    }
                    else
                    {
                        cleanTitle = selectedMedia.CachedSeriesName ?? Path.GetFileNameWithoutExtension(selectedMedia.FilePath);
                    }

                    // Clean up release years or tags for better matching
                    cleanTitle = Regex.Replace(cleanTitle, @"\b(19|20)\d{2}\b", "");
                    cleanTitle = Regex.Replace(cleanTitle, @"(?i)(1080p|720p|bluray|web-dl|x264|x265)", "").Trim();

                    string fullMediaPath = BuildFullPath(selectedMedia.FilePath);

                    if (isFilm)
                    {
                        // ==========================================
                        // FILM METADATA DISPLAY (Local -> Cache -> TMDb)
                        // ==========================================
                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                        txtEpisodeSummary.SelectionColor = accentColor;
                        txtEpisodeSummary.AppendText($"{cleanTitle}\n");

                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Italic);
                        txtEpisodeSummary.SelectionColor = mutedColor;
                        txtEpisodeSummary.AppendText("Movie / Film Release\n\n");

                        string tmdbApiKey = _userSettings?.TmdbApiKey?.Trim();
                        string year = Regex.Match($"{selectedMedia.FilePath} {cleanTitle}", @"\b(19\d{2}|20\d{2})\b").Value;
                        string searchTitle = Regex.Replace(cleanTitle, @"\b(19|20)\d{2}\b", "").Trim();

                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9f, FontStyle.Italic);
                        txtEpisodeSummary.SelectionColor = mutedColor;
                        txtEpisodeSummary.AppendText("Loading film summary...\n");
                        txtEpisodeSummary.Visible = true;

                        SummaryResult filmResult = null;
                        try
                        {
                            filmResult = await TextSummaryLoader.ResolveFilmSummaryAsync(
                                fullMediaPath,
                                searchTitle,
                                year,
                                RootFolder,
                                tmdbApiKey,
                                _userSettings?.DisableTmdbApi == true);

                        }
                        catch { }

                        // Ensure selection hasn't changed during the async call
                        if (listEpisodes.SelectedItems.Count == 0 || listEpisodes.SelectedItems[0].Tag != selectedMedia)
                            return;

                        string moviePlot = filmResult?.Summary;
                        double? tmdbRating = filmResult?.Rating;
                        string sourceLabel = !string.IsNullOrWhiteSpace(filmResult?.Source)
                            ? filmResult.Source
                            : (string.IsNullOrWhiteSpace(tmdbApiKey) ? "None" : "TMDb");

                        txtEpisodeSummary.Clear();

                        // Header
                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                        txtEpisodeSummary.SelectionColor = accentColor;
                        txtEpisodeSummary.AppendText($"{cleanTitle}\n");

                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Italic);
                        txtEpisodeSummary.SelectionColor = mutedColor;
                        txtEpisodeSummary.AppendText("Movie / Film Release\n\n");

                        // Star Rating & Source
                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                        txtEpisodeSummary.SelectionColor = Color.Gold;
                        txtEpisodeSummary.AppendText("★ Rating: ");

                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                        txtEpisodeSummary.SelectionColor = textColor;
                        txtEpisodeSummary.AppendText(tmdbRating.HasValue && tmdbRating.Value > 0
                            ? $"{tmdbRating.Value:F1} / 10\nSource: {sourceLabel}\n\n"
                            : $"N/A\nSource: {sourceLabel}\n\n");

                        // Plot Summary
                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                        txtEpisodeSummary.SelectionColor = mutedColor;
                        txtEpisodeSummary.AppendText("Plot Summary:\n");

                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                        txtEpisodeSummary.SelectionColor = textColor;

                        if (!string.IsNullOrWhiteSpace(moviePlot))
                        {
                            txtEpisodeSummary.AppendText($"{moviePlot}\n\n");
                        }
                        else if (string.IsNullOrWhiteSpace(tmdbApiKey))
                        {
                            txtEpisodeSummary.AppendText("No custom summary found and no TMDb API key set. Add a summary.txt beside the film or set a TMDb key in Options.\n\n");
                        }
                        else
                        {
                            txtEpisodeSummary.AppendText("No summary available for this film.\n\n");
                        }

                        // Footer
                        txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                        txtEpisodeSummary.SelectionColor = mutedColor;
                        txtEpisodeSummary.AppendText($"Duration: {durationStr}    |    File: {Path.GetFileName(selectedMedia.FilePath)}");

                        txtEpisodeSummary.Visible = true;
                        return;
                    }

                    // ==========================================
                    // TV SHOW EPISODE DISPLAY (Local -> Cache -> TVMaze)
                    // ==========================================
                    string showName = selectedMedia.CachedSeriesName ?? "Unknown Show";
                    int targetSeason = selectedMedia.CachedSeason;
                    int targetEpisode = selectedMedia.CachedEpisode;

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                    txtEpisodeSummary.SelectionColor = accentColor;
                    txtEpisodeSummary.AppendText($"{showName}\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                    txtEpisodeSummary.SelectionColor = textColor;
                    txtEpisodeSummary.AppendText($"Season {targetSeason} | Episode {targetEpisode}\n\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9f, FontStyle.Italic);
                    txtEpisodeSummary.SelectionColor = mutedColor;
                    txtEpisodeSummary.AppendText("Loading episode summary & rating...\n");
                    txtEpisodeSummary.Visible = true;

                    SummaryResult epResult = null;
                    try
                    {
                        epResult = await TextSummaryLoader.ResolveTvEpisodeSummaryAsync(
                            fullMediaPath,
                            showName,
                            targetSeason,
                            targetEpisode,
                            RootFolder,
                            _userSettings?.DisableTvMazeApi == true);
                    }
                    catch { }

                    if (listEpisodes.SelectedItems.Count == 0 || listEpisodes.SelectedItems[0].Tag != selectedMedia)
                        return;

                    string episodeSummary = epResult?.Summary;
                    double? episodeRating = epResult?.Rating;
                    string tvSourceLabel = !string.IsNullOrWhiteSpace(epResult?.Source) ? epResult.Source : "TVMaze";

                    txtEpisodeSummary.Clear();

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                    txtEpisodeSummary.SelectionColor = accentColor;
                    txtEpisodeSummary.AppendText($"{showName}\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                    txtEpisodeSummary.SelectionColor = textColor;
                    txtEpisodeSummary.AppendText($"Season {targetSeason} | Episode {targetEpisode}\n\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                    txtEpisodeSummary.SelectionColor = Color.Gold;
                    txtEpisodeSummary.AppendText("★ Rating: ");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                    txtEpisodeSummary.SelectionColor = textColor;
                    txtEpisodeSummary.AppendText(episodeRating.HasValue
                        ? $"{episodeRating.Value:F1} / 10\nSource: {tvSourceLabel}\n\n"
                        : $"N/A\nSource: {tvSourceLabel}\n\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                    txtEpisodeSummary.SelectionColor = mutedColor;
                    txtEpisodeSummary.AppendText("Plot Summary:\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                    txtEpisodeSummary.SelectionColor = textColor;

                    string cleanPlot = !string.IsNullOrWhiteSpace(episodeSummary)
                        ? Regex.Replace(episodeSummary, "<.*?>", string.Empty)
                        : "No summary available for this episode.";

                    txtEpisodeSummary.AppendText($"{cleanPlot}\n\n");

                    txtEpisodeSummary.SelectionFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                    txtEpisodeSummary.SelectionColor = mutedColor;
                    txtEpisodeSummary.AppendText($"Duration: {durationStr}    |    File: {Path.GetFileName(selectedMedia.FilePath)}");

                    txtEpisodeSummary.Visible = true;
                }
            }
            else
            {
                btnPlay.Text = "Play";
                if (txtEpisodeSummary != null)
                {
                    txtEpisodeSummary.Clear();
                    txtEpisodeSummary.Visible = false;
                }
            }
        }


        private void TreeShows_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }


        private class GitHubRelease
        {
            public string tag_name { get; set; }
            public string html_url { get; set; }
            public string body { get; set; }
        }



        // 1.SkipAllExisting
        private class DragState
        {
            public bool SkipAllExisting { get; set; }
        }

        // 2. Updated DragDrop handler
        private async void TreeShows_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            string[] droppedPaths = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (droppedPaths == null || droppedPaths.Length == 0) return;

            Point pt = treeShows.PointToClient(new Point(e.X, e.Y));
            TreeNode targetNode = treeShows.GetNodeAt(pt);

            string targetDir = RootFolder;

            if (targetNode != null)
            {
                var itemsFromNode = GetItemsFromNode(targetNode);
                var firstItem = itemsFromNode.FirstOrDefault();

                if (firstItem != null)
                {
                    string fullPath = BuildFullPath(firstItem.FilePath);
                    string folder = Path.GetDirectoryName(fullPath);

                    if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    {
                        targetDir = folder;
                    }
                }
            }

            var state = new DragState();

            try
            {
                await Task.Run(() =>
                {
                    foreach (string path in droppedPaths)
                    {
                        if (Directory.Exists(path))
                        {
                            string destFolder = Path.Combine(targetDir, Path.GetFileName(path));
                            CopyDirectoryWithVideos(path, destFolder, state);
                        }
                        else if (File.Exists(path))
                        {
                            string ext = Path.GetExtension(path).ToLower();
                            if (VideoExtensions.Contains(ext))
                            {
                                string destPath = Path.Combine(targetDir, Path.GetFileName(path));
                                CopyFileSafely(path, destPath, state);
                            }
                        }
                    }
                });

                RefreshAll();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to copy dropped items: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // 3. Updated CopyFileSafely method using DragState
        private void CopyFileSafely(string sourceFile, string destFile, DragState state)
        {
            if (File.Exists(destFile))
            {
                if (state.SkipAllExisting) return;

                bool shouldOverwrite = false;

                this.Invoke((MethodInvoker)delegate
                {
                    var result = DarkMessageBox.Show(
                        this,
                        $"The file '{Path.GetFileName(destFile)}' already exists in the target folder.\n\nDo you want to overwrite it?",
                        "File Conflict",
                        MessageBoxButtons.YesNoCancel
                    );

                    if (result == DialogResult.Yes)
                    {
                        shouldOverwrite = true;
                    }
                    else if (result == DialogResult.Cancel)
                    {
                        state.SkipAllExisting = true;
                    }
                });

                if (state.SkipAllExisting || !shouldOverwrite) return;
            }

            File.Copy(sourceFile, destFile, true);
        }

        // 4. Updated CopyDirectoryWithVideos method using DragState
        private void CopyDirectoryWithVideos(string sourceDir, string destDir, DragState state)
        {
            Directory.CreateDirectory(destDir);

            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string ext = Path.GetExtension(file).ToLower();
                if (VideoExtensions.Contains(ext))
                {
                    string destFile = Path.Combine(destDir, Path.GetFileName(file));
                    CopyFileSafely(file, destFile, state);
                }
            }

            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                string newDestDir = Path.Combine(destDir, Path.GetFileName(subDir));
                CopyDirectoryWithVideos(subDir, newDestDir, state);
            }
        }


        private async Task LoadAutoOnlinePosterAsync(string mediaPathOrTitle)
        {
            if (string.IsNullOrWhiteSpace(mediaPathOrTitle))
            {
                picPoster.Image = null;
                return;
            }

            try
            {
                string targetDir = null;
                string sourceNameToClean = CleanMediaTitle(mediaPathOrTitle);

                var node = treeShows.SelectedNode;
                MediaItem matchedItem = null;

                if (node != null)
                {
                    // Season node
                    if (node.Tag is List<MediaItem> list && list.Any())
                    {
                        matchedItem = list.FirstOrDefault();
                    }
                    // Episode node
                    else if (node.Tag is MediaItem singleItem)
                    {
                        matchedItem = singleItem;
                    }
                    // Show node (Tag == null)
                    else
                    {
                        string showName = node.Text.Replace("★ ", "").Trim();

                        matchedItem = items.FirstOrDefault(i =>
                            !string.IsNullOrWhiteSpace(i.CachedSeriesName) &&
                            string.Equals(
                                i.CachedSeriesName,
                                showName,
                                StringComparison.OrdinalIgnoreCase));
                    }
                }

                if (matchedItem != null &&
                    !string.IsNullOrWhiteSpace(matchedItem.FilePath))
                {
                    string fullPath = BuildFullPath(matchedItem.FilePath);

                    if (File.Exists(fullPath))
                    {
                        string seasonDir = Path.GetDirectoryName(fullPath);

                        if (!string.IsNullOrEmpty(seasonDir))
                        {
                            string seasonName = Path.GetFileName(seasonDir);

                            // If inside Season X folder move up to show folder
                            if (seasonName.StartsWith("Season ", StringComparison.OrdinalIgnoreCase))
                            {
                                targetDir = Directory.GetParent(seasonDir)?.FullName;
                            }
                            else
                            {
                                targetDir = seasonDir;
                            }
                        }
                    }
                }

                // Fallback if we still couldn't locate a show folder
                if (string.IsNullOrEmpty(targetDir))
                {
                    try
                    {
                        string resolvedPath = BuildFullPath(mediaPathOrTitle);

                        if (Directory.Exists(resolvedPath))
                        {
                            targetDir = resolvedPath;
                        }
                        else if (File.Exists(resolvedPath))
                        {
                            targetDir = Path.GetDirectoryName(resolvedPath);
                        }
                    }
                    catch
                    {
                        // Ignore
                    }
                }

                // Last fallback for poster search name
                if (string.IsNullOrWhiteSpace(sourceNameToClean) &&
                    !string.IsNullOrEmpty(targetDir))
                {
                    sourceNameToClean = Path.GetFileName(targetDir);
                }

                _posterCancellationTokenSource?.Cancel();
                _posterCancellationTokenSource = new CancellationTokenSource();

                int? tvMazeShowId = null;

                bool onlineEnabled =
                    _userSettings?.DisableTvMazeApi != true;

                if (onlineEnabled &&
                    matchedItem != null &&
                    !string.IsNullOrWhiteSpace(matchedItem.FilePath))
                {
                    // Only retrieve an already saved TVMaze ID.
                    // Never perform an API search or open a selection
                    // dialog during ordinary TreeView navigation.
                    tvMazeShowId = TvMazeMatchManager.GetSavedId(
                        RootFolder,
                        BuildFullPath(matchedItem.FilePath));
                }


                Image posterImg = await PosterManager.ResolveOrDownloadTvPosterAsync(
                    targetDir,
                    sourceNameToClean,
                    RootFolder,
                    _posterCancellationTokenSource.Token,
                    !onlineEnabled || !tvMazeShowId.HasValue,
                    tvMazeShowId);

                if (!_posterCancellationTokenSource.Token.IsCancellationRequested)
                {
                    picPoster.Image = posterImg;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Auto-poster error: {ex.Message}");
                picPoster.Image = null;
            }
        }

        private async Task LoadAutoFilmPosterAsync(string mediaPathOrTitle)
        {
            if (string.IsNullOrWhiteSpace(mediaPathOrTitle))
            {
                picPoster.Image = null;
                return;
            }

            string trimmed = mediaPathOrTitle.Replace("★ ", "").Trim();
            bool isSystemOrYear = trimmed.Equals("Continue", StringComparison.OrdinalIgnoreCase) ||
                                  trimmed.Equals("Watched", StringComparison.OrdinalIgnoreCase) ||
                                  trimmed.Equals("Films", StringComparison.OrdinalIgnoreCase) ||
                                  Regex.IsMatch(trimmed, @"^(19|20)\d{2}$");

            if (isSystemOrYear)
            {
                _posterCancellationTokenSource?.Cancel();
                picPoster.Image = null;
                return;
            }

            try
            {
                _posterCancellationTokenSource?.Cancel();

                // 1. Directly resolve the MediaItem from the selected tree node's Tag first
                MediaItem matchedFilm = null;
                var node = treeShows.SelectedNode;
                if (node != null)
                {
                    if (node.Tag is List<MediaItem> list)
                    {
                        matchedFilm = list.FirstOrDefault(IsFilmItem) ?? list.FirstOrDefault();
                    }
                    else if (node.Tag is MediaItem singleItem)
                    {
                        matchedFilm = singleItem;
                    }
                }

                // 2. Fallback to global search if the tag doesn't contain a direct reference
                if (matchedFilm == null)
                {
                    matchedFilm = items?.FirstOrDefault(i =>
                        IsFilmItem(i) && (
                            string.Equals(Path.GetFileNameWithoutExtension(i.FilePath), trimmed, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(i.CachedSeriesName, trimmed, StringComparison.OrdinalIgnoreCase)
                        ));
                }

                string targetDir = null;
                string movieFileName = trimmed;

                if (matchedFilm != null && !string.IsNullOrEmpty(matchedFilm.FilePath))
                {
                    string fullPath = BuildFullPath(matchedFilm.FilePath);
                    if (File.Exists(fullPath))
                    {
                        targetDir = Path.GetDirectoryName(fullPath);
                        movieFileName = Path.GetFileNameWithoutExtension(fullPath);
                    }
                }

                _posterCancellationTokenSource = new CancellationTokenSource();

                Image posterImg = await PosterManager.ResolveOrDownloadFilmPosterAsync(
                    targetDir,
                    movieFileName,
                    RootFolder,
                    _userSettings?.TmdbApiKey,
                    _posterCancellationTokenSource.Token,
                    _userSettings?.DisableTmdbApi == true);

                if (!_posterCancellationTokenSource.Token.IsCancellationRequested)
                {
                    picPoster.Image = posterImg;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Film poster error: {ex.Message}");
                picPoster.Image = null;
            }
        }


        private async Task SaveAndMergeState()
        {
            var localItemsSnapshot = items != null ? items.ToList() : new List<MediaItem>();
            var currentUser = AppConfig.CurrentUser ?? "Default";
            var jsonPath = JsonPath;
            var rootFolder = RootFolder;

            await Task.Run(() =>
            {
                int retries = 3;
                while (retries > 0)
                {
                    try
                    {
                        // 1. Create a timestamped backup before touching disk
                        CreateJsonBackup();

                        // 2. Load existing persistent database from disk if it exists
                        var masterDatabaseItems = File.Exists(jsonPath) ? MediaCache.Load(jsonPath) : new List<MediaItem>();

                        // Build a master lookup dictionary by relative path to track all known history permanently
                        var masterDict = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);

                        foreach (var dbItem in masterDatabaseItems)
                        {
                            if (string.IsNullOrEmpty(dbItem.FilePath)) continue;
                            string relPath = Path.GetRelativePath(rootFolder, BuildFullPath(dbItem.FilePath));
                            if (!masterDict.ContainsKey(relPath))
                            {
                                masterDict[relPath] = dbItem;
                            }
                        }

                        // 3. Merge every currently active in-memory item into the master database dictionary
                        foreach (var localItem in localItemsSnapshot)
                        {
                            if (string.IsNullOrEmpty(localItem.FilePath)) continue;
                            string relPath = Path.GetRelativePath(rootFolder, BuildFullPath(localItem.FilePath));

                            if (masterDict.TryGetValue(relPath, out var existingMasterItem))
                            {
                                existingMasterItem.WatchedByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                                existingMasterItem.FavouriteByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                                existingMasterItem.SavedPositionByUser ??= new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

                                localItem.WatchedByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                                localItem.FavouriteByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                                localItem.SavedPositionByUser ??= new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

                                // Allow local watched state (including resets/un-marking for rewatches) to take priority
                                if (localItem.WatchedByUser.TryGetValue(currentUser, out var localWatched))
                                {
                                    existingMasterItem.WatchedByUser[currentUser] = localWatched;
                                }
                                else if (!existingMasterItem.WatchedByUser.ContainsKey(currentUser))
                                {
                                    existingMasterItem.WatchedByUser[currentUser] = false;
                                }

                                // UPDATED: Allow local favorite state to take priority so toggling off (removing) works properly
                                if (localItem.FavouriteByUser.TryGetValue(currentUser, out var localFavBool))
                                {
                                    existingMasterItem.FavouriteByUser[currentUser] = localFavBool;
                                }

                                // Preserve furthest playback position
                                double masterPos = existingMasterItem.SavedPositionByUser.TryGetValue(currentUser, out var mp) ? mp : 0;
                                double localPos = localItem.SavedPositionByUser.TryGetValue(currentUser, out var lp) ? lp : 0;
                                existingMasterItem.SavedPositionByUser[currentUser] = Math.Max(masterPos, localPos);

                                // Preserve rewatch counts across merges
                                existingMasterItem.RewatchCountByUser ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                localItem.RewatchCountByUser ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                                if (localItem.RewatchCountByUser.TryGetValue(currentUser, out var localRewatchCount))
                                {
                                    int masterRewatchCount = existingMasterItem.RewatchCountByUser.TryGetValue(currentUser, out var mrc) ? mrc : 0;
                                    existingMasterItem.RewatchCountByUser[currentUser] = Math.Max(masterRewatchCount, localRewatchCount);
                                }

                                // Update path in case it was renamed
                                existingMasterItem.FilePath = localItem.FilePath;

                            }
                            else
                            {
                                // Brand new item: add it cleanly to our master history tracker
                                masterDict[relPath] = localItem;
                            }
                        }

                        // Collect the final combined list ensuring NO historical watched data is ever dropped
                        var finalMergedList = masterDict.Values.ToList();

                        // 4. Save safely to both master NAS and local cache
                        MediaCache.Save(jsonPath, finalMergedList);
                        MediaCache.SaveLocal(finalMergedList);

                        items = finalMergedList;

                        break; // Success
                    }
                    catch (IOException) when (retries > 1)
                    {
                        retries--;
                        Thread.Sleep(200);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[SaveAndMergeError] {ex.Message}");
                        break;
                    }
                }
            });
        }



        private void CreateJsonBackup()
        {
            try
            {
                if (!File.Exists(JsonPath)) return;

                // 1. Local AppData backup directory
                string appDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MediaControlApp"
                );
                string backupDir = Path.Combine(appDataFolder, "media_state_backups");
                Directory.CreateDirectory(backupDir);

                // 2. Extract the active folder name (e.g., "Jacks Shows" or NAS directory name)
                string activeFolder = MediaCache.GetActiveRootDirectory().TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar
                );
                string folderName = Path.GetFileName(activeFolder);

                if (string.IsNullOrWhiteSpace(folderName))
                {
                    folderName = "Root";
                }

                // Clean folder name for safe filename usage
                string safeFolderName = string.Join("_", folderName.Split(Path.GetInvalidFileNameChars()));

                // 3. Format: media_state_[FolderName]_[Timestamp].json
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss_fff");
                string backupFile = Path.Combine(backupDir, $"media_state_{safeFolderName}_{timestamp}.json");

                File.Copy(JsonPath, backupFile, overwrite: true);

                // 4. Retain the 15 most recent backups
                int maxBackups = 15;
                var backupFiles = new DirectoryInfo(backupDir)
                    .GetFiles("media_state_*.json")
                    .OrderByDescending(f => f.CreationTime)
                    .Skip(maxBackups);

                foreach (var file in backupFiles)
                {
                    try { file.Delete(); } catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to create local backup: {ex.Message}");
            }
        }



        private async void LoadEpisodes(List<MediaItem> eps)
        {
            listEpisodes.Items.Clear();

            TimeSpan totalDuration = TimeSpan.Zero;
            TimeSpan remainingDuration = TimeSpan.Zero;

            var itemsNeedingDuration = new List<(ListViewItem Item, MediaItem Ep, string FullPath)>();

            foreach (var ep in eps
    .OrderBy(i => i.CachedSeason)
    .ThenBy(i => i.CachedEpisode)
    .ThenByDescending(i => i.FavouriteByUser != null &&
                           i.FavouriteByUser.TryGetValue(AppConfig.CurrentUser, out bool f) &&
                           f))
            {
                bool isFav = ep.FavouriteByUser != null && ep.FavouriteByUser.TryGetValue(AppConfig.CurrentUser, out bool f) && f;
                string displayName = isFav ? "★ " + ep.FileName : ep.FileName;
                string fullPath = ep.FilePath;

                totalDuration += ep.Duration;
                if (!ep.IsWatched(AppConfig.CurrentUser))
                {
                    remainingDuration += ep.Duration;
                }

                var li = new ListViewItem(displayName);                       // 0: colName
                li.SubItems.Add(ep.CachedSeason.ToString());                   // 1: colSeason
                li.SubItems.Add(ep.CachedEpisode.ToString());                  // 2: colEpisode

                // 3: colDuration
                // Ensures we handle TimeSpan or raw seconds safely, with padded minutes (e.g. 05:20 instead of 5:20)
                TimeSpan ts = ep.Duration is TimeSpan t ? t : TimeSpan.FromSeconds(Convert.ToDouble(ep.Duration));

                string durationDisplay = ts > TimeSpan.Zero
                    ? (ts.Hours > 0 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss"))
                    : "--:--";

                li.SubItems.Add(durationDisplay);

                // 4: colWatched
                bool isPartial = ep.GetSavedPosition(AppConfig.CurrentUser) > 0 && !ep.IsWatched(AppConfig.CurrentUser);
                li.SubItems.Add(GetWatchedDisplay(ep, isPartial));

                // 5: colDateModified (UK dd/MM/yyyy)
                DateTime dt = ep.CachedDateModified;
                string dateUkDisplay = dt != DateTime.MinValue
                    ? dt.ToString("dd/MM/yyyy")
                    : "N/A";
                li.SubItems.Add(dateUkDisplay);

                li.Tag = ep;
                listEpisodes.Items.Add(li);

                if (ep.Duration == TimeSpan.Zero)
                {
                    itemsNeedingDuration.Add((li, ep, fullPath));
                }
            }

            // 1. Hydrate missing durations immediately using the local C-drive cache
            // Load local cache without blocking the UI
            List<MediaItem> cachedItems = await Task.Run(() => MediaCache.LoadLocal());

            // Stop processing if the user has selected another season
            if (!ReferenceEquals(currentEpisodes, eps) || IsDisposed)
                return;
            var cacheDict = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in cachedItems)
            {
                string key = item.FilePath;
                if (!string.IsNullOrEmpty(key))
                {
                    cacheDict[key] = item.Duration;
                }
            }

            foreach (var triple in itemsNeedingDuration.ToList())
            {
                if (cacheDict.TryGetValue(triple.FullPath, out TimeSpan cachedDur) && cachedDur > TimeSpan.Zero)
                {
                    triple.Ep.Duration = cachedDur;

                    string display = triple.Ep.Duration.Hours > 0
                        ? triple.Ep.Duration.ToString(@"h\:mm\:ss")
                        : triple.Ep.Duration.ToString(@"m\:ss");
                    triple.Item.SubItems[3].Text = display;

                    totalDuration += cachedDur;
                    if (!triple.Ep.IsWatched(AppConfig.CurrentUser))
                    {
                        remainingDuration += cachedDur;
                    }

                    itemsNeedingDuration.Remove(triple);
                }
            }

            UpdateWatchTimeSummary(totalDuration, remainingDuration);

            // 2. Fetch any remaining missing durations asynchronously in background
            if (itemsNeedingDuration.Count > 0)
            {
                await Task.Run(() =>
                {
                    bool updatedAny = false;

                    foreach (var (item, ep, _) in itemsNeedingDuration)
                    {
                        string fullPath = BuildFullPath(ep.FilePath);

                        TimeSpan dur = GetVideoDuration(fullPath);
                        if (dur > TimeSpan.Zero)
                        {
                            ep.Duration = dur;
                            updatedAny = true;

                            // Push ListView and summary updates back to UI thread safely
                            this.BeginInvoke((MethodInvoker)delegate
                            {
                                if (listEpisodes.Items.Contains(item))
                                {
                                    string display = ep.Duration.Hours > 0
                                        ? ep.Duration.ToString(@"h\:mm\:ss")
                                        : ep.Duration.ToString(@"m\:ss");
                                    item.SubItems[3].Text = display; // Index 3 = colDuration
                                }

                                TimeSpan newTotal = eps.Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);
                                TimeSpan newRemaining = eps.Where(x => !x.IsWatched(AppConfig.CurrentUser)).Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);
                                UpdateWatchTimeSummary(newTotal, newRemaining);
                            });
                        }
                    }

                    // 3. Merge updated durations into the master C-drive cache and save
                    if (updatedAny)
                    {
                        var masterCache = MediaCache.LoadLocal();
                        var masterDict = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);

                        foreach (var item in masterCache)
                        {
                            if (!string.IsNullOrEmpty(item.FilePath))
                            {
                                masterDict[item.FilePath] = item;
                            }
                        }

                        foreach (var ep in eps)
                        {
                            if (!string.IsNullOrEmpty(ep.FilePath))
                            {
                                masterDict[ep.FilePath] = ep;
                            }
                        }

                        MediaCache.SaveLocal(masterDict.Values.ToList());
                    }
                });
            }
        }



        private string GetWatchedDisplay(MediaItem ep, bool isPartial = false)
        {
            if (isPartial)
            {
                return "⏳ (ToFinish)";
            }

            var watchedUsers = ep.WatchedByUser?
                .Where(kv => kv.Value)
                .Select(kv => kv.Key)
                .ToList() ?? new List<string>();

            return watchedUsers.Count > 0 ? "✓ (" + string.Join(", ", watchedUsers) + ")" : "";
        }





        private static int? _cachedDurationIndex = null;

        // Helper 1: Reads video duration natively using Windows Shell metadata (Optimized with Caching)
        private TimeSpan GetVideoDuration(string fullPath)
        {
            try
            {
                if (!File.Exists(fullPath)) return TimeSpan.Zero;

                string folder = Path.GetDirectoryName(fullPath);
                string filename = Path.GetFileName(fullPath);

                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return TimeSpan.Zero;

                dynamic shell = Activator.CreateInstance(shellType);
                var shellFolder = shell.NameSpace(folder);
                var folderItem = shellFolder?.ParseName(filename);

                if (folderItem != null)
                {
                    string val = null;

                    // 1. Try standard Windows Shell property indices first
                    int[] commonIndices = new int[] { 27, 32, 19 };
                    foreach (int index in commonIndices)
                    {
                        try
                        {
                            string rawVal = shellFolder.GetDetailsOf(folderItem, index);
                            if (!string.IsNullOrWhiteSpace(rawVal) && rawVal.Contains(":"))
                            {
                                val = rawVal;
                                break;
                            }
                        }
                        catch { }
                    }

                    // 2. Try the cached index if standard indices missed
                    if (string.IsNullOrWhiteSpace(val) && _cachedDurationIndex.HasValue)
                    {
                        try
                        {
                            val = shellFolder.GetDetailsOf(folderItem, _cachedDurationIndex.Value);
                        }
                        catch { }
                    }

                    // 3. Fallback: Search column names once, then cache the result
                    if (string.IsNullOrWhiteSpace(val))
                    {
                        for (int i = 0; i < 350; i++)
                        {
                            try
                            {
                                string header = shellFolder.GetDetailsOf(null, i);
                                if (string.Equals(header, "Duration", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(header, "Length", StringComparison.OrdinalIgnoreCase))
                                {
                                    _cachedDurationIndex = i; // Cache for subsequent calls[cite: 1]
                                    val = shellFolder.GetDetailsOf(folderItem, i);
                                    break;
                                }
                            }
                            catch { }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        // Strip invisible Unicode formatting characters inserted by Windows
                        val = System.Text.RegularExpressions.Regex.Replace(val, @"[^\d:]", "").Trim();

                        var parts = val.Split(':');

                        // Parse MM:SS
                        if (parts.Length == 2 &&
                            int.TryParse(parts[0], out int mins) &&
                            int.TryParse(parts[1], out int secs))
                        {
                            return new TimeSpan(0, mins, secs);
                        }
                        // Parse HH:MM:SS
                        else if (parts.Length == 3 &&
                                 int.TryParse(parts[0], out int hrs) &&
                                 int.TryParse(parts[1], out int m) &&
                                 int.TryParse(parts[2], out int s))
                        {
                            return new TimeSpan(hrs, m, s);
                        }
                        else if (TimeSpan.TryParse(val, out TimeSpan ts))
                        {
                            return ts;
                        }
                    }
                }
            }
            catch { }

            return TimeSpan.Zero;
        }


        // Helper 2: Displays total unwatched time in the window title bar
        private void UpdateWatchTimeSummary(TimeSpan total, TimeSpan remaining)
        {
            string remainingText =
                $"{remaining.Days}d {remaining.Hours}h {remaining.Minutes:D2}m";

            string totalText =
                $"{total.Days}d {total.Hours}h {total.Minutes:D2}m";

            this.Text =
                $"Media Control - Time Remaining: {remainingText} (Total: {totalText})";
        }



        private async void btnRefresh_Click(object sender, EventArgs e)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;

            string originalText = btnRefresh.Text;

            // Active accent color (Cyan for Dark Mode, Dark Blue for Light Mode)
            bool isDarkMode = btnRefresh.BackColor.GetBrightness() < 0.5f;
            btnRefresh.ForeColor = isDarkMode ? Color.LightCyan : Color.DarkBlue;

            var sw = Stopwatch.StartNew();

            var progress = new Progress<string>(status =>
            {
                btnRefresh.Text = status;
            });

            try
            {
                // 1. Force save current in-memory state and progress before scanning disk
                await SaveAndMergeState();

                // 2. Now run the disk scan and merge safely
                await Task.Run(() => ScanDiskAndMerge(progress));

                btnRefresh.Text = "Building Tree...";
                BuildShowTree();

                sw.Stop();

                string durationStr = sw.Elapsed.TotalSeconds < 1
                    ? $"{sw.ElapsedMilliseconds}ms"
                    : $"{sw.Elapsed.TotalSeconds:F1}s";

                // Show a self-closing notification that automatically disappears after 5 seconds
                ShowAutoClosingBox(
                    this,
                    $"Scan completed in {durationStr}.\nTotal files found: {items.Count}",
                    "Refresh Complete",
                    5000, // 5 seconds
                    darkMode
                );
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(
                    this,
                    $"Refresh failed: {ex.Message}",
                    "Scan Error",
                    MessageBoxButtons.OK,
                    darkMode
                );
            }
            finally
            {
                sw.Stop();
                btnRefresh.Text = originalText;

                // Restore readable text color based on theme when finished
                isDarkMode = btnRefresh.BackColor.GetBrightness() < 0.5f;
                btnRefresh.ForeColor = isDarkMode ? Color.White : Color.Black;

                _isRefreshing = false;
            }
        }



        private async Task CheckForUpdatesAsync()
        {
            var settings = AppConfig.Load();

            if (settings.NextUpdateReminder.HasValue &&
                DateTime.Now < settings.NextUpdateReminder.Value)
            {
                return;
            }



            try
            {
                using var client = new HttpClient();

                client.DefaultRequestHeaders.UserAgent.ParseAdd("MediaStatus");

                string json = await client.GetStringAsync(
                    "https://api.github.com/repos/Jackhurley31/Media-Status/releases/latest");

                var release = JsonSerializer.Deserialize<GitHubRelease>(json);

                if (release == null || string.IsNullOrWhiteSpace(release.tag_name))
                    return;

                string currentVersion = $"v{Application.ProductVersion}";

                // Remove Git commit/hash suffix
                int plusIndex = currentVersion.IndexOf('+');

                if (plusIndex >= 0)
                {
                    currentVersion = currentVersion.Substring(0, plusIndex);
                }

                string currentVersionText = currentVersion.TrimStart('v', 'V');
                string latestVersionText = release.tag_name.TrimStart('v', 'V');

                if (Version.TryParse(currentVersionText, out var current) &&
                    Version.TryParse(latestVersionText, out var latest) &&
                    latest > current)

                {
                    string releaseNotes = string.IsNullOrWhiteSpace(release.body)
    ? "No release notes provided."
    : release.body;

                    // Remove installation instructions from display
                    int howToRunIndex = releaseNotes.IndexOf(
                        "How to run:",
                        StringComparison.OrdinalIgnoreCase);

                    if (howToRunIndex >= 0)
                    {
                        releaseNotes = releaseNotes.Substring(0, howToRunIndex).Trim();
                    }

                    // Prevent massive GitHub changelogs
                    if (releaseNotes.Length > 750)
                    {
                        releaseNotes = releaseNotes.Substring(0, 750) + "\n\n...";
                    }

                    var result = DarkMessageBox.Show(
                        this,
                        $"A new version is available!\n\n" +
                        $"Current Version: {currentVersion}\n" +
                        $"Latest Version: {release.tag_name}\n\n" +
                        $"Release Notes:\n" +
                        $"----------------------------------------\n" +
                        $"{releaseNotes}\n\n" +
                        $"Open GitHub release page?",
                        "Update Available",
                        MessageBoxButtons.YesNo,
                        darkMode
                    );

                    if (result == DialogResult.Yes)
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = release.html_url,
                            UseShellExecute = true
                        });
                    }
                    else
                    {
                        settings.NextUpdateReminder = DateTime.Now.AddDays(7);
                        AppConfig.Save(settings);
                    }
                }
            }
            catch
            {
                // Silent fail
            }
        }



        private void ShowAutoClosingBox(Form owner, string message, string title, int timeoutMillis, bool isDarkMode)
        {
            using (var box = new Form())
            {
                box.Text = title;
                box.StartPosition = FormStartPosition.CenterParent;
                box.FormBorderStyle = FormBorderStyle.FixedDialog;
                box.MaximizeBox = false;
                box.MinimizeBox = false;
                box.ClientSize = new Size(320, 140);

                box.BackColor = isDarkMode ? Color.FromArgb(35, 35, 35) : SystemColors.Control;
                box.ForeColor = isDarkMode ? Color.White : Color.Black;

                var lbl = new Label
                {
                    Text = message,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 10f, FontStyle.Regular)
                };

                var timer = new System.Windows.Forms.Timer { Interval = timeoutMillis };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    box.Close();
                };
                timer.Start();

                box.Controls.Add(lbl);
                box.ShowDialog(owner);
            }
        }





        private void AutoSaveCallback(object state)
        {
            bool shouldSave = false;

            lock (_dirtyLock)
            {
                if (_isDirty)
                {
                    shouldSave = true;
                    _isDirty = false; // Reset the flag so it doesn't repeatedly save if idle
                }
            }

            if (shouldSave)
            {
                // Invoke your existing save method safely in the background
                SaveAndMergeState();
            }
        }

        // Call this method whenever a user action changes data (e.g., favorite toggled, progress updated)
        public void MarkStateDirty()
        {
            lock (_dirtyLock)
            {
                _isDirty = true;
            }
        }






        // Merge that normalizes only for comparison and reuses existing items
        private void ScanDiskAndMerge(IProgress<string> progress = null)
        {
            progress?.Report("Loading Master State...");

            // 1. Load baseline items and disk master to ensure all historical data is present
            var masterItems = items != null ? items.ToList() : new List<MediaItem>();
            if (File.Exists(JsonPath))
            {
                var diskMaster = MediaCache.Load(JsonPath);
                if (diskMaster != null && diskMaster.Count > 0)
                {
                    var baselineDict = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);

                    // Put diskMaster first, then masterItems so in-memory changes take precedence
                    foreach (var item in diskMaster.Concat(masterItems))
                    {
                        if (!string.IsNullOrEmpty(item.FilePath))
                        {
                            string relKey = Path.GetRelativePath(RootFolder, BuildFullPath(item.FilePath));
                            baselineDict[relKey] = item;
                        }
                    }
                    masterItems = baselineDict.Values.ToList();
                }
            }

            foreach (var it in masterItems)
            {
                if (string.IsNullOrWhiteSpace(it.CachedSeriesName))
                    it.CacheParsed();
            }

            if (string.IsNullOrWhiteSpace(RootFolder) || !Directory.Exists(RootFolder))
                return;

            var videoExtSet = new HashSet<string>(VideoExtensions, StringComparer.OrdinalIgnoreCase);

            progress?.Report("Scanning Disk...");

            var foundFiles = Directory.EnumerateFiles(RootFolder, "*.*", SearchOption.AllDirectories)
                .Where(f => !f.Contains("\\Archive\\", StringComparison.OrdinalIgnoreCase) &&
                            videoExtSet.Contains(Path.GetExtension(f)))
                .ToList();

            int totalFiles = foundFiles.Count;
            int processed = 0;

            // Build lookup maps from the master baseline state
            var relativeDict = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
            var fileNameDict = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);

            foreach (var existing in masterItems)
            {
                if (string.IsNullOrEmpty(existing.FilePath)) continue;

                string relPath = Path.GetRelativePath(RootFolder, BuildFullPath(existing.FilePath));
                if (!relativeDict.ContainsKey(relPath))
                {
                    relativeDict[relPath] = existing;
                }

                string fileName = Path.GetFileName(existing.FilePath);
                if (!fileNameDict.ContainsKey(fileName))
                {
                    fileNameDict[fileName] = existing;
                }
            }

            // Track items successfully found on disk during this scan
            var activeFoundItems = new HashSet<MediaItem>();

            foreach (var file in foundFiles)
            {
                processed++;
                if (processed % 25 == 0 || processed == totalFiles)
                {
                    progress?.Report($"Scanning ({processed}/{totalFiles})...");
                }

                string relFile = Path.GetRelativePath(RootFolder, file);

                // Match by relative path inside tool folder
                if (relativeDict.TryGetValue(relFile, out var existingItem))
                {
                    existingItem.FilePath = file;
                    try { existingItem.CachedDateModified = File.GetLastWriteTime(file); } catch { }

                    existingItem.CacheParsed();

                    activeFoundItems.Add(existingItem);
                }
                // Fallback: Match by filename
                else if (fileNameDict.TryGetValue(Path.GetFileName(file), out var movedItem))
                {
                    movedItem.FilePath = file;
                    try { movedItem.CachedDateModified = File.GetLastWriteTime(file); } catch { }

                    movedItem.CacheParsed();

                    activeFoundItems.Add(movedItem);
                    fileNameDict.Remove(Path.GetFileName(file));
                }
                // Truly brand new file
                else
                {
                    var mi = new MediaItem
                    {
                        FilePath = file,
                        WatchedByUser = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase),
                        FavouriteByUser = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
                    };

                    try { mi.CachedDateModified = File.GetLastWriteTime(file); } catch { }

                    mi.CacheParsed();
                    activeFoundItems.Add(mi);
                }
            }

            // HELPER: Check if a media item carries valuable user data (watched, favorite, or progress)
            bool HasUserData(MediaItem item)
            {
                if (item == null) return false;
                bool watched = item.WatchedByUser != null && item.WatchedByUser.Values.Any(v => v);
                bool fav = item.FavouriteByUser != null && item.FavouriteByUser.Values.Any(v => v);
                bool pos = item.SavedPositionByUser != null && item.SavedPositionByUser.Values.Any(p => p > 0);
                return watched || fav || pos;
            }

            // SAFETY RULE: Always retain any historical master item that contains user data, 
            // even if the file wasn't picked up during this particular disk scan.
            foreach (var masterItem in masterItems)
            {
                if (!activeFoundItems.Contains(masterItem) && HasUserData(masterItem))
                {
                    activeFoundItems.Add(masterItem);
                }
            }

            progress?.Report("Saving State...");
            items = activeFoundItems.ToList();

            // Save back to master NAS file and local cache safely
            MediaCache.Save(JsonPath, items);
            MediaCache.SaveLocal(items);
        }

        private async void TreeArchive_Click(object sender, EventArgs e)
        {
            var node = treeShows.SelectedNode;
            if (node == null) return;

            List<MediaItem> itemsToProcess = GetItemsFromNode(node);
            if (itemsToProcess.Count == 0) return;

            bool isSeriesNode = (node.Tag == null);

            // Use the central helper to get the exact file path safely
            string firstPath = BuildFullPath(itemsToProcess.First().FilePath);

            if (!File.Exists(firstPath))
            {
                MessageBox.Show($"File not found at resolved path:\n{firstPath}", "Path Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string seasonDir = Path.GetDirectoryName(firstPath);
            string targetFolderToMove = isSeriesNode ? Path.GetDirectoryName(seasonDir) : seasonDir;

            var confirm = MessageBox.Show(
                $"Are you sure you want to archive this entire {(isSeriesNode ? "show" : "season")} folder?",
                "Confirm Archive",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );

            if (confirm != DialogResult.Yes) return;

            treeShows.Enabled = true;
            RefreshAll();

            try
            {
                await Task.Run(() =>
                {
                    string archiveRoot = Path.Combine(RootFolder, "Archive");
                    Directory.CreateDirectory(archiveRoot);

                    if (!string.IsNullOrEmpty(targetFolderToMove) && Directory.Exists(targetFolderToMove))
                    {
                        string folderName = Path.GetFileName(targetFolderToMove);
                        string destDir = "";

                        if (isSeriesNode)
                        {
                            destDir = Path.Combine(archiveRoot, folderName);
                        }
                        else
                        {
                            string seriesName = node.Parent?.Text.Replace("★ ", "").Trim() ?? "Unknown";
                            string destSeriesDir = Path.Combine(archiveRoot, seriesName);
                            Directory.CreateDirectory(destSeriesDir);
                            destDir = Path.Combine(destSeriesDir, folderName);
                        }

                        if (Directory.Exists(destDir))
                        {
                            Directory.Delete(destDir, true);
                        }

                        Directory.Move(targetFolderToMove, destDir);
                    }

                    foreach (var ep in itemsToProcess)
                    {
                        items.Remove(ep);
                    }

                    SaveAndMergeState(); ;
                });

                RefreshAll();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Archive failed: {ex.Message}", "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                treeShows.Enabled = true;
            }
        }

        private void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string destFile = Path.Combine(destinationDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }

            foreach (var subDir in Directory.GetDirectories(sourceDir))
            {
                string destSubDir = Path.Combine(destinationDir, Path.GetFileName(subDir));
                CopyDirectory(subDir, destSubDir);
            }
        }




        private void GroupBox_Paint(object sender, PaintEventArgs e)
        {
            if (sender is not GroupBox box) return;

            // Determine target colors
            Color textColor = darkMode ? Color.White : Color.Black;
            Color borderColor = darkMode ? Color.FromArgb(70, 70, 70) : SystemColors.ControlDark;

            // Measure text bounds
            Size textSize = TextRenderer.MeasureText(box.Text, box.Font);
            Rectangle borderRect = box.ClientRectangle;
            borderRect.Y += textSize.Height / 2;
            borderRect.Height -= textSize.Height / 2;

            // Draw custom border ignoring default black OS line
            e.Graphics.Clear(box.BackColor);
            using (Pen pen = new Pen(borderColor))
            {
                e.Graphics.DrawRectangle(pen, borderRect.X, borderRect.Y, borderRect.Width - 1, borderRect.Height - 1);
            }

            // Draw custom text label with readable foreground color
            Rectangle textRect = new Rectangle(box.Padding.Left, 0, textSize.Width, textSize.Height);
            e.Graphics.FillRectangle(new SolidBrush(box.BackColor), textRect);
            TextRenderer.DrawText(e.Graphics, box.Text, box.Font, textRect, textColor, TextFormatFlags.Left);
        }


        public sealed class DarkMenuColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Color.FromArgb(32, 34, 37);
            public override Color ImageMarginGradientBegin => Color.FromArgb(32, 34, 37);
            public override Color ImageMarginGradientMiddle => Color.FromArgb(32, 34, 37);
            public override Color ImageMarginGradientEnd => Color.FromArgb(32, 34, 37);
            public override Color MenuBorder => Color.FromArgb(64, 68, 75);
            public override Color MenuItemBorder => Color.FromArgb(79, 84, 92);
            public override Color MenuItemSelected => Color.FromArgb(54, 57, 63);
            public override Color MenuItemSelectedGradientBegin => Color.FromArgb(54, 57, 63);
            public override Color MenuItemSelectedGradientEnd => Color.FromArgb(54, 57, 63);
            public override Color MenuItemPressedGradientBegin => Color.FromArgb(44, 47, 51);
            public override Color MenuItemPressedGradientEnd => Color.FromArgb(44, 47, 51);
            public override Color SeparatorDark => Color.FromArgb(64, 68, 75);
            public override Color SeparatorLight => Color.FromArgb(64, 68, 75);
        }

        public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkMenuColorTable()) { }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled
                    ? Color.FromArgb(235, 237, 240)
                    : Color.FromArgb(130, 136, 145);
                base.OnRenderItemText(e);
            }
        }

        private void ApplyDarkMode(bool enabled)
        {
            Color back = enabled ? Color.FromArgb(30, 30, 30) : SystemColors.Control;
            Color text = enabled ? Color.White : Color.Black;

            this.BackColor = back;

            // Apply native dark mode to the main form title bar (Windows 10/11)
            if (Environment.OSVersion.Platform == PlatformID.Win32NT && Environment.OSVersion.Version.Major >= 10)
            {
                int darkModeEnabled = enabled ? 1 : 0;
                if (DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkModeEnabled, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref darkModeEnabled, sizeof(int));
                }
            }

            // Apply theme recursively across top-level controls and nested controls (like GroupBoxes)
            ApplyControlTheme(this.Controls, back, text, enabled);

            // Keep explicit overrides for key controls
            if (listEpisodes != null)
            {
                listEpisodes.BackColor = enabled ? Color.FromArgb(45, 45, 45) : Color.White;
                listEpisodes.ForeColor = text;
            }

            if (treeShows != null)
            {
                treeShows.BackColor = enabled ? Color.FromArgb(45, 45, 45) : Color.White;
                treeShows.ForeColor = text;
            }

            ApplyContextMenuTheme(
                enabled,
                treeShows?.ContextMenuStrip,
                listEpisodes?.ContextMenuStrip
            );

            ApplyButtonStyle(BtnCheckTVMAZE, Color.FromArgb(60, 64, 67), Color.DeepSkyBlue); // DeepSkyBlue (Blends nicely with dark forms)
            ApplyButtonStyle(BtnCheckIMDb, Color.FromArgb(60, 64, 67), Color.Gold); // Gold (Blends nicely with dark forms)

            ApplyTextBoxStyle(txtSearch, Color.FromArgb(60, 64, 67), Color.White, 32);

            ApplyButtonStyle(OpenFileLocation, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnCollapseAll, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnRewatch, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnRandomPick, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnoptions, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(BtnFavourite, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnRefresh, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnOrganiz, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(BtnAutoRename, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)
            ApplyButtonStyle(btnAbout, Color.FromArgb(60, 64, 67), Color.White); // Dark Charcoal (Blends nicely with dark forms)

            ApplyButtonStyle(btnArchive, Color.FromArgb(60, 64, 67), Color.White);
            ApplyButtonStyle(btnDelete, Color.FromArgb(60, 64, 67), Color.White); // Delete: Vibrant Coral Red (High-visibility destructive action)
            ApplyButtonStyle(btnMarkWatched, Color.FromArgb(225, 212, 187), Color.FromArgb(30, 30, 30));
            ApplyButtonStyle(btnResume, Color.FromArgb(0, 122, 204), Color.White);   // Accent Blue (Continue/Resume)
            ApplyButtonStyle(btnPlay, Color.FromArgb(20, 50, 25), Color.White);    // Action Green (Start Playback)
            ApplyButtonStyle(btnStop, Color.FromArgb(40, 25, 25), Color.White);    // Alert Red (Stop Playback)
        }

        private void ApplyContextMenuTheme(bool enabled, params ContextMenuStrip[] menus)
        {
            Color menuBack = enabled ? Color.FromArgb(40, 40, 40) : SystemColors.Control;
            Color menuFore = enabled ? Color.White : Color.Black;
            ToolStripRenderer renderer = enabled
                ? new DarkMenuRenderer()
                : new ToolStripProfessionalRenderer();

            foreach (var menu in menus)
            {
                if (menu == null) continue;

                menu.Renderer = renderer;
                menu.BackColor = menuBack;
                menu.ForeColor = menuFore;

                ApplyToolStripItemTheme(menu.Items, menuBack, menuFore, renderer);
            }
        }

        private void ApplyToolStripItemTheme(
            ToolStripItemCollection items,
            Color backColor,
            Color foreColor,
            ToolStripRenderer renderer)
        {
            foreach (ToolStripItem item in items)
            {
                item.BackColor = backColor;
                item.ForeColor = foreColor;

                if (item is ToolStripDropDownItem dropDown)
                {
                    if (dropDown.DropDown != null)
                    {
                        dropDown.DropDown.Renderer = renderer;
                        dropDown.DropDown.BackColor = backColor;
                        dropDown.DropDown.ForeColor = foreColor;
                    }

                    if (dropDown.HasDropDownItems)
                    {
                        ApplyToolStripItemTheme(dropDown.DropDownItems, backColor, foreColor, renderer);
                    }
                }
            }
        }

        private void ApplyControlTheme(Control.ControlCollection controls, Color back, Color text, bool enabled)
        {
            foreach (Control c in controls)
            {
                if (c is GroupBox gb)
                {
                    // Set GroupBox text color and transparent background to avoid double-click/rendering glitches
                    gb.ForeColor = text;
                    gb.BackColor = Color.Transparent;

                    // Recursively process controls inside the GroupBox
                    if (gb.HasChildren)
                    {
                        ApplyControlTheme(gb.Controls, back, text, enabled);
                    }
                }
                else if (c is TextBox || c is ListBox || c is ComboBox)
                {
                    c.BackColor = enabled ? Color.FromArgb(45, 45, 45) : Color.White;
                    c.ForeColor = text;
                }
                else
                {
                    c.BackColor = back;
                    c.ForeColor = text;

                    // Recurse down into any other container controls (Panels, UserControls, etc.)
                    if (c.HasChildren)
                    {
                        ApplyControlTheme(c.Controls, back, text, enabled);
                    }
                }
            }
        }


        private void UpdateButtonStates()
        {
            bool hasValidSelection = HasValidSelectionForExplorer();

            // Hide or show the standalone button directly
            OpenFileLocation.Visible = hasValidSelection;

            // Optional: If you prefer disabling it rather than hiding it completely:
            // btnOpenFileLocation.Enabled = hasValidSelection;
        }

        private void OpenFileLocation_Click(object sender, EventArgs e)
        {
            // Handle ListView selection
            if (listEpisodes.SelectedItems.Count > 0)
            {
                foreach (ListViewItem li in listEpisodes.SelectedItems)
                {
                    if (li.Tag is MediaItem ep)
                    {
                        string full = BuildFullPath(ep.FilePath);
                        if (File.Exists(full))
                        {
                            Process.Start("explorer.exe", $"/select,\"{full}\"");
                        }
                    }
                }
                return;
            }

            // Handle TreeView selection
            var node = treeShows.SelectedNode;
            if (node == null) return;

            if (node.Tag is List<MediaItem> seasonItems)
            {
                var firstEp = seasonItems.FirstOrDefault();
                if (firstEp != null)
                {
                    string folder = Path.GetDirectoryName(BuildFullPath(firstEp.FilePath));
                    if (Directory.Exists(folder)) Process.Start("explorer.exe", $"\"{folder}\"");
                }
            }
            else if (node.Tag is MediaItem episode)
            {
                string full = BuildFullPath(episode.FilePath);
                if (File.Exists(full)) Process.Start("explorer.exe", $"/select,\"{full}\"");
            }
            else if (node.Tag == null)
            {
                string seriesName = node.Text.Replace("★ ", "").Trim();
                var seriesEp = items.FirstOrDefault(i => string.Equals(i.CachedSeriesName, seriesName, StringComparison.OrdinalIgnoreCase));
                if (seriesEp != null)
                {
                    string folder = Path.GetDirectoryName(BuildFullPath(seriesEp.FilePath));
                    if (Directory.Exists(folder)) Process.Start("explorer.exe", $"\"{folder}\"");
                }
            }
        }

        // Wire this handler to treeShows.ContextMenuStrip.Opening or ContextMenuStrip.Opening
        private void ContextMenu_Opening(object sender, CancelEventArgs e)
        {
            ApplyContextMenuTheme(
                darkMode,
                treeShows?.ContextMenuStrip,
                listEpisodes?.ContextMenuStrip
            );

            bool hasValidSelection = HasValidSelectionForExplorer();

            var openMenuItem = treeShows.ContextMenuStrip?.Items
                .OfType<ToolStripMenuItem>()
                .FirstOrDefault(i => i.Text.Contains("Open File Location"));

            if (openMenuItem != null)
            {
                openMenuItem.Visible = hasValidSelection;
            }

            // Only offer TVMaze matching for actual shows.
            var matchMenuItem = treeShows.ContextMenuStrip?.Items
                .OfType<ToolStripMenuItem>()
                .FirstOrDefault(i => i.Text == "Change TVMaze Series Match...");

            if (matchMenuItem != null)
            {
                TreeNode node = treeShows.SelectedNode;

                bool isTvShow = false;

                if (node != null)
                {
                    TreeNode root = node;

                    while (root.Parent != null)
                        root = root.Parent;

                    // Allow TV shows in any library section.
                    var showItems = GetItemsFromNode(node);

                    if (showItems.Count > 0)
                    {
                        isTvShow = showItems.All(item => !IsFilmItem(item));
                    }
                }

                matchMenuItem.Visible = isTvShow;
            }
        }



        private async void ChangeTvMazeMatch_Click(object sender, EventArgs e)
        {
            TreeNode selectedNode = treeShows.SelectedNode;

            if (selectedNode == null)
                return;

            try
            {
                // Accept TV shows from Shows, Continue,
                // Recently Added and Watched.

                var selectedItems = GetItemsFromNode(selectedNode);

                if (selectedItems.Count == 0 ||
                    selectedItems.Any(item => IsFilmItem(item)))
                {
                    return;
                }

                // Get a media item belonging to the selected show.
                var showItems = GetItemsFromNode(selectedNode);

                if (showItems.Count == 0 && selectedNode.Parent != null)
                {
                    showItems = GetItemsFromNode(selectedNode.Parent);
                }

                MediaItem mediaItem = showItems.FirstOrDefault();

                if (mediaItem == null ||
                    string.IsNullOrWhiteSpace(mediaItem.FilePath))
                {
                    return;
                }

                string showName = mediaItem.CachedSeriesName;

                if (string.IsNullOrWhiteSpace(showName))
                {
                    DarkMessageBox.Show(
                        this,
                        "Could not identify the selected TV show.",
                        "TVMaze Match",
                        MessageBoxButtons.OK,
                        darkMode);

                    return;
                }

                string fullPath = BuildFullPath(mediaItem.FilePath);

                int? previousId = TvMazeMatchManager.GetSavedId(
                    RootFolder,
                    fullPath);

                // Force the selection dialog to appear again.
                int? selectedId = await TvMazeMatchManager.ResolveAsync(
                    this,
                    RootFolder,
                    fullPath,
                    showName,
                    darkMode,
                    forceSelection: true);

                if (!selectedId.HasValue)
                    return;

                if (previousId == selectedId)
                    return;

                DarkMessageBox.Show(
                    this,
                    $"TVMaze series match updated successfully.\n\n" +
                    $"Show: {showName}\n" +
                    $"TVMaze ID: {selectedId.Value}\n\n" +
                    "The new selection will be used for future online lookups.",
                    "TVMaze Match Updated",
                    MessageBoxButtons.OK,
                    darkMode);
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(
                    this,
                    $"Could not update TVMaze match:\n\n{ex.Message}",
                    "TVMaze Error",
                    MessageBoxButtons.OK,
                    darkMode);
            }
        }






        private bool HasValidSelectionForExplorer()
        {
            // 1. Check ListView Selection (Validate via memory string instead of SMB disk I/O)
            if (listEpisodes.SelectedItems.Count > 0)
            {
                return listEpisodes.SelectedItems
                    .Cast<ListViewItem>()
                    .Any(li => li.Tag is MediaItem ep && !string.IsNullOrEmpty(ep.FilePath));
            }

            // 2. Check TreeView Selection
            var node = treeShows.SelectedNode;
            if (node == null) return false;

            if (node.Tag is List<MediaItem> seasonItems)
            {
                return seasonItems.Count > 0;
            }

            if (node.Tag is MediaItem episode)
            {
                return !string.IsNullOrEmpty(episode.FilePath);
            }

            if (node.Tag == null)
            {
                string seriesName = node.Text.Replace("★ ", "").Trim();
                return items.Any(i => string.Equals(i.CachedSeriesName, seriesName, StringComparison.OrdinalIgnoreCase));
            }

            return false;
        }


        // Helper method to collect items whether a Season or Show node is selected
        private List<MediaItem> GetItemsFromNode(TreeNode node)
        {
            if (node == null) return new List<MediaItem>();

            // Case 1: Season Node (Tag contains the list of episodes)
            if (node.Tag is List<MediaItem> seasonItems)
            {
                return seasonItems;
            }

            // Case 2: Show/Series Node (Tag is null, extract name from text)
            if (node.Tag == null)
            {
                string seriesName = node.Text.Replace("★ ", "").Trim();
                return items.Where(i => string.Equals(i.CachedSeriesName, seriesName, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            return new List<MediaItem>();
        }



        private void NormalizeSeriesNames()
        {
            var knownSeries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.CachedSeriesName))
                    item.CacheParsed();

                // Pass current show name into StringMatcher to check for typos against known shows
                string matchedName = MediaControlApp.Helpers.StringMatcher.MatchOrCreateSeriesName(item.CachedSeriesName, knownSeries);

                item.OverrideSeriesName(matchedName);
                knownSeries.Add(matchedName);
            }
        }



        private void txtSearch_TextChanged(object sender, EventArgs e)
        {
            BuildShowTree(txtSearch.Text);

            // Automatically collapse all tree nodes when search is cleared
            if (string.IsNullOrWhiteSpace(txtSearch.Text))
            {
                treeShows.CollapseAll();
            }
        }

        private void btnCollapseAll_Click(object sender, EventArgs e)
        {
            treeShows.CollapseAll();
        }




        private TreeNode FindNodeByTextRecursive(
    TreeNodeCollection nodes,
    string targetText)
        {
            foreach (TreeNode node in nodes)
            {
                string cleanText =
                    node.Text.Replace("★ ", "").Trim();

                if (cleanText.Equals(
                    targetText,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return node;
                }

                TreeNode found =
                    FindNodeByTextRecursive(
                        node.Nodes,
                        targetText);

                if (found != null)
                    return found;
            }

            return null;
        }









        private async void BtnFavourite_Click(object sender, EventArgs e)
        {
            if (_isFavouriting) return;

            List<MediaItem> itemsToToggle = new();
            bool isEpisodeSelection = false;

            // 1. Cache the selected node's text AND its full path so we don't jump to Recently Added
            TreeNode previousNode = treeShows.SelectedNode;
            string previouslySelectedNodeText = previousNode?.Text.Replace("★ ", "").Trim();
            List<string> previousPath = GetCleanNodePath(previousNode);
            bool wasInRecentlyAdded = previousPath.Count > 0 &&
                previousPath[0].IndexOf("Recently Added", StringComparison.OrdinalIgnoreCase) >= 0;

            bool isFromTreeContextMenu = sender is ToolStripMenuItem menuItem && menuItem.Owner == treeShows.ContextMenuStrip;

            if (!isFromTreeContextMenu && listEpisodes.SelectedItems.Count > 0)
            {
                isEpisodeSelection = true;
                foreach (ListViewItem li in listEpisodes.SelectedItems)
                {
                    if (li.Tag is MediaItem ep) itemsToToggle.Add(ep);
                }
            }
            else if (treeShows.SelectedNode != null)
            {
                itemsToToggle = GetItemsFromNode(treeShows.SelectedNode);
            }

            if (itemsToToggle.Count == 0) return;

            _isFavouriting = true;

            string originalText = BtnFavourite.Text;
            bool isDarkMode = BtnFavourite.BackColor.GetBrightness() < 0.5f;

            this.Cursor = Cursors.WaitCursor;
            BtnFavourite.Text = "Updating...";
            BtnFavourite.ForeColor = isDarkMode ? Color.LightCyan : Color.DarkBlue;

            try
            {
                foreach (var ep in itemsToToggle)
                {
                    ep.FavouriteByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                }

                bool anyAreFavs = itemsToToggle.Any(i =>
                    i.FavouriteByUser.TryGetValue(AppConfig.CurrentUser, out bool isFav) && isFav);

                bool newFavState = !anyAreFavs;

                foreach (var ep in itemsToToggle)
                {
                    ep.FavouriteByUser[AppConfig.CurrentUser] = newFavState;
                }

                // 2. INSTANT LOCAL SAVE & AWAITED NAS MERGE
                MediaCache.SaveLocal(items);
                await Task.Run(() => SaveAndMergeState());

                // 3. Rebuild the tree UI
                BuildShowTree();

                // 4. Restore by matching the node path first, avoiding Recently Added unless already there
                TreeNode restoredNode = null;

                if (previousPath.Count > 0)
                {
                    restoredNode = FindNodeByCleanPath(treeShows.Nodes, previousPath);
                }

                if (restoredNode == null && !string.IsNullOrEmpty(previouslySelectedNodeText))
                {
                    restoredNode = FindNodeByTextExcludingRecentlyAdded(
                        treeShows.Nodes,
                        previouslySelectedNodeText,
                        allowRecentlyAdded: wasInRecentlyAdded);
                }

                if (restoredNode != null)
                {
                    treeShows.SelectedNode = restoredNode;
                    restoredNode.EnsureVisible();
                }

                if (treeShows.SelectedNode?.Tag is List<MediaItem> activeSeasonItems)
                {
                    currentEpisodes = activeSeasonItems;
                    LoadEpisodes(currentEpisodes);
                }
                else if (isEpisodeSelection)
                {
                    LoadEpisodes(currentEpisodes);
                }

                if (isEpisodeSelection)
                {
                    foreach (ListViewItem li in listEpisodes.Items)
                    {
                        if (li.Tag is MediaItem ep && itemsToToggle.Contains(ep))
                        {
                            li.Selected = true;
                            li.Focused = true;
                        }
                    }
                }
            }
            finally
            {
                this.Cursor = Cursors.Default;
                BtnFavourite.Text = originalText;
                isDarkMode = BtnFavourite.BackColor.GetBrightness() < 0.5f;
                BtnFavourite.ForeColor = isDarkMode ? Color.White : Color.Black;
                _isFavouriting = false;
            }
        }

        private static List<string> GetCleanNodePath(TreeNode node)
        {
            List<string> path = new();
            while (node != null)
            {
                path.Add(node.Text.Replace("★ ", "").Trim());
                node = node.Parent;
            }
            path.Reverse();
            return path;
        }

        private static TreeNode FindNodeByCleanPath(TreeNodeCollection nodes, List<string> path, int depth = 0)
        {
            if (nodes == null || depth >= path.Count) return null;

            foreach (TreeNode node in nodes)
            {
                string cleanText = node.Text.Replace("★ ", "").Trim();
                if (string.Equals(cleanText, path[depth], StringComparison.OrdinalIgnoreCase))
                {
                    if (depth == path.Count - 1)
                        return node;

                    TreeNode match = FindNodeByCleanPath(node.Nodes, path, depth + 1);
                    if (match != null)
                        return match;
                }
            }

            return null;
        }

        private static TreeNode FindNodeByTextExcludingRecentlyAdded(
            TreeNodeCollection nodes,
            string targetText,
            bool allowRecentlyAdded)
        {
            if (nodes == null) return null;

            foreach (TreeNode node in nodes)
            {
                string cleanText = node.Text.Replace("★ ", "").Trim();
                if (!allowRecentlyAdded &&
                    cleanText.IndexOf("Recently Added", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (string.Equals(cleanText, targetText, StringComparison.OrdinalIgnoreCase))
                    return node;

                TreeNode match = FindNodeByTextExcludingRecentlyAdded(node.Nodes, targetText, allowRecentlyAdded);
                if (match != null)
                    return match;
            }

            return null;
        }






        private async void btnDelete_Click(object sender, EventArgs e)
        {
            List<MediaItem> itemsToProcess = new();

            if (listEpisodes.SelectedItems.Count > 0)
            {
                foreach (ListViewItem li in listEpisodes.SelectedItems)
                {
                    if (li.Tag is MediaItem ep) itemsToProcess.Add(ep);
                }
            }
            else
            {
                var node = treeShows.SelectedNode;
                if (node == null) return;
                itemsToProcess = GetItemsFromNode(node);
            }

            if (itemsToProcess.Count == 0) return;

            var confirm = DarkMessageBox.Show(
                this,
                $"Are you sure you want to PERMANENTLY delete {itemsToProcess.Count} media file(s)?\n\nEmpty parent folders will also be cleaned up safely.",
                "Confirm Delete",
                MessageBoxButtons.YesNo,
                darkMode
            );

            if (confirm != DialogResult.Yes) return;

            foreach (var ep in itemsToProcess) items.Remove(ep);

            listEpisodes.Items.Clear();
            picPoster.Image = null;

            this.Cursor = Cursors.WaitCursor;

            try
            {
                await Task.Run(() =>
                {
                    var affectedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var ep in itemsToProcess)
                    {
                        string fullPath = BuildFullPath(ep.FilePath);
                        if (File.Exists(fullPath))
                        {
                            string dir = Path.GetDirectoryName(fullPath);
                            if (!string.IsNullOrEmpty(dir))
                            {
                                affectedDirectories.Add(dir);
                            }

                            File.Delete(fullPath);
                        }
                    }

                    foreach (var dir in affectedDirectories)
                    {
                        CleanupEmptyDirectoriesUpwards(dir, RootFolder);
                    }

                    SaveAndMergeState();
                });

                // Trigger the full refresh button workflow
                btnRefresh_Click(sender, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(this, $"Delete failed: {ex.Message}", "Error", MessageBoxButtons.OK, darkMode);
                btnRefresh_Click(sender, EventArgs.Empty);
            }
            finally
            {
                this.Cursor = Cursors.Default;
            }
        }

        // Safe helper method to recursively delete empty parent folders without deleting loose root files or crossing boundaries
        private void CleanupEmptyDirectoriesUpwards(string targetDir, string rootBoundary)
        {
            try
            {
                // Ensure we never delete the root folder itself or folders outside of it
                while (!string.IsNullOrEmpty(targetDir) &&
                       !string.Equals(targetDir, rootBoundary, StringComparison.OrdinalIgnoreCase) &&
                       Directory.Exists(targetDir))
                {
                    // Only delete the directory if it is completely empty (no files and no subdirectories)
                    if (!Directory.EnumerateFileSystemEntries(targetDir).Any())
                    {
                        Directory.Delete(targetDir, false);
                        targetDir = Path.GetDirectoryName(targetDir); // Move up to parent folder
                    }
                    else
                    {
                        break; // Stop if the folder still contains other files or sibling seasons
                    }
                }
            }
            catch
            {
                // Fail silently so file deletion isn't interrupted by locked handles or permission hitches
            }
        }

        private async void btnArchive_Click(object sender, EventArgs e)
        {
            List<MediaItem> itemsToProcess = new();

            if (listEpisodes.SelectedItems.Count > 0)
            {
                foreach (ListViewItem li in listEpisodes.SelectedItems)
                {
                    if (li.Tag is MediaItem ep) itemsToProcess.Add(ep);
                }
            }
            else
            {
                var node = treeShows.SelectedNode;
                if (node == null) return;
                itemsToProcess = GetItemsFromNode(node);
            }

            if (itemsToProcess.Count == 0) return;

            var confirm = DarkMessageBox.Show(
                this,
                $"Are you sure you want to archive {itemsToProcess.Count} selected item(s)?\n\nEmpty parent folders will also be cleaned up safely.",
                "Confirm Archive",
                MessageBoxButtons.YesNo,
                darkMode
            );

            if (confirm != DialogResult.Yes) return;

            foreach (var ep in itemsToProcess) items.Remove(ep);

            listEpisodes.Items.Clear();
            picPoster.Image = null;

            this.Cursor = Cursors.WaitCursor;

            try
            {
                await Task.Run(() =>
                {
                    string archiveRoot = Path.Combine(RootFolder, "Archive");
                    Directory.CreateDirectory(archiveRoot);

                    var affectedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var ep in itemsToProcess)
                    {
                        string fullPath = BuildFullPath(ep.FilePath);
                        if (File.Exists(fullPath))
                        {
                            string dir = Path.GetDirectoryName(fullPath);
                            if (!string.IsNullOrEmpty(dir))
                            {
                                affectedDirectories.Add(dir);
                            }

                            string relPath = Path.GetRelativePath(RootFolder, fullPath);
                            string destPath = Path.Combine(archiveRoot, relPath);
                            Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                            File.Move(fullPath, destPath, true);
                        }
                    }

                    foreach (var dir in affectedDirectories)
                    {
                        CleanupEmptyDirectoriesUpwards(dir, RootFolder);
                    }

                    SaveAndMergeState();
                });

                // Trigger the full refresh button workflow
                btnRefresh_Click(sender, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(this, $"Archive failed: {ex.Message}", "Error", MessageBoxButtons.OK, darkMode);
                btnRefresh_Click(sender, EventArgs.Empty);
            }
            finally
            {
                this.Cursor = Cursors.Default;
            }
        }


        private async void btnMarkWatched_Click(object sender, EventArgs e)
        {
            if (_isPlaying)
            {
                DarkMessageBox.Show(
                    this,
                    "Cannot modify watch status while media is currently playing. Please stop playback first.",
                    "Action Blocked",
                    MessageBoxButtons.OK,
                    darkMode
                );
                return;
            }

            if (listEpisodes.SelectedItems.Count == 0)
                return;

            string currentUser = AppConfig.CurrentUser;
            if (string.IsNullOrWhiteSpace(currentUser)) currentUser = "Default";

            foreach (ListViewItem li in listEpisodes.SelectedItems)
            {
                if (li.Tag is MediaItem ep)
                {
                    // Ensure dictionary is initialized
                    ep.WatchedByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

                    // Check current watched status
                    bool currentlyWatched = ep.IsWatched(currentUser);

                    // Explicitly toggle the watched state (true -> false, or false -> true)
                    ep.WatchedByUser[currentUser] = !currentlyWatched;

                    // Reset saved playback progress to 0 when toggling watched state
                    ep.SetSavedPosition(currentUser, 0);

                    // Also update the master items list reference directly
                    var masterItem = items.FirstOrDefault(i => string.Equals(i.FilePath, ep.FilePath, StringComparison.OrdinalIgnoreCase));
                    if (masterItem != null)
                    {
                        masterItem.WatchedByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        masterItem.WatchedByUser[currentUser] = !currentlyWatched;
                        masterItem.SetSavedPosition(currentUser, 0);
                    }

                    // Update UI list view row immediately
                    bool isPartial = ep.GetSavedPosition(currentUser) > 0 && !ep.IsWatched(currentUser);
                    li.SubItems[4].Text = GetWatchedDisplay(ep, isPartial);
                }
            }

            // Force an immediate synchronous write to bypass background merge delays
            await Task.Run(() =>
            {
                lock (_saveLock)
                {
                    try
                    {
                        MediaCache.Save(JsonPath, items);
                        MediaCache.SaveLocal(items);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to save mark state: {ex.Message}");
                    }
                }
            });

            // Instantly refresh tree structure and Resume button state
            BuildShowTree();
        }




        private void UpdatePlayButtonText(MediaItem selectedItem)
        {
            // 1. Check if item is null
            if (selectedItem == null)
            {
                btnPlay.Text = "Play";
                return;
            }

            // 2. Check if watched by current user or flagged FullyWatched
            bool isWatched = selectedItem.FullyWatched ||
                            (selectedItem.WatchedByUser != null &&
                             selectedItem.WatchedByUser.TryGetValue(AppConfig.CurrentUser, out bool watched) &&
                             watched);

            // 3. Check if there is actual saved playback progress
            bool hasSavedProgress = selectedItem.GetSavedPosition(AppConfig.CurrentUser) > 0;

            // 4. Set Continue only if watched or partially played
            btnPlay.Text = (isWatched || hasSavedProgress) ? "Continue" : "Play";
        }




        private async void btnPlay_Click(object sender, EventArgs e)
        {
            if (_isPlaying || listEpisodes.SelectedItems.Count == 0)
                return;

            _isPlaying = true;

            // Get selected items ordered by their position in the list
            var selectedListItems = listEpisodes.SelectedItems
                .Cast<ListViewItem>()
                .OrderBy(x => x.Index)
                .ToList();

            List<MediaItem> playbackQueue = new();

            // Check if a single selected item is a film
            var firstSelectedMedia = selectedListItems.FirstOrDefault()?.Tag as MediaItem;
            bool isSingleFilm = selectedListItems.Count == 1 && firstSelectedMedia != null && IsFilmItem(firstSelectedMedia);

            if (selectedListItems.Count == 1 && !isSingleFilm)
            {
                // Ask user if they want to auto-play remaining episodes in the list
                DialogResult autoPlayResult = DarkMessageBox.Show(
                    this,
                    "Would you like to auto-play subsequent episodes in this list?",
                    "Auto Play",
                    MessageBoxButtons.YesNo,
                    darkMode // Passes true for dark, false for light
                );

                // If the user closed the window with X, stop playback execution
                if (autoPlayResult == DialogResult.Cancel)
                {
                    _isPlaying = false;
                    return;
                }

                if (autoPlayResult == DialogResult.Yes)
                {
                    // Auto-play enabled: Start from selected item and chain remaining items
                    int startIndex = selectedListItems[0].Index;
                    playbackQueue = listEpisodes.Items
                        .Cast<ListViewItem>()
                        .Skip(startIndex)
                        .Select(li => li.Tag as MediaItem)
                        .Where(m => m != null)
                        .ToList();
                }
                else
                {
                    // Auto-play disabled: Play only the single selected item
                    playbackQueue = selectedListItems
                        .Select(li => li.Tag as MediaItem)
                        .Where(m => m != null)
                        .ToList();
                }
            }
            else
            {
                // Multiple selection or a single film: Play directly without prompting
                playbackQueue = selectedListItems
                    .Select(li => li.Tag as MediaItem)
                    .Where(m => m != null)
                    .ToList();
            }

            if (playbackQueue.Count == 0)
            {
                _isPlaying = false;
                return;
            }

            string originalText = btnPlay.Text;

            try
            {
                await PlayEpisodesQueueAsync(playbackQueue);
            }
            finally
            {
                btnPlay.Text = originalText;
                _isPlaying = false;
            }
        }



        private async Task PlayEpisodesQueueAsync(List<MediaItem> playlist)
        {
            if (playlist == null || playlist.Count == 0) return;

            _userStoppedPlayback = false;
            _playbackCts?.Cancel();
            _playbackCts = new CancellationTokenSource();

            SetPlaybackState(true);

            try
            {
                foreach (var ep in playlist)
                {
                    if (_userStoppedPlayback) break;
                    if (ep == null) continue;

                    _currentPlayingItem = ep; // Track globally for stop handler

                    // Update UI highlight safely if item is currently present in the list view
                    this.Invoke((MethodInvoker)delegate
                    {
                        foreach (ListViewItem item in listEpisodes.Items)
                        {
                            if (item.Tag is MediaItem m && string.Equals(m.FilePath, ep.FilePath, StringComparison.OrdinalIgnoreCase))
                            {
                                listEpisodes.SelectedItems.Clear();
                                item.Selected = true;
                                item.Focused = true;
                                listEpisodes.EnsureVisible(item.Index);
                                break;
                            }
                        }
                    });

                    string fullPath = BuildFullPath(ep.FilePath);
                    if (!File.Exists(fullPath))
                    {
                        MessageBox.Show($"Can't reach file:\n{fullPath}", "File not found",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        break;
                    }

                    string currentUser = AppConfig.CurrentUser;
                    if (string.IsNullOrWhiteSpace(currentUser)) currentUser = "Default";

                    double userSavedPos = ep.GetSavedPosition(currentUser);
                    _currentVlcTime = userSavedPos;

                    var startInfo = GetVlcStartInfo(fullPath, userSavedPos);
                    if (startInfo == null) break;

                    try
                    {
                        var sw = Stopwatch.StartNew();
                        currentPlayingProcess = Process.Start(startInfo);
                        if (currentPlayingProcess == null) continue;

                        bool finishedNaturally = false;

                        DateTime lastProgressSave = DateTime.UtcNow;

                        // Monitor VLC process and poll for exact playback position
                        while (!currentPlayingProcess.HasExited && !_userStoppedPlayback)
                        {
                            try
                            {
                                await Task.Delay(200, _playbackCts.Token);
                            }
                            catch (OperationCanceledException)
                            {
                                break; // Exit loop instantly when token is canceled!
                            }

                            double exactTime = await GetVlcCurrentTimeSecondsAsync();

                            if (exactTime >= 0)
                            {
                                _currentVlcTime = exactTime;

                                if ((DateTime.UtcNow - lastProgressSave).TotalSeconds >= 60)
                                {
                                    ep.SetSavedPosition(currentUser, _currentVlcTime);

                                    var masterItem = items.FirstOrDefault(i =>
                                        string.Equals(
                                            i.FilePath,
                                            ep.FilePath,
                                            StringComparison.OrdinalIgnoreCase));

                                    if (masterItem != null)
                                    {
                                        masterItem.SetSavedPosition(currentUser, _currentVlcTime);
                                    }

                                    // Fast local write only
                                    try
                                    {
                                        MediaCache.SaveLocal(items);
                                    }
                                    catch (Exception ex)
                                    {
                                        Debug.WriteLine($"Autosave failed: {ex.Message}");
                                    }

                                    lastProgressSave = DateTime.UtcNow;
                                }
                            }


                        }

                        sw.Stop();

                        if (_userStoppedPlayback)
                        {
                            break; // Handled by btnStop_Click logic
                        }

                        // Check how VLC exited
                        if (currentPlayingProcess != null && currentPlayingProcess.HasExited)
                        {
                            // 1. If we know the duration, check if it reached near the end OR if it played for most of the video track
                            if (ep.Duration > TimeSpan.Zero)
                            {
                                // If it got within 45 seconds of the end, or played past 80% of its duration before closing
                                if (_currentVlcTime >= (ep.Duration.TotalSeconds - 45) || sw.Elapsed.TotalSeconds >= (ep.Duration.TotalSeconds * 0.80))
                                {
                                    finishedNaturally = true;
                                }
                            }

                            // 2. If duration wasn't cached/known, check elapsed playback time vs reasonable threshold
                            if (!finishedNaturally && ep.Duration == TimeSpan.Zero)
                            {
                                // If it played for more than 20 seconds and closed on its own (not instant abort)
                                if (sw.Elapsed.TotalSeconds > 20)
                                {
                                    finishedNaturally = true;
                                }
                            }

                            // 3. Fallback for short clips or edge cases where VLC exited cleanly via --play-and-exit
                            // If the user didn't hit stop, and it ran for a decent amount of time relative to the last known position
                            if (!finishedNaturally & ep.Duration > TimeSpan.Zero && _currentVlcTime >= (ep.Duration.TotalSeconds * 0.75))
                            {
                                finishedNaturally = true;
                            }
                        }

                        if (finishedNaturally)
                        {
                            // Episode finished completely: reset position and mark watched
                            ep.SetSavedPosition(currentUser, 0);
                            ep.MarkWatched(currentUser);

                            var masterItem = items.FirstOrDefault(i => string.Equals(i.FilePath, ep.FilePath, StringComparison.OrdinalIgnoreCase));
                            if (masterItem != null)
                            {
                                masterItem.SetSavedPosition(currentUser, 0);
                                masterItem.MarkWatched(currentUser);
                            }

                            await SaveAndMergeState();

                            // Force UI and Title Bar to refresh on the UI thread
                            this.Invoke((MethodInvoker)delegate
                            {
                                // 1. Refresh Checkmark in list view
                                foreach (ListViewItem item in listEpisodes.Items)
                                {
                                    if (item.Tag is MediaItem m && string.Equals(m.FilePath, ep.FilePath, StringComparison.OrdinalIgnoreCase))
                                    {
                                        item.SubItems[4].Text = GetWatchedDisplay(ep);
                                        listEpisodes.Refresh();
                                        break;
                                    }
                                }

                                // 2. Recalculate remaining time for active season
                                if (currentEpisodes != null && currentEpisodes.Count > 0)
                                {
                                    TimeSpan newTotal = currentEpisodes.Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);
                                    TimeSpan newRemaining = currentEpisodes
                                        .Where(x => !x.IsWatched(AppConfig.CurrentUser))
                                        .Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);

                                    UpdateWatchTimeSummary(newTotal, newRemaining);
                                }
                            });

                            // Trigger 0: After current episode finishes
                            if (_isPowerActionActive && _activePowerTrigger == 0)
                            {
                                await ExecutePowerActionAsync();
                                break; // Stop playing remaining episodes in the list
                            }
                        }
                        else
                        {
                            // User closed VLC manually (clicked X) before the video finished:
                            ep.SetSavedPosition(currentUser, _currentVlcTime);

                            var masterItem = items.FirstOrDefault(i => string.Equals(i.FilePath, ep.FilePath, StringComparison.OrdinalIgnoreCase));
                            if (masterItem != null)
                            {
                                masterItem.SetSavedPosition(currentUser, _currentVlcTime);
                            }

                            await SaveAndMergeState();
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!_userStoppedPlayback)
                        {
                            MessageBox.Show($"Playback error: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        break;
                    }
                    finally
                    {
                        currentPlayingProcess?.Dispose();
                        currentPlayingProcess = null;
                    }
                }

                // Trigger 1: After complete playback queue finishes naturally
                if (_isPowerActionActive && _activePowerTrigger == 1 && !_userStoppedPlayback)
                {
                    await ExecutePowerActionAsync();
                }
            }
            finally
            {
                _isPlaying = false;
                SetPlaybackState(false);
                _userStoppedPlayback = false;
                _currentPlayingItem = null;

                // Refresh tree and restore selected season view cleanly
                this.Invoke((MethodInvoker)delegate
                {
                    BuildShowTree();

                    if (treeShows.SelectedNode?.Tag is List<MediaItem> activeSeasonItems)
                    {
                        currentEpisodes = activeSeasonItems;
                        LoadEpisodes(currentEpisodes);
                    }
                });
            }
        }



        private void SetPlaybackState(bool isPlaying)
        {
            if (this.InvokeRequired)
            {
                this.Invoke((MethodInvoker)(() => SetPlaybackState(isPlaying)));
                return;
            }

            btnPlay.Enabled = !isPlaying;
            btnStop.Enabled = isPlaying;

            if (darkMode)
            {
                // Dark Mode Play button styling (Green accent)
                if (btnPlay.Enabled)
                {
                    btnPlay.BackColor = Color.FromArgb(34, 139, 34); // Forest Green
                    btnPlay.ForeColor = Color.White;
                }
                else
                {
                    btnPlay.BackColor = Color.FromArgb(20, 50, 25); // Muted Dark Green
                    btnPlay.ForeColor = Color.FromArgb(90, 130, 90); // Muted text
                }

                // Dark Mode Stop button styling (Red accent)
                if (btnStop.Enabled)
                {
                    btnStop.BackColor = Color.FromArgb(170, 40, 40); // Vibrant Red
                    btnStop.ForeColor = Color.White;
                }
                else
                {
                    btnStop.BackColor = Color.FromArgb(40, 25, 25); // Muted Dark Red
                    btnStop.ForeColor = Color.FromArgb(110, 80, 80);
                }
            }
            else
            {
                // Light Mode Play button styling (Green accent)
                if (btnPlay.Enabled)
                {
                    btnPlay.BackColor = Color.FromArgb(40, 167, 69); // Bright Green
                    btnPlay.ForeColor = Color.White;
                }
                else
                {
                    btnPlay.BackColor = Color.FromArgb(200, 230, 205); // Light Muted Green
                    btnPlay.ForeColor = Color.DarkGray;
                }

                // Light Mode Stop button styling (Red accent)
                if (btnStop.Enabled)
                {
                    btnStop.BackColor = Color.Crimson;
                    btnStop.ForeColor = Color.White;
                }
                else
                {
                    btnStop.BackColor = Color.FromArgb(230, 230, 230);
                    btnStop.ForeColor = Color.Gray;
                }
            }
        }






        private bool _isProcessingStop = false;
        private MediaItem _currentPlayingItem = null;
        private double _currentVlcTime = 0;

        private async void btnStop_Click(object sender, EventArgs e)
        {
            if (_isProcessingStop) return;
            _isProcessingStop = true;

            // Capture current selection BEFORE anything changes
            TreeNode selectedNodeBeforeStop = treeShows.SelectedNode;

            // 1. Signal cancellation instantly
            _userStoppedPlayback = true;
            _playbackCts?.Cancel();

            // Grab the currently playing item from our active tracker or list selection
            MediaItem targetEp = _currentPlayingItem;

            if (targetEp == null &&
                listEpisodes.SelectedItems.Count > 0 &&
                listEpisodes.SelectedItems[0].Tag is MediaItem selectedMedia)
            {
                targetEp = selectedMedia;
            }

            // Save watch/progress state
            if (targetEp != null &&
                targetEp.Duration > TimeSpan.Zero &&
                _currentVlcTime >= (targetEp.Duration.TotalSeconds - 30))
            {
                string currentUser = AppConfig.CurrentUser;
                if (string.IsNullOrWhiteSpace(currentUser))
                    currentUser = "Default";

                targetEp.MarkWatched(currentUser);
                targetEp.SetSavedPosition(currentUser, 0);

                var masterItem = items.FirstOrDefault(i =>
                    string.Equals(i.FilePath,
                                  targetEp.FilePath,
                                  StringComparison.OrdinalIgnoreCase));

                if (masterItem != null)
                {
                    masterItem.MarkWatched(currentUser);
                    masterItem.SetSavedPosition(currentUser, 0);
                }
            }
            else if (targetEp != null)
            {
                string currentUser = AppConfig.CurrentUser;
                if (string.IsNullOrWhiteSpace(currentUser))
                    currentUser = "Default";

                targetEp.SetSavedPosition(currentUser, _currentVlcTime);

                var masterItem = items.FirstOrDefault(i =>
                    string.Equals(i.FilePath,
                                  targetEp.FilePath,
                                  StringComparison.OrdinalIgnoreCase));

                if (masterItem != null)
                {
                    masterItem.SetSavedPosition(currentUser, _currentVlcTime);
                }
            }

            SetPlaybackState(false);
            _isPlaying = false;

            var procToKill = currentPlayingProcess;

            currentPlayingProcess = null;
            _currentPlayingItem = null;
            _currentVlcTime = 0;

            // Kill VLC safely
            await Task.Run(() =>
            {
                if (procToKill != null)
                {
                    try
                    {
                        if (!procToKill.HasExited)
                        {
                            procToKill.Kill(entireProcessTree: true);
                            procToKill.WaitForExit(1000);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Failed to kill tracked VLC process: {ex.Message}");
                    }
                }

                try
                {
                    foreach (var proc in Process.GetProcessesByName("vlc"))
                    {
                        try
                        {
                            if (!proc.HasExited)
                            {
                                proc.Kill(entireProcessTree: true);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            });

            try
            {
                // ACTUALLY wait for save to finish
                await SaveAndMergeState();

                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            Debug.WriteLine($"Before BuildShowTree - Selected={treeShows.SelectedNode?.FullPath}");
                            Debug.WriteLine($"Before BuildShowTree - CurrentEpisodes={currentEpisodes?.Count ?? 0}");

                            BuildShowTree();

                            Debug.WriteLine($"After BuildShowTree - Selected={treeShows.SelectedNode?.FullPath}");

                            // Force reload of episode list
                            if (treeShows.SelectedNode?.Tag is List<MediaItem> activeSeasonItems)
                            {
                                currentEpisodes = activeSeasonItems;
                                LoadEpisodes(currentEpisodes);

                                Debug.WriteLine($"Reloaded {currentEpisodes.Count} episodes");
                            }
                            else if (currentEpisodes != null && currentEpisodes.Count > 0)
                            {
                                // Fallback reload
                                LoadEpisodes(currentEpisodes);

                                Debug.WriteLine($"Fallback reload {currentEpisodes.Count} episodes");
                            }
                        }
                        finally
                        {
                            _isProcessingStop = false;
                        }
                    }));
                }
                else
                {
                    _isProcessingStop = false;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Stop save failed: {ex.Message}");
                _isProcessingStop = false;
            }
        }






        private void MainForm_Load(object sender, EventArgs e)
        {
            try
            {
                lock (_saveLock)
                {
                    // Check if the hashed local cache file exists on the C: drive
                    if (!File.Exists(MediaCache.LocalCachePath))
                    {
                        // If it doesn't exist
                        if (File.Exists(JsonPath))
                        {
                            CreateJsonBackup();
                        }
                        MediaCache.Save(JsonPath, items);
                        MediaCache.SaveLocal(items);
                    }
                }

                // Check for updates in the background
                _ = CheckForUpdatesAsync();


            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during startup check: {ex.Message}");
            }

        }




        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            // 1. Load the absolute latest settings from disk first so we don't 
            // overwrite font changes made in OptionsForm, then update the splitters.
            var latestSettings = AppConfig.Load() ?? new UserSettings();
            latestSettings.SplitMainDistance = splitMain.SplitterDistance;
            latestSettings.SplitContainer1Distance = splitContainer1.SplitterDistance;

            AppConfig.Save(latestSettings);
            _userSettings = latestSettings; // Keep local reference synced

            // 2. Check if VLC process is currently running/playing
            bool isPlaying = currentPlayingProcess != null && !currentPlayingProcess.HasExited;

            if (isPlaying)
            {
                DialogResult autoPlayResult = DarkMessageBox.Show(
                    this,
                    "Please click the Stop button to save your playback progress before closing the application.",
                    "Playback Active",
                    "Use Stop button to save progress",
                    MessageBoxButtons.OK,
                    darkMode // Passes true for dark, false for light
                );

                // Cancel the close operation and keep the form open
                e.Cancel = true;
                return;
            }

            // 3. Standard exit save when media is already stopped
            try
            {
                if (_backgroundSaveTask != null && !_backgroundSaveTask.IsCompleted)
                {
                    _backgroundSaveTask.Wait(1000);
                }

                lock (_saveLock)
                {
                    if (File.Exists(JsonPath))
                    {
                        CreateJsonBackup();
                    }
                    MediaCache.Save(JsonPath, items);
                    MediaCache.SaveLocal(items);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during exit save: {ex.Message}");
            }

            _autoSaveTimer?.Dispose();
        }

        private async void btnOrganiz_Click(object sender, EventArgs e)
        {
            // Execute worker logic on a background thread
            var result = await Task.Run(() => FileOrganizer.OrganizeLooseFiles(RootFolder, VideoExtensions));

            // Update Form UI Labels
            _lastMovedLog = result.MovedLog;
            lblStatus.Text = result.StatusText;
            lblStatus.Cursor = result.StatusCursor;

            //full scan and UI rebuild so Auto-Rename can pick up the new paths immediately
            RefreshAll();
        }

        private void lblStatus_Click(object sender, EventArgs e)
        {
            if (_lastMovedLog.Count > 0)
            {
                string details = string.Join("\n", _lastMovedLog);

                DarkMessageBox.Show(
                    this,
                    $"{_lastMovedLog.Count} file(s) successfully organized:\n\n{details}",
                    "Organization Summary",
                    MessageBoxButtons.OK,
                    darkMode
                );
            }
        }




        private bool CheckNodesForToFinish(TreeNode node)
        {
            if (node == null) return false;

            // Check single MediaItem tag
            if (node.Tag is MediaItem ep && ep.GetSavedPosition(AppConfig.CurrentUser) > 0 && !ep.IsWatched(AppConfig.CurrentUser))
            {
                return true;
            }

            // Check List<MediaItem> tag
            if (node.Tag is List<MediaItem> mediaList &&
                mediaList.Any(m => m.GetSavedPosition(AppConfig.CurrentUser) > 0 && !m.IsWatched(AppConfig.CurrentUser)))
            {
                return true;
            }

            // Recursively check all child nodes
            foreach (TreeNode child in node.Nodes)
            {
                if (CheckNodesForToFinish(child)) return true;
            }

            return false;
        }

        private void UpdateResumeButtonVisibility()
        {
            string user = AppConfig.CurrentUser;

            // 1. Check tree nodes
            bool hasToFinish = treeShows.Nodes.Cast<TreeNode>().Any(CheckNodesForToFinish);

            // 2. Fallback check on master items list in case tree tags are unpopulated
            if (!hasToFinish && items != null)
            {
                hasToFinish = items.Any(m => m.GetSavedPosition(user) > 0 && !m.IsWatched(user));
            }

            flowLayoutPanel3.SuspendLayout();

            btnResume.Visible = hasToFinish;

            if (hasToFinish)
            {
                btnResume.FlatStyle = FlatStyle.Flat;
                btnResume.FlatAppearance.BorderSize = 2;
                btnResume.FlatAppearance.BorderColor = Color.White;
                btnResume.BackColor = Color.FromArgb(0, 122, 204);
                btnResume.ForeColor = Color.White;
                btnResume.Font = new Font(btnResume.Font, FontStyle.Bold);

                // Position index 3 places Resume right between Mark (index 2) and Play (index 4)
                flowLayoutPanel3.Controls.SetChildIndex(btnResume, 3);
            }

            flowLayoutPanel3.ResumeLayout(true);
            flowLayoutPanel3.PerformLayout();
        }


        private void btnResume_Click(object sender, EventArgs e)
        {
            if (_isPlaying) return;

            // 1. Gather all in-progress nodes across the entire tree
            List<TreeNode> pendingNodes = new List<TreeNode>();
            FindAllToFinishNodes(treeShows.Nodes, pendingNodes);

            if (pendingNodes.Count == 0) return;

            TreeNode targetNode = pendingNodes[0];

            // 2. If multiple shows/seasons have saved progress, let the user pick which one to resume
            if (pendingNodes.Count > 1)
            {
                targetNode = ShowResumeSelectionDialog(pendingNodes);
                if (targetNode == null) return; // User canceled the dialog
            }

            // 3. Select and reveal the target node in treeShows
            treeShows.SelectedNode = targetNode;
            targetNode.EnsureVisible();
            treeShows.Focus();

            // 4. Prompt for auto-play preference
            DialogResult autoPlayResult = DarkMessageBox.Show(
                this,
                "Would you like to auto-play subsequent episodes in this list?",
                "Auto Play",
                MessageBoxButtons.YesNo,
                darkMode
            );

            if (autoPlayResult == DialogResult.Cancel) return;

            _isPlaying = true;
            bool autoPlay = (autoPlayResult == DialogResult.Yes);

            this.BeginInvoke((MethodInvoker)delegate
            {
                PlayFirstUnwatchedEpisode(autoPlay);
            });
        }



        private void FindAllToFinishNodes(TreeNodeCollection nodes, List<TreeNode> resultList)
        {
            string currentUser = AppConfig.CurrentUser;

            foreach (TreeNode node in nodes)
            {
                bool hasPendingItem = false;

                if (node.Tag is List<MediaItem> mediaList)
                {
                    hasPendingItem = mediaList.Any(m => m.GetSavedPosition(currentUser) > 0 && !m.IsWatched(currentUser));
                }
                else if (node.Tag is MediaItem item)
                {
                    hasPendingItem = item.GetSavedPosition(currentUser) > 0 && !item.IsWatched(currentUser);
                }

                if (hasPendingItem)
                {
                    // Get the clean show title to ensure we don't add the same show twice (e.g. once in Continue, once in Main tree)
                    string showTitle = node.Parent != null ? node.Parent.Text : node.Text;
                    showTitle = showTitle.Replace("★ ", "").Trim();

                    bool alreadyExists = resultList.Any(existing =>
                    {
                        string existingTitle = existing.Parent != null ? existing.Parent.Text : existing.Text;
                        return existingTitle.Replace("★ ", "").Trim().Equals(showTitle, StringComparison.OrdinalIgnoreCase);
                    });

                    if (!alreadyExists)
                    {
                        resultList.Add(node);
                    }
                }

                // Recursively check child nodes
                FindAllToFinishNodes(node.Nodes, resultList);
            }
        }



        private TreeNode ShowResumeSelectionDialog(List<TreeNode> choices)
        {
            string currentUser = AppConfig.CurrentUser;

            using (Form selectForm = new Form())
            {
                selectForm.Text = "Select Show to Resume";
                selectForm.Size = new Size(480, 320);
                selectForm.StartPosition = FormStartPosition.CenterParent;
                selectForm.FormBorderStyle = FormBorderStyle.FixedDialog;
                selectForm.MaximizeBox = false;
                selectForm.MinimizeBox = false;

                // Apply theme styling
                Color backColor = darkMode ? Color.FromArgb(35, 35, 35) : SystemColors.Control;
                Color textColor = darkMode ? Color.White : Color.Black;
                Color controlBack = darkMode ? Color.FromArgb(45, 45, 45) : Color.White;

                selectForm.BackColor = backColor;
                selectForm.ForeColor = textColor;
                if (darkMode)
                {
                    int useDark = 1;

                    DwmSetWindowAttribute(
                        selectForm.Handle,
                        20,
                        ref useDark,
                        sizeof(int));

                    DwmSetWindowAttribute(
                        selectForm.Handle,
                        19,
                        ref useDark,
                        sizeof(int));
                }

                Label lbl = new Label
                {
                    Text = "Multiple shows have saved progress. Choose which one to continue:",
                    Dock = DockStyle.Top,
                    Padding = new Padding(12, 12, 12, 6),
                    AutoSize = true
                };

                ListBox lstChoices = new ListBox
                {
                    Dock = DockStyle.Fill,
                    BackColor = controlBack,
                    ForeColor = textColor,
                    Font = new Font("Segoe UI", 9.75f, FontStyle.Regular),
                    IntegralHeight = false
                };

                // Populate options with Show Name / Season / Episode details
                Dictionary<int, TreeNode> choiceMapping = new Dictionary<int, TreeNode>();

                for (int i = 0; i < choices.Count; i++)
                {
                    TreeNode node = choices[i];
                    string labelText = node.Text.Replace("★ ", "").Trim();

                    // Build hierarchical display name (e.g. "Stargate Atlantis -> Season 5")
                    if (node.Parent != null)
                    {
                        labelText = $"{node.Parent.Text.Replace("★ ", "").Trim()} — {labelText}";
                    }

                    // Get first pending episode details
                    MediaItem pendingItem = null;
                    if (node.Tag is List<MediaItem> mediaList)
                    {
                        pendingItem = mediaList.FirstOrDefault(m => m.GetSavedPosition(currentUser) > 0 && !m.IsWatched(currentUser));
                    }
                    else if (node.Tag is MediaItem item)
                    {
                        pendingItem = item;
                    }

                    if (pendingItem != null)
                    {
                        TimeSpan savedTime = TimeSpan.FromSeconds(pendingItem.GetSavedPosition(currentUser));
                        string timeDisplay = savedTime.Hours > 0 ? savedTime.ToString(@"h\:mm\:ss") : savedTime.ToString(@"mm\:ss");
                        labelText += $" (Resume at {timeDisplay} - S{pendingItem.CachedSeason:D2}E{pendingItem.CachedEpisode:D2})";
                    }

                    int addedIdx = lstChoices.Items.Add(labelText);
                    choiceMapping[addedIdx] = node;
                }

                lstChoices.SelectedIndex = 0; // Default selection

                Panel btnPanel = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 45,
                    Padding = new Padding(8)
                };

                Button btnOk = new Button
                {
                    Text = "Resume Selected",
                    DialogResult = DialogResult.OK,
                    Width = 130,
                    Height = 28,
                    Dock = DockStyle.Right,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(0, 122, 204),
                    ForeColor = Color.White
                };

                Button btnCancel = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Width = 80,
                    Height = 28,
                    Dock = DockStyle.Right,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = darkMode ? Color.FromArgb(60, 64, 67) : SystemColors.Control,
                    ForeColor = textColor
                };

                // Double-clicking an item in the list immediately resumes it
                lstChoices.DoubleClick += (s, e) =>
                {
                    if (lstChoices.SelectedIndex >= 0)
                    {
                        selectForm.DialogResult = DialogResult.OK;
                        selectForm.Close();
                    }
                };

                btnPanel.Controls.Add(btnOk);
                btnPanel.Controls.Add(btnCancel);

                selectForm.Controls.Add(lstChoices);
                selectForm.Controls.Add(lbl);
                selectForm.Controls.Add(btnPanel);

                if (selectForm.ShowDialog(this) == DialogResult.OK && lstChoices.SelectedIndex >= 0)
                {
                    return choiceMapping[lstChoices.SelectedIndex];
                }

                return null;
            }
        }


        private void PlayFirstUnwatchedEpisode(bool autoPlay = true)
        {
            if (listEpisodes.Items.Count == 0) return;

            // Locate the first in-progress episode in the list
            var firstItem = listEpisodes.Items
                .Cast<ListViewItem>()
                .FirstOrDefault(li => li.Tag is MediaItem m &&
                                      m.GetSavedPosition(AppConfig.CurrentUser) > 0 &&
                                      !m.IsWatched(AppConfig.CurrentUser));

            if (firstItem == null || firstItem.Tag is not MediaItem firstMedia) return;

            // Highlight and focus the item in the ListView
            listEpisodes.Focus();
            listEpisodes.SelectedItems.Clear();
            firstItem.Selected = true;
            firstItem.Focused = true;
            listEpisodes.EnsureVisible(firstItem.Index);

            List<MediaItem> playbackQueue;

            if (autoPlay)
            {
                // Enqueue from the in-progress episode through the end of the season list
                playbackQueue = listEpisodes.Items
                    .Cast<ListViewItem>()
                    .Skip(firstItem.Index)
                    .Select(li => li.Tag as MediaItem)
                    .Where(m => m != null)
                    .ToList();
            }
            else
            {
                // Enqueue only the single target episode
                playbackQueue = new List<MediaItem> { firstMedia };
            }

            _ = PlayEpisodesQueueAsync(playbackQueue);
        }



        private void btnResume_MouseDown(object sender, MouseEventArgs e)
        {
            // Darken to Dark Blue while pressed down
            btnResume.BackColor = Color.FromArgb(0, 80, 150);
        }

        private void btnResume_MouseUp(object sender, MouseEventArgs e)
        {
            // Return to standard Accent Blue upon release
            btnResume.BackColor = Color.FromArgb(0, 122, 204);
        }

        private void btnoptions_Click(object sender, EventArgs e)
        {
            using (var optionsForm = new OptionsForm(_videoSettings, darkMode))
            {
                optionsForm.OnDarkModeChanged = (newDarkModeState) =>
                {
                    darkMode = newDarkModeState;
                    ApplyDarkMode(darkMode);
                };

                // Connect the font callback to update MainForm live
                optionsForm.OnFontSettingsChanged = (newFontSize, newFontFamily) =>
                {
                    FontHelper.ApplyFontToForm(this, newFontSize, newFontFamily);
                };

                // Connect the backup restore callback to reload items and refresh UI
                optionsForm.OnDatabaseRestored = () =>
                {
                    items = MediaCache.Load(JsonPath);
                    RefreshAll();
                };

                optionsForm.ShowDialog(this);
                _userSettings = AppConfig.Load();
            }
        }




        // Store selected options in main Form state
        private int _activePowerAction = 0;   // 0: Shutdown, 1: Sleep, 2: Hibernate, 3: Exit App
        private int _activePowerTrigger = 0;  // 0: Current video, 1: End of queue
        private bool _usePowerCountdown = true;
        private bool _isPowerActionActive = false;

        private void btnShutdownOptions_Click(object sender, EventArgs e)
        {
            // Pass darkMode as the 4th argument
            using (var form = new ShutdownForm(_activePowerAction, _activePowerTrigger, _usePowerCountdown, darkMode))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    _activePowerAction = form.SelectedActionIndex;
                    _activePowerTrigger = form.SelectedTriggerIndex;
                    _usePowerCountdown = form.EnableCountdown;

                    // Only mark active if an action other than "Disabled / Do Nothing" (Index 0) was chosen
                    _isPowerActionActive = _activePowerAction > 0;

                    if (_isPowerActionActive)
                    {
                        btnShutdownOptions.BackColor = System.Drawing.Color.FromArgb(0, 122, 204);
                        btnShutdownOptions.ForeColor = System.Drawing.Color.White;
                    }
                    else
                    {
                        // Reset button back to standard theme colors when set to "Disabled / Do Nothing"
                        btnShutdownOptions.BackColor = darkMode ? System.Drawing.Color.FromArgb(45, 45, 48) : System.Drawing.SystemColors.Control;
                        btnShutdownOptions.ForeColor = darkMode ? System.Drawing.Color.White : System.Drawing.Color.Black;
                    }
                }
            }
        }


        private async Task ExecutePowerActionAsync()
        {
            if (!_isPowerActionActive) return;

            bool proceedWithAction = true;

            if (_usePowerCountdown)
            {
                DialogResult result = DarkMessageBox.ShowCountdown(
                    this,
                    "Power action will execute in {0} seconds.\n\nDo you want to proceed now?",
                    "Power Action Warning",
                    30,
                    darkMode
                );

                proceedWithAction = (result == DialogResult.Yes);
            }

            if (proceedWithAction)
            {
                try
                {
                    switch (_activePowerAction)
                    {
                        case 0: // Disabled / Do Nothing
                            break;

                        case 1: // Shutdown PC (Matches Index 1 in cmbAction)
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = "shutdown.exe",
                                Arguments = "/s /f /t 0 /c \"Media Status: Shutting down...\"",
                                CreateNoWindow = true,
                                UseShellExecute = false
                            });
                            break;

                        case 2: // Sleep (Matches Index 2 in cmbAction)
                            Application.SetSuspendState(PowerState.Suspend, true, true);
                            break;

                        case 3: // Hibernate (Matches Index 3 in cmbAction)
                            Application.SetSuspendState(PowerState.Hibernate, true, true);
                            break;

                        case 4: // Exit Application (Matches Index 4 in cmbAction)
                            Application.Exit();
                            break;
                    }
                }
                catch (Exception ex)
                {
                    DarkMessageBox.Show(this, $"Failed to execute power action: {ex.Message}", "Error", MessageBoxButtons.OK, darkMode);
                }
            }

            _isPowerActionActive = false;
            btnShutdownOptions.BackColor = SystemColors.Control;
        }

        private void chkSubtitles_CheckedChanged(object sender, EventArgs e)
        {
            _userSettings.EnableSubtitles = chkSubtitles.Checked;
            AppConfig.Save(_userSettings);
        }






        private string ResolveTargetTitleFromNode(TreeNode node)
        {
            if (node == null) return null;

            string nodeText = node.Text.Replace("★ ", "").Trim();
            string[] restrictedHeaders = {
                "Top", "Continue", "Watched", "Recently added", "Recently Added",
                "Films", "Film", "Other", "Shows"
            };

            bool isRestrictedHeader = Array.Exists(restrictedHeaders, r => r.Equals(nodeText, StringComparison.OrdinalIgnoreCase));
            bool isYearHeader = Regex.IsMatch(nodeText, @"^(19|20)\d{2}$");

            // If the selected node itself is a category header or year folder, stop immediately and return null
            if (isRestrictedHeader || isYearHeader)
            {
                return null;
            }

            // 1. If Tag contains a list of MediaItems (Season node or Film group node)
            if (node.Tag is List<MediaItem> itemsList && itemsList.Count > 0)
            {
                var first = itemsList[0];
                string name = first.CachedSeriesName;

                if (string.IsNullOrWhiteSpace(name) ||
                    Array.Exists(restrictedHeaders, r => r.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    name = Path.GetFileNameWithoutExtension(first.FilePath);
                }
                return name;
            }

            // 2. If Tag contains a single MediaItem
            if (node.Tag is MediaItem item)
            {
                string name = !string.IsNullOrWhiteSpace(item.CachedSeriesName)
                    ? item.CachedSeriesName
                    : Path.GetFileNameWithoutExtension(item.FilePath);

                if (!Array.Exists(restrictedHeaders, r => r.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    return name;
                }
            }

            // 3. If Tag is null (Parent Show node), inspect child season nodes to extract the series name
            foreach (TreeNode child in node.Nodes)
            {
                if (child.Tag is List<MediaItem> childList && childList.Count > 0)
                {
                    string name = childList[0].CachedSeriesName;
                    if (!string.IsNullOrWhiteSpace(name) && !Array.Exists(restrictedHeaders, r => r.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    {
                        return name;
                    }
                }
            }

            // 4. Fallback: Search the global items repository for a matching series name
            if (items != null)
            {
                var matchingItem = items.FirstOrDefault(i =>
                    string.Equals(i.CachedSeriesName, nodeText, StringComparison.OrdinalIgnoreCase));
                if (matchingItem != null && !string.IsNullOrWhiteSpace(matchingItem.CachedSeriesName))
                {
                    return matchingItem.CachedSeriesName;
                }
            }

            return nodeText;
        }




        private void BtnCheckTMDb_Click(object sender, EventArgs e)
        {
            string targetToClean = null;

            if (listEpisodes.SelectedItems.Count > 0 && listEpisodes.SelectedItems[0].Tag is MediaItem ep)
            {
                targetToClean = !string.IsNullOrWhiteSpace(ep.CachedSeriesName)
                    ? ep.CachedSeriesName
                    : Path.GetFileNameWithoutExtension(ep.FilePath);
            }
            else if (treeShows.SelectedNode != null)
            {
                targetToClean = ResolveTargetTitleFromNode(treeShows.SelectedNode);
            }

            string[] restrictedHeaders = { "Top", "Continue", "Watched", "Recently added", "Recently Added", "Films", "Film", "Other" };
            if (string.IsNullOrWhiteSpace(targetToClean) || Array.Exists(restrictedHeaders, r => r.Equals(targetToClean.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            string cleanTitle = CleanMediaTitle(targetToClean);
            if (string.IsNullOrWhiteSpace(cleanTitle)) return;

            string searchUrl = $"https://www.themoviedb.org/search?query={Uri.EscapeDataString(cleanTitle)}";

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = searchUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(this, $"Failed to open browser: {ex.Message}", "Error", MessageBoxButtons.OK, darkMode);
            }
        }

        private void BtnCheckTVMAZE_Click(object sender, EventArgs e)
        {
            string targetToClean = null;

            if (listEpisodes.SelectedItems.Count > 0 && listEpisodes.SelectedItems[0].Tag is MediaItem ep)
            {
                targetToClean = !string.IsNullOrWhiteSpace(ep.CachedSeriesName)
                    ? ep.CachedSeriesName
                    : Path.GetFileNameWithoutExtension(ep.FilePath);
            }
            else if (treeShows.SelectedNode != null)
            {
                targetToClean = ResolveTargetTitleFromNode(treeShows.SelectedNode);
            }

            string[] restrictedHeaders = { "Top", "Continue", "Watched", "Recently added", "Recently Added", "Films", "Film", "Other" };
            if (string.IsNullOrWhiteSpace(targetToClean) || Array.Exists(restrictedHeaders, r => r.Equals(targetToClean.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            string cleanTitle = CleanMediaTitle(targetToClean);
            if (string.IsNullOrWhiteSpace(cleanTitle)) return;

            string searchUrl = $"https://www.tvmaze.com/search?q={Uri.EscapeDataString(cleanTitle)}";

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = searchUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                DarkMessageBox.Show(this, $"Failed to open browser: {ex.Message}", "Error", MessageBoxButtons.OK, darkMode);
            }
        }




        private string CleanMediaTitle(string inputPathOrName)
        {
            if (string.IsNullOrWhiteSpace(inputPathOrName)) return string.Empty;

            string targetName = inputPathOrName;

            // 1. Extract top-level show folder name if a full path is provided
            if (Path.IsPathRooted(inputPathOrName) || inputPathOrName.Contains(Path.DirectorySeparatorChar))
            {
                string dirPath = Path.GetDirectoryName(inputPathOrName);
                if (!string.IsNullOrEmpty(dirPath))
                {
                    var dirInfo = new DirectoryInfo(dirPath);

                    // Navigate up one level if inside a Season subfolder
                    if (dirInfo.Name.StartsWith("Season", StringComparison.OrdinalIgnoreCase) ||
                        Regex.IsMatch(dirInfo.Name, @"(?i)^S\d+$"))
                    {
                        targetName = dirInfo.Parent?.Name ?? dirInfo.Name;
                    }
                    else
                    {
                        targetName = dirInfo.Name;
                    }
                }
            }
            else
            {
                // 2. Strip extension if given a single filename
                targetName = Path.GetFileNameWithoutExtension(inputPathOrName);
            }

            // Strip favorited star symbols and delimiters
            string cleaned = targetName.Replace("★", string.Empty)
                                       .Replace("⭐", string.Empty)
                                       .Replace('.', ' ')
                                       .Replace('_', ' ')
                                       .Replace('-', ' ');

            // Strip quality, encoding, and release tags
            string pattern = @"(?i)\b(1080p|720p|4k|2160p|h264|x264|h265|x265|hevc|web-dl|webrip|bluray|hdtv|xvid|aac|dts)\b";
            cleaned = Regex.Replace(cleaned, pattern, string.Empty);

            // Clean up trailing brackets and whitespace
            cleaned = Regex.Replace(cleaned, @"[\(\[].*?[\)\]]", string.Empty);
            return Regex.Replace(cleaned, @"\s+", " ").Trim();
        }





        /// <summary>
        /// Fallback local renamer: formats files into clean SXXEXX ordering without external API calls.
        /// </summary>
        public static int RenameToSequentialOrder(List<MediaItem> episodes, string showName, Func<string, string> buildFullPathFunc)
        {
            if (episodes == null || episodes.Count == 0 || string.IsNullOrWhiteSpace(showName))
                return 0;

            int renamedCount = 0;

            foreach (var ep in episodes)
            {
                int season = ep.CachedSeason;
                int episode = ep.CachedEpisode;

                string oldFullPath = buildFullPathFunc(ep.FilePath);
                if (!File.Exists(oldFullPath)) continue;

                string folder = Path.GetDirectoryName(oldFullPath);
                string ext = Path.GetExtension(oldFullPath);

                // Format into standard clean pattern: "Show Name - S01E01.ext"
                string newFileName = $"{showName} - S{season:D2}E{episode:D2}{ext}";
                string newFullPath = Path.Combine(folder, newFileName);

                if (string.Equals(oldFullPath, newFullPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    if (!File.Exists(newFullPath))
                    {
                        File.Move(oldFullPath, newFullPath);
                        ep.FilePath = newFullPath;
                        ep.CacheParsed();
                        renamedCount++;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Sequential rename failed: {ex.Message}");
                }
            }

            return renamedCount;
        }



        private void TransferMediaItemState(MediaItem item, string oldPath, string newPath)
        {
            if (item == null || string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
                return;

            string oldFileName = Path.GetFileName(oldPath);
            string newFileName = Path.GetFileName(newPath);

            // 1. Remap in-memory dictionaries (WatchedStates, PlaybackPositions, etc.)
            var fields = this.GetType().GetFields(
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.Instance);

            foreach (var field in fields)
            {
                if (field.GetValue(this) is System.Collections.IDictionary dict)
                {
                    if (dict.Contains(oldPath))
                    {
                        var val = dict[oldPath];
                        dict.Remove(oldPath);
                        dict[newPath] = val;
                    }
                    if (dict.Contains(oldFileName))
                    {
                        var val = dict[oldFileName];
                        dict.Remove(oldFileName);
                        dict[newFileName] = val;
                    }
                }
            }

            // 2. Update MediaItem properties directly
            item.FilePath = newPath;
            item.CacheParsed();

            // 3. Directly patch media_state.json on disk
            UpdateMediaStateJsonFile(oldPath, newPath, oldFileName, newFileName);
        }

        /// <summary>
        /// Directly updates keys in media_state.json so watched state, progress, and favorites persist across renames.
        /// </summary>
        private void UpdateMediaStateJsonFile(string oldPath, string newPath, string oldFileName, string newFileName)
        {
            try
            {
                string jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "media_state.json");
                if (!File.Exists(jsonPath)) return;

                string jsonContent = File.ReadAllText(jsonPath);
                if (string.IsNullOrWhiteSpace(jsonContent)) return;

                using var doc = System.Text.Json.JsonDocument.Parse(jsonContent);
                var root = doc.RootElement;

                // Replace old path/filename strings with new path/filename strings across the entire state structure
                string updatedJson = jsonContent
                    .Replace(System.Text.Json.JsonSerializer.Serialize(oldPath).Trim('"'), System.Text.Json.JsonSerializer.Serialize(newPath).Trim('"'))
                    .Replace(System.Text.Json.JsonSerializer.Serialize(oldFileName).Trim('"'), System.Text.Json.JsonSerializer.Serialize(newFileName).Trim('"'));

                File.WriteAllText(jsonPath, updatedJson);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to update media_state.json: {ex.Message}");
            }
        }




        private async void BtnAutoRename_Click(object sender, EventArgs e)
        {
            // Capture target identifiers before execution
            string targetShowName = null;
            string targetSeasonText = null;

            if (treeShows.SelectedNode != null)
            {
                if (treeShows.SelectedNode.Parent != null)
                {
                    targetShowName = treeShows.SelectedNode.Parent.Text.Replace("★ ", "").Trim();
                    targetSeasonText = treeShows.SelectedNode.Text.Replace("★ ", "").Trim();
                }
                else
                {
                    targetShowName = treeShows.SelectedNode.Text.Replace("★ ", "").Trim();
                }
            }

            await EpisodeRenamer.ExecuteAutoRenameAsync(
                this,
                listEpisodes,
                treeShows,
                darkMode,
                RootFolder,
                node => GetItemsFromNode(node),
                path => BuildFullPath(path),
                (item, oldPath, newPath) => TransferMediaItemState(item, oldPath, newPath),
                async () => await SaveAndMergeState(),
                () => RefreshAll(),
                () =>
                {
                    this.BeginInvoke((MethodInvoker)delegate
                    {
                        TreeNode matchedNode = FindNodeByShowAndSeason(treeShows.Nodes, targetShowName, targetSeasonText);
                        if (matchedNode != null)
                        {
                            matchedNode.Text = matchedNode.Text + " *";

                            treeShows.SelectedNode = matchedNode;
                            matchedNode.EnsureVisible();

                            treeShows.Refresh();

                            TreeShows_AfterSelect(
                                treeShows,
                                new TreeViewEventArgs(matchedNode));
                        }
                    });
                }
            );
        }

        private TreeNode FindNodeByShowAndSeason(TreeNodeCollection nodes, string showName, string seasonText)
        {
            foreach (TreeNode node in nodes)
            {
                string cleanNodeText = node.Text.Replace("★ ", "").Trim();

                if (string.Equals(cleanNodeText, showName, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(seasonText)) return node;

                    foreach (TreeNode child in node.Nodes)
                    {
                        string cleanChildText = child.Text.Replace("★ ", "").Trim();
                        if (string.Equals(cleanChildText, seasonText, StringComparison.OrdinalIgnoreCase))
                        {
                            return child;
                        }
                    }
                    return node;
                }

                TreeNode deepMatch = FindNodeByShowAndSeason(node.Nodes, showName, seasonText);
                if (deepMatch != null) return deepMatch;
            }
            return null;
        }

        // Helper method to locate tree nodes by matching their internal MediaItem file paths
        private TreeNode FindNodeByMediaItems(TreeNodeCollection nodes, HashSet<string> targetFilePaths)
        {
            foreach (TreeNode node in nodes)
            {
                if (node.Tag is List<MediaItem> mediaList)
                {
                    if (mediaList.Any(m => targetFilePaths.Contains(m.FilePath)))
                    {
                        return node;
                    }
                }
                else if (node.Tag is MediaItem singleItem)
                {
                    if (targetFilePaths.Contains(singleItem.FilePath))
                    {
                        return node;
                    }
                }

                TreeNode childMatch = FindNodeByMediaItems(node.Nodes, targetFilePaths);
                if (childMatch != null) return childMatch;
            }
            return null;
        }



        private void UpdateCurrentUserLabel()
        {
            if (lblCurrentUser != null)
            {
                lblCurrentUser.Text = $"Current User: {AppConfig.CurrentUser}";
            }

            // Automatically pull and display the assembly version in your 'version' label
            if (version != null)
            {
                string ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(2);
                version.Text = $"v{ver}";
            }
        }

        private void BtnSwitchUser_Click(object sender, EventArgs e)
        {
            // Check if media is currently playing before proceeding
            if (_isPlaying)
            {
                DarkMessageBox.Show(
                    this,
                    "Cannot switch users while media is currently playing.",
                    "Action Blocked",
                    MessageBoxButtons.OK,
                    darkMode
                );
                return;
            }

            using (var switchForm = new SwitchUserForm(darkMode))
            {
                if (switchForm.ShowDialog(this) == DialogResult.OK)
                {
                    string newProfile = switchForm.SelectedUser;

                    if (!string.IsNullOrWhiteSpace(newProfile) &&
                        !string.Equals(newProfile, AppConfig.CurrentUser, StringComparison.OrdinalIgnoreCase))
                    {
                        // 1. Switch profile context
                        AppConfig.SwitchUser(newProfile);

                        // 2. Reload the user's settings and media cache
                        _userSettings = AppConfig.Load();
                        items = MediaCache.Load(JsonPath);
                        foreach (var it in items)
                        {
                            if (string.IsNullOrWhiteSpace(it.CachedSeriesName))
                                it.CacheParsed();
                        }

                        // 3. Update local dark mode state and apply MainForm's full dark mode styling
                        darkMode = _userSettings.DarkMode;
                        ApplyDarkMode(darkMode); // Replace with your MainForm's actual dark mode application method if named differently

                        // 4. Apply the user's saved font family and font size
                        float fontSize = _userSettings.UIFontSize > 0 ? _userSettings.UIFontSize : 11f;
                        string fontFamily = !string.IsNullOrEmpty(_userSettings.UIFontFamily) ? _userSettings.UIFontFamily : "Segoe UI";
                        OptionsForm.FontHelper.ApplyFontToForm(this, fontSize, fontFamily);

                        // 5. Update the user interface label to reflect the new user
                        UpdateCurrentUserLabel();

                        // 6. Rebuild the show tree with the new user's watched/favourite state
                        BuildShowTree();

                        if (treeShows.SelectedNode?.Tag is List<MediaItem> activeSeasonItems)
                        {
                            currentEpisodes = activeSeasonItems;
                            LoadEpisodes(currentEpisodes);
                        }
                        else
                        {
                            listEpisodes.Items.Clear();
                            currentEpisodes = new List<MediaItem>();
                            picPoster.Image = null;
                        }
                    }
                }
            }
        }



        private void ApplyUserSettingsToUI()
        {
            // 1. Update your local dark mode tracking variable from the loaded settings
            darkMode = _userSettings.DarkMode;

            // 2. Apply Dark Mode colors to MainForm components
            Color backColor = darkMode ? Color.FromArgb(30, 30, 30) : Color.White;
            Color foreColor = darkMode ? Color.White : Color.Black;

            this.BackColor = backColor;
            this.ForeColor = foreColor;

            listEpisodes.BackColor = backColor;
            listEpisodes.ForeColor = foreColor;
            treeShows.BackColor = backColor;
            treeShows.ForeColor = foreColor;

            // 3. Apply the user's saved font family and font size using your FontHelper
            float fontSize = _userSettings.UIFontSize > 0 ? _userSettings.UIFontSize : 11f;
            string fontFamily = !string.IsNullOrEmpty(_userSettings.UIFontFamily) ? _userSettings.UIFontFamily : "Segoe UI";

            OptionsForm.FontHelper.ApplyFontToForm(this, fontSize, fontFamily);
        }



        private void btnSupport_Click(object sender, EventArgs e)
        {

        }




        private void btnRandomPick_Click(object sender, EventArgs e)
        {
            if (treeShows.Nodes.Count == 0)
            {
                DarkMessageBox.Show(this, "Your media tree is empty.", "Random Picker", MessageBoxButtons.OK, darkMode);
                return;
            }

            // 1. Prompt user for category choice
            string choice = ShowRandomChoiceDialog();
            if (string.IsNullOrEmpty(choice)) return; // Canceled

            // 2. Recursively gather all eligible leaf/show nodes from the entire TreeView structure
            List<TreeNode> eligibleNodes = new List<TreeNode>();
            foreach (TreeNode topNode in treeShows.Nodes)
            {
                CollectEligiblePickerNodes(topNode, choice, eligibleNodes);
            }

            if (eligibleNodes.Count == 0)
            {
                DarkMessageBox.Show(this, $"No items found for category: {choice}", "Random Picker", MessageBoxButtons.OK, darkMode);
                return;
            }

            // 3. Pick one random node from our validated list
            TreeNode selectedNode = eligibleNodes[new Random().Next(eligibleNodes.Count)];

            // 4. Select and focus the node in the TreeView
            if (selectedNode != null)
            {
                treeShows.SelectedNode = selectedNode;
                selectedNode.EnsureVisible();
                treeShows.Focus();
            }
            else
            {
                DarkMessageBox.Show(this, "Could not select the randomly chosen item.", "Random Picker", MessageBoxButtons.OK, darkMode);
            }
        }

        // Recursive helper to traverse down through year folders, categories, and shows
        private void CollectEligiblePickerNodes(TreeNode node, string choice, List<TreeNode> eligibleNodes)
        {
            if (node == null) return;

            if (MatchesPickerCategory(node, choice))
            {
                eligibleNodes.Add(node);
            }

            foreach (TreeNode childNode in node.Nodes)
            {
                CollectEligiblePickerNodes(childNode, choice, eligibleNodes);
            }
        }

        private bool MatchesPickerCategory(TreeNode node, string choice)
        {
            if (node == null)
                return false;

            string text = node.Text.Replace("★ ", "").Trim();

            string[] headers =
            {
        "Top",
        "Continue",
        "Watched",
        "Recently added",
        "Recently Added",
        "Films",
        "Film",
        "Other",
        "Favorites",
        "★ Favorites"
    };

            if (Array.Exists(headers,
                h => h.Equals(text, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            if (Regex.IsMatch(text, @"^(19|20)\d{2}$"))
                return false;

            var mediaList = node.Tag as List<MediaItem>;

            if (mediaList == null || mediaList.Count == 0)
                return false;

            bool isFilmNode = mediaList.Any(IsFilmItem);

            if (choice == "Film")
                return isFilmNode;

            if (choice == "Show")
                return !isFilmNode;

            if (choice == "UnwatchedFilm")
                return isFilmNode &&
                       mediaList.Any(x => !x.IsWatched(AppConfig.CurrentUser));

            if (choice == "UnwatchedShow")
                return !isFilmNode &&
                       mediaList.Any(x => !x.IsWatched(AppConfig.CurrentUser));

            if (choice == "Favourite")
                return mediaList.Any(x =>
                    x.FavouriteByUser != null &&
                    x.FavouriteByUser.TryGetValue(AppConfig.CurrentUser, out bool fav) &&
                    fav);

            return true;
        }





        private bool IsFilmItem(MediaItem item)
        {
            if (!string.IsNullOrEmpty(item.CachedCategory) &&
                item.CachedCategory.Contains("Film", StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrEmpty(item.FilePath) &&
                (item.FilePath.Contains(@"\Films\", StringComparison.OrdinalIgnoreCase) ||
                 item.FilePath.Contains(@"\Film\", StringComparison.OrdinalIgnoreCase)))
                return true;

            return false;
        }

        private TreeNode FindNodeByTitle(TreeNodeCollection nodes, string title)
        {
            foreach (TreeNode node in nodes)
            {
                string cleanText = node.Text.Replace("★ ", "").Trim();

                // Only return actual media nodes, not folders like Films, Continue, 2013 etc.
                TreeNode rootNode = node;

                while (rootNode.Parent != null)
                {
                    rootNode = rootNode.Parent;
                }

                bool isSpecialFolder =
                    rootNode.Text.Equals("Continue", StringComparison.OrdinalIgnoreCase) ||
                    rootNode.Text.Equals("Watched", StringComparison.OrdinalIgnoreCase) ||
                    rootNode.Text.Equals("Recently Added", StringComparison.OrdinalIgnoreCase);

                if (string.Equals(cleanText, title, StringComparison.OrdinalIgnoreCase))
                {
                    return node;
                }

                TreeNode childMatch = FindNodeByTitle(node.Nodes, title);
                if (childMatch != null)
                    return childMatch;
            }

            return null;
        }

        private string ShowRandomChoiceDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Random Picker";
                dlg.Size = new Size(380, 420);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;

                Color backColor = darkMode ? Color.FromArgb(35, 35, 35) : SystemColors.Control;
                Color textColor = darkMode ? Color.White : Color.Black;
                dlg.BackColor = backColor;
                dlg.ForeColor = textColor;
                if (darkMode)
                {
                    int useDark = 1;

                    DwmSetWindowAttribute(
                        dlg.Handle,
                        20,
                        ref useDark,
                        sizeof(int));

                    DwmSetWindowAttribute(
                        dlg.Handle,
                        19,
                        ref useDark,
                        sizeof(int));
                }



                Label lbl = new Label
                {
                    Text = "What would you like to pick?",
                    Dock = DockStyle.Top,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                    Height = 45
                };

                FlowLayoutPanel pnlButtons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    Padding = new Padding(20),
                    AutoScroll = false
                };

                CheckBox chkUnwatched = new CheckBox
                {
                    Text = "Unwatched Only",
                    ForeColor = textColor,
                    AutoSize = true,
                    Padding = new Padding(5)
                };

                CheckBox chkFavourite = new CheckBox
                {
                    Text = "Favourite Only",
                    ForeColor = textColor,
                    AutoSize = true,
                    Padding = new Padding(5)
                };

                Button btnEither = CreateDialogButton("🎲 Surprise Me", Color.FromArgb(108, 117, 125));
                Button btnShow = CreateDialogButton("📺 TV Show", Color.FromArgb(40, 167, 69));
                Button btnFilm = CreateDialogButton("🎬 Film / Movie", Color.FromArgb(0, 122, 204));
                Button btnClose = CreateDialogButton("Close", Color.FromArgb(90, 90, 90));

                string result = "";

                //PickRandomItem

                btnFilm.Click += (s, e) =>
                {
                    PickRandomItem(
                        "Film",
                        chkUnwatched.Checked,
                        chkFavourite.Checked);
                };

                btnShow.Click += (s, e) =>
                {
                    PickRandomItem(
                        "Show",
                        chkUnwatched.Checked,
                        chkFavourite.Checked);
                };

                btnEither.Click += (s, e) =>
                {
                    PickRandomItem(
                        "Either",
                        chkUnwatched.Checked,
                        chkFavourite.Checked);
                };
                btnClose.Click += (s, e) =>
                {
                    dlg.DialogResult = DialogResult.Cancel;
                };

                pnlButtons.Controls.Add(chkUnwatched);
                pnlButtons.Controls.Add(chkFavourite);

                pnlButtons.Controls.Add(btnEither);
                pnlButtons.Controls.Add(btnShow);
                pnlButtons.Controls.Add(btnFilm);

                pnlButtons.Controls.Add(btnClose);

                dlg.Controls.Add(pnlButtons);
                dlg.Controls.Add(lbl);

                if (dlg.ShowDialog(this) == DialogResult.Cancel) return null;
                return result;
            }
        }



        private void PickRandomItem(
    string choice,
    bool unwatchedOnly,
    bool favouritesOnly)
        {
            List<TreeNode> eligibleNodes = new();

            foreach (TreeNode topNode in treeShows.Nodes)
            {
                CollectEligiblePickerNodes(
                    topNode,
                    choice,
                    eligibleNodes);
            }

            eligibleNodes = eligibleNodes
                .Where(n =>
                {
                    var mediaList = n.Tag as List<MediaItem>;

                    if (mediaList == null || mediaList.Count == 0)
                        return false;

                    if (unwatchedOnly &&
                        mediaList.All(x => x.IsWatched(AppConfig.CurrentUser)))
                    {
                        return false;
                    }

                    if (favouritesOnly &&
                        !mediaList.Any(x =>
                            x.FavouriteByUser != null &&
                            x.FavouriteByUser.TryGetValue(
                                AppConfig.CurrentUser,
                                out bool fav) &&
                            fav))
                    {
                        return false;
                    }

                    return true;
                })
                .ToList();

            if (eligibleNodes.Count == 0)
            {
                DarkMessageBox.Show(
                    this,
                    "No matching media found.",
                    "Random Picker",
                    MessageBoxButtons.OK,
                    darkMode);

                return;
            }

            TreeNode selectedNode =
                eligibleNodes[new Random()
                    .Next(eligibleNodes.Count)];

            treeShows.SelectedNode = selectedNode;
            selectedNode.EnsureVisible();
            treeShows.Focus();
        }



        private Button CreateDialogButton(string text, Color col)
        {
            return new Button
            {
                Text = text,
                Width = 260,
                Height = 35,
                Margin = new Padding(5),
                FlatStyle = FlatStyle.Flat,
                BackColor = col,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
        }

        private void btnAbout_Click(object sender, EventArgs e)
        {
            using (var frm = new AboutForm(darkMode))
            {
                frm.ShowDialog(this);
            }
        }

        private async void btnRewatch_Click(object sender, EventArgs e)
        {
            var node = treeShows.SelectedNode;
            if (node == null) return;

            List<MediaItem> itemsToReset = GetItemsFromNode(node)
                .OrderBy(i => i.CachedSeason)
                .ThenBy(i => i.CachedEpisode)
                .ToList();

            if (itemsToReset.Count == 0) return;

            string currentUser = string.IsNullOrWhiteSpace(AppConfig.CurrentUser)
                ? "Default"
                : AppConfig.CurrentUser;

            string label = node.Text.Replace("★ ", "").Trim();
            var confirm = DarkMessageBox.Show(
                this,
                $"Reset watch progress for '{label}' and queue the first episode to finish?",
                "Confirm Rewatch",
                MessageBoxButtons.YesNo,
                darkMode
            );

            if (confirm != DialogResult.Yes) return;



            bool fullyCompleted =
    itemsToReset.All(ep =>
        ep.IsWatched(currentUser));

            if (fullyCompleted)
            {
                var firstItem = itemsToReset.First();

                firstItem.RewatchCountByUser ??=
                    new Dictionary<string, int>(
                        StringComparer.OrdinalIgnoreCase);

                firstItem.RewatchCountByUser.TryGetValue(
                    currentUser,
                    out int count);

                int newCount = count + 1;
                firstItem.RewatchCountByUser[currentUser] = newCount;

                var masterFirst = items.FirstOrDefault(i =>
                    string.Equals(i.FilePath, firstItem.FilePath, StringComparison.OrdinalIgnoreCase));

                if (masterFirst != null && !ReferenceEquals(masterFirst, firstItem))
                {
                    masterFirst.RewatchCountByUser ??=
                        new Dictionary<string, int>(
                            StringComparer.OrdinalIgnoreCase);
                    masterFirst.RewatchCountByUser[currentUser] = newCount;
                }
            }




            for (int idx = 0; idx < itemsToReset.Count; idx++)
            {
                var ep = itemsToReset[idx];
                double initialPos = (idx == 0) ? 1 : 0; // 1s triggers "ToFinish" & Continue without skipping intro (> 5s threshold)

                ep.WatchedByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                ep.WatchedByUser[currentUser] = false;
                ep.SetSavedPosition(currentUser, initialPos);

                var masterItem = items.FirstOrDefault(i =>
                    string.Equals(i.FilePath, ep.FilePath, StringComparison.OrdinalIgnoreCase));

                if (masterItem != null)
                {
                    masterItem.WatchedByUser ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                    masterItem.WatchedByUser[currentUser] = false;
                    masterItem.SetSavedPosition(currentUser, initialPos);
                }
            }

            MediaCache.SaveLocal(items);
            await SaveAndMergeState();

            BuildShowTree();

            if (treeShows.SelectedNode?.Tag is List<MediaItem> activeSeasonItems)
            {
                currentEpisodes = activeSeasonItems;
                LoadEpisodes(currentEpisodes);
            }
            else if (currentEpisodes != null && currentEpisodes.Count > 0)
            {
                LoadEpisodes(currentEpisodes);
            }
        }
    }

}
