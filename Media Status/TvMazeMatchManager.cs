using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace MediaControlApp
{
    public static class TvMazeMatchManager
    {
        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DwmSetWindowAttribute(
    IntPtr hwnd,
    int attr,
    ref int attrValue,
    int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private static void ApplyTitleBarDarkMode(IntPtr handle, bool enabled)
        {
            if (handle == IntPtr.Zero)
                return;

            if (Environment.OSVersion.Platform == PlatformID.Win32NT &&
                Environment.OSVersion.Version.Major >= 10)
            {
                int value = enabled ? 1 : 0;
                if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref value, sizeof(int));
                }
            }
        }

        private static readonly object FileLock = new();

        private static Dictionary<string, int> _matches =
            new(StringComparer.OrdinalIgnoreCase);

        private static string _loadedPath;

        private static string GetDatabasePath(string rootFolder)
        {
            return Path.Combine(rootFolder, "tvmaze_show_matches.json");
        }

        private static void LoadMatches(string rootFolder)
        {
            string path = GetDatabasePath(rootFolder);

            lock (FileLock)
            {
                if (string.Equals(_loadedPath, path,
                    StringComparison.OrdinalIgnoreCase))
                    return;

                _matches = new Dictionary<string, int>(
                    StringComparer.OrdinalIgnoreCase);

                _loadedPath = path;

                try
                {
                    if (!File.Exists(path))
                        return;

                    string json = File.ReadAllText(path);

                    var saved =
                        JsonSerializer.Deserialize<Dictionary<string, int>>(json);

                    if (saved != null)
                    {
                        _matches = new Dictionary<string, int>(
                            saved,
                            StringComparer.OrdinalIgnoreCase);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"TVMaze match database load failed: {ex.Message}");
                }
            }
        }

        private static void SaveMatches(string rootFolder)
        {
            string path = GetDatabasePath(rootFolder);
            string tempPath = path + "." +
                Guid.NewGuid().ToString("N") + ".tmp";

            lock (FileLock)
            {
                try
                {
                    Directory.CreateDirectory(rootFolder);

                    string json = JsonSerializer.Serialize(
                        _matches,
                        new JsonSerializerOptions
                        {
                            WriteIndented = true
                        });

                    File.WriteAllText(tempPath, json);

                    // Verify before replacing the real mapping file.
                    var check =
                        JsonSerializer.Deserialize<Dictionary<string, int>>(
                            File.ReadAllText(tempPath));

                    if (check == null || check.Count != _matches.Count)
                        throw new IOException("TVMaze match verification failed.");

                    File.Move(tempPath, path, true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"TVMaze match save failed: {ex.Message}");
                }
                finally
                {
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);
                    }
                    catch { }
                }
            }
        }

        private static string GetShowFolder(string mediaFilePath)
        {
            string folder = Path.GetDirectoryName(mediaFilePath);

            if (string.IsNullOrWhiteSpace(folder))
                return string.Empty;

            string folderName = Path.GetFileName(folder);

            // Move up from Season 2 / S02 / Specials.
            if (Regex.IsMatch(
                folderName,
                @"^(Season\s*\d+|S\d+|Specials)$",
                RegexOptions.IgnoreCase))
            {
                folder = Path.GetDirectoryName(folder);
            }

            return folder ?? string.Empty;
        }

        private static string GetShowKey(
            string rootFolder,
            string mediaFilePath)
        {
            string folder = GetShowFolder(mediaFilePath);

            if (string.IsNullOrWhiteSpace(folder))
                return mediaFilePath;

            return Path.GetRelativePath(rootFolder, folder);
        }

        public static int? GetSavedId(
            string rootFolder,
            string mediaFilePath)
        {
            LoadMatches(rootFolder);

            string key = GetShowKey(rootFolder, mediaFilePath);

            lock (FileLock)
            {
                return _matches.TryGetValue(key, out int id)
                    ? id
                    : null;
            }
        }

        public static async Task<int?> ResolveAsync(
            Control owner,
            string rootFolder,
            string mediaFilePath,
            string showName,
            bool darkMode,
            bool forceSelection = false)
        {
            LoadMatches(rootFolder);

            string key = GetShowKey(rootFolder, mediaFilePath);

            if (!forceSelection)
            {
                int? savedId = GetSavedId(rootFolder, mediaFilePath);

                if (savedId.HasValue)
                    return savedId.Value;
            }

            // Remove a release year from the search title.
            string searchName = Regex.Replace(
                showName,
                @"\b(19|20)\d{2}\b",
                "").Trim();

            searchName = Regex.Replace(
                searchName,
                @"\(\s*\)",
                "").Trim();

            if (string.IsNullOrWhiteSpace(searchName))
                return null;

            try
            {
                using HttpClient client = new();

                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "MediaStatus/1.0");

                string url =
                    "https://api.tvmaze.com/search/shows?q=" +
                    Uri.EscapeDataString(searchName);

                string json = await client.GetStringAsync(url);

                using JsonDocument doc = JsonDocument.Parse(json);

                var results = new List<(int Id, string Name, string Year)>();

                foreach (JsonElement result in doc.RootElement.EnumerateArray())
                {
                    if (!result.TryGetProperty("show", out var show))
                        continue;

                    int id = show.GetProperty("id").GetInt32();

                    string name =
                        show.GetProperty("name").GetString() ?? "";

                    string premiered = "";

                    if (show.TryGetProperty("premiered", out var date) &&
                        date.ValueKind == JsonValueKind.String)
                    {
                        premiered = date.GetString() ?? "";
                    }

                    string year = premiered.Length >= 4
                        ? premiered.Substring(0, 4)
                        : "Unknown";

                    results.Add((id, name, year));
                }

                if (results.Count == 0)
                    return null;

                // Prefer exact title matches over fuzzy search results.
                var exactMatches = results
                    .Where(x => string.Equals(
                        x.Name,
                        searchName,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var candidates = exactMatches.Count > 0
                    ? exactMatches
                    : results;

                int? selectedId = null;

                // Use the folder's release year when it identifies one show.
                string folderName = Path.GetFileName(
                    GetShowFolder(mediaFilePath));

                Match yearMatch = Regex.Match(
                    folderName ?? "",
                    @"\b(19|20)\d{2}\b");

                if (!forceSelection && yearMatch.Success)
                {
                    var yearMatches = candidates
                        .Where(x => x.Year == yearMatch.Value)
                        .ToList();

                    if (yearMatches.Count == 1)
                        selectedId = yearMatches[0].Id;
                }

                // Only prompt when we cannot automatically identify it.
                if (!selectedId.HasValue)
                {
                    if (candidates.Count == 1 && !forceSelection)
                    {
                        selectedId = candidates[0].Id;
                    }
                    else
                    {
                        selectedId = ShowSelectionDialog(
                            owner,
                            candidates,
                            darkMode);
                    }
                }

                if (!selectedId.HasValue)
                    return null;

                lock (FileLock)
                {
                    _matches[key] = selectedId.Value;
                }

                SaveMatches(rootFolder);

                return selectedId.Value;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"TVMaze matching failed: {ex.Message}");

                return GetSavedId(rootFolder, mediaFilePath);
            }
        }

        private static int? ShowSelectionDialog(

            Control owner,
            List<(int Id, string Name, string Year)> candidates,
            bool darkMode)
        {
            if (owner.InvokeRequired)
            {
                return (int?)owner.Invoke(new Func<int?>(
                    () => ShowSelectionDialog(
                        owner,
                        candidates,
                        darkMode)));
            }

            using Form dialog = new()
            {

                Text = "Select TVMaze Series",
                Width = 420,
                Height = 260,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = darkMode
                    ? Color.FromArgb(35, 35, 35)
                    : SystemColors.Control,
                ForeColor = darkMode
                    ? Color.White
                    : Color.Black
            };

            dialog.HandleCreated += (_, _) => ApplyTitleBarDarkMode(dialog.Handle, darkMode);
            if (dialog.IsHandleCreated)
                ApplyTitleBarDarkMode(dialog.Handle, darkMode);



            Label label = new()
            {
                Text = "Which TV series do you have?",
                Dock = DockStyle.Top,
                Height = 45,
                Padding = new Padding(12),
                TextAlign = ContentAlignment.MiddleLeft
            };

            ListBox list = new()
            {
                Dock = DockStyle.Fill,
                BackColor = darkMode
                    ? Color.FromArgb(45, 45, 45)
                    : Color.White,
                ForeColor = darkMode ? Color.White : Color.Black
            };

            foreach (var candidate in candidates)
            {
                list.Items.Add(
                    $"{candidate.Name} ({candidate.Year})");
            }

            if (list.Items.Count > 0)
                list.SelectedIndex = 0;

            Button btnOK = new()
            {
                Text = "Use Selected",
                Width = 120,
                DialogResult = DialogResult.OK
            };

            Button btnCancel = new()
            {
                Text = "Cancel",
                Width = 90,
                DialogResult = DialogResult.Cancel
            };

            FlowLayoutPanel buttons = new()
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8)
            };

            buttons.Controls.Add(btnCancel);
            buttons.Controls.Add(btnOK);

            dialog.Controls.Add(list);
            dialog.Controls.Add(label);
            dialog.Controls.Add(buttons);

            dialog.AcceptButton = btnOK;
            dialog.CancelButton = btnCancel;

            if (dialog.ShowDialog(owner.FindForm()) != DialogResult.OK)
                return null;

            if (list.SelectedIndex < 0)
                return null;

            return candidates[list.SelectedIndex].Id;
        }
    }
}