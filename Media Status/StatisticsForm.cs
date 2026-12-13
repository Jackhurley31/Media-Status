using Media_Status;
using MediaControlApp.Models;
using MediaStatus;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MediaControlApp
{
    public partial class StatisticsForm : Form
    {
        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private readonly List<MediaItem> _items;
        private readonly bool _darkMode;

        public StatisticsForm(List<MediaItem> items, bool darkMode)
        {
            InitializeComponent();
            _items = items ?? new List<MediaItem>();
            _darkMode = darkMode;

            foreach (var it in _items)
            {
                if (string.IsNullOrWhiteSpace(it.CachedSeriesName))
                    it.CacheParsed();
            }

            lvShows.GridLines = !_darkMode;
            ApplyTheme();
            PopulateUserDropdown();
            RefreshStatistics();
        }

        private void cmbUserFilter_SelectedIndexChanged(object sender, EventArgs e)
        {
            RefreshStatistics();
        }

        private void ApplyTheme()
        {
            Color back = _darkMode ? Color.FromArgb(30, 30, 30) : SystemColors.Control;
            Color panelBack = _darkMode ? Color.FromArgb(42, 42, 42) : Color.White;
            Color text = _darkMode ? Color.White : Color.Black;

            BackColor = back;
            ForeColor = text;

            if (Environment.OSVersion.Platform == PlatformID.Win32NT && Environment.OSVersion.Version.Major >= 10)
            {
                int useDark = _darkMode ? 1 : 0;
                if (DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
            }

            rtbSummary.BackColor = panelBack;
            rtbSummary.ForeColor = text;
            lvShows.BackColor = panelBack;
            lvShows.ForeColor = text;
            cmbUserFilter.BackColor = panelBack;
            cmbUserFilter.ForeColor = text;

            foreach (Control c in Controls)
            {
                if (c is Panel p)
                {
                    p.BackColor = back;
                    foreach (Control child in p.Controls)
                    {
                        if (child is Button btn)
                        {
                            btn.FlatStyle = _darkMode ? FlatStyle.Flat : FlatStyle.Standard;
                            if (_darkMode)
                            {
                                btn.BackColor = Color.FromArgb(55, 55, 55);
                                btn.ForeColor = Color.White;
                                btn.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 80);
                            }
                        }
                        else
                        {
                            child.ForeColor = text;
                        }
                    }
                }
            }
        }

        private void PopulateUserDropdown()
        {
            var users = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string currentUser = string.IsNullOrWhiteSpace(AppConfig.CurrentUser) ? "Default" : AppConfig.CurrentUser;
            users.Add(currentUser);

            foreach (var item in _items)
            {
                if (item.WatchedByUser != null)
                    foreach (var u in item.WatchedByUser.Keys) users.Add(u);
                if (item.FavouriteByUser != null)
                    foreach (var u in item.FavouriteByUser.Keys) users.Add(u);
                if (item.SavedPositionByUser != null)
                    foreach (var u in item.SavedPositionByUser.Keys) users.Add(u);
                if (item.RewatchCountByUser != null)
                    foreach (var u in item.RewatchCountByUser.Keys) users.Add(u);
            }

            cmbUserFilter.Items.Clear();
            foreach (var u in users.OrderBy(x => x))
                cmbUserFilter.Items.Add(u);

            cmbUserFilter.SelectedItem = currentUser;
        }

        private static bool IsFilm(MediaItem item)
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

        private static string FormatSpan(TimeSpan ts)
        {
            if (ts <= TimeSpan.Zero) return "0m";
            return ts.Days > 0
                ? $"{ts.Days}d {ts.Hours}h {ts.Minutes:D2}m"
                : $"{ts.Hours}h {ts.Minutes:D2}m";
        }

        private void RefreshStatistics()
        {
            string user = cmbUserFilter.SelectedItem?.ToString() ?? AppConfig.CurrentUser ?? "Default";

            var films = _items.Where(IsFilm).ToList();
            var episodes = _items.Except(films).ToList();

            var showGroups = episodes
                .Where(e => !string.IsNullOrWhiteSpace(e.CachedSeriesName))
                .GroupBy(e => e.CachedSeriesName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int watchedEpisodes = episodes.Count(e => e.IsWatched(user));

            int totalRewatches = _items
                .Where(i => i.RewatchCountByUser != null)
                .Sum(i => i.RewatchCountByUser.TryGetValue(user, out int count) ? count : 0);

            int showRewatches = episodes
                .Where(i => i.RewatchCountByUser != null)
                .Sum(i => i.RewatchCountByUser.TryGetValue(user, out int count) ? count : 0);

            int filmRewatches = films
                .Where(i => i.RewatchCountByUser != null)
                .Sum(i => i.RewatchCountByUser.TryGetValue(user, out int count) ? count : 0);

            int inProgressEpisodes = episodes.Count(e => !e.IsWatched(user) && e.GetSavedPosition(user) > 0);
            int watchedFilms = films.Count(f => f.IsWatched(user));
            int completedShows = showGroups.Count(g => g.Any() && g.All(e => e.IsWatched(user)));

            int favEpisodes = episodes.Count(e => e.FavouriteByUser != null && e.FavouriteByUser.TryGetValue(user, out bool fav) && fav);
            int favFilms = films.Count(f => f.FavouriteByUser != null && f.FavouriteByUser.TryGetValue(user, out bool fav) && fav);

            TimeSpan totalDuration = _items.Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);
            TimeSpan watchedDuration = _items.Where(x => x.IsWatched(user)).Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);
            TimeSpan remainingDuration = _items.Where(x => !x.IsWatched(user)).Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);

            double overallPercent = _items.Count > 0
                ? ((watchedEpisodes + watchedFilms) * 100.0) / _items.Count
                : 0;

            Color accent = _darkMode ? Color.LightSkyBlue : Color.Navy;
            Color text = _darkMode ? Color.White : Color.Black;
            Color muted = _darkMode ? Color.Silver : Color.DimGray;

            rtbSummary.Clear();

            void AppendLine(string label, string value)
            {
                rtbSummary.SelectionFont = new Font("Segoe UI", 9.75F, FontStyle.Bold);
                rtbSummary.SelectionColor = muted;
                rtbSummary.AppendText(label);

                rtbSummary.SelectionFont = new Font("Segoe UI", 9.75F, FontStyle.Regular);
                rtbSummary.SelectionColor = text;
                rtbSummary.AppendText(value + "\n");
            }

            rtbSummary.SelectionFont = new Font("Segoe UI", 11F, FontStyle.Bold);
            rtbSummary.SelectionColor = accent;
            rtbSummary.AppendText($"Overview for {user}\n\n");

            AppendLine("TV Library: ", $"{showGroups.Count} shows ({completedShows} fully watched)  •  {episodes.Count} total episodes");
            AppendLine("TV Progress: ", $"{watchedEpisodes} watched  •  {inProgressEpisodes} in progress  •  {episodes.Count - watchedEpisodes} unwatched");
            AppendLine("Films: ", $"{films.Count} total  ({watchedFilms} watched, {films.Count - watchedFilms} unwatched)");
            AppendLine("Overall Completion: ", $"{overallPercent:F1}% ({watchedEpisodes + watchedFilms} / {_items.Count} files)");
            AppendLine("Favourites: ", $"{favEpisodes} episodes  •  {favFilms} films");
            AppendLine("Rewatches: ", $"{totalRewatches} total  ({showRewatches} shows/seasons  •  {filmRewatches} films)");
            AppendLine("Total Library Runtime: ", FormatSpan(totalDuration));
            AppendLine("Time Watched: ", FormatSpan(watchedDuration));
            AppendLine("Time Remaining: ", FormatSpan(remainingDuration));

            lvShows.BeginUpdate();
            lvShows.Items.Clear();

            foreach (var grp in showGroups.OrderByDescending(g => g.Count(e => e.IsWatched(user))).ThenBy(g => g.Key))
            {
                int total = grp.Count();
                int watched = grp.Count(e => e.IsWatched(user));
                int rewatches = grp
                    .Where(e => e.RewatchCountByUser != null)
                    .Sum(e => e.RewatchCountByUser.TryGetValue(user, out int count) ? count : 0);
                double pct = total > 0 ? (watched * 100.0) / total : 0;
                TimeSpan rem = grp.Where(e => !e.IsWatched(user)).Aggregate(TimeSpan.Zero, (acc, x) => acc + x.Duration);

                var li = new ListViewItem(grp.Key);
                li.SubItems.Add(total.ToString());
                li.SubItems.Add(watched.ToString());
                li.SubItems.Add(rewatches.ToString());
                li.SubItems.Add($"{pct:F0}%");
                li.SubItems.Add(FormatSpan(rem));
                lvShows.Items.Add(li);
            }

            lvShows.EndUpdate();
        }
    }
}