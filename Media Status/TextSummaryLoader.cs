using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MediaControlApp
{
    public sealed class SummaryResult
    {
        public string Summary { get; init; }
        public double? Rating { get; init; }
        public string Source { get; init; }
    }

    public static class TextSummaryLoader
    {
        private static readonly string[] SummaryFileNames =
        {
            "summary.txt",
            "overview.txt",
            "plot.txt",
            "synopsis.txt"
        };

        public static string GetMasterSummaryCacheDir(string rootFolder, bool createIfMissing = false)
        {
            string baseDir = string.IsNullOrWhiteSpace(rootFolder)
                ? AppDomain.CurrentDomain.BaseDirectory
                : rootFolder;

            string cacheDir = Path.Combine(baseDir, "SummaryCache");
            if (createIfMissing)
                Directory.CreateDirectory(cacheDir);

            return cacheDir;
        }

        public static string GetFilmCacheFilePath(string rootFolder, string targetDirOrFile, string rawTitle, string year = null)
        {
            return BuildFilmCacheFilePath(rootFolder, targetDirOrFile, rawTitle, year);
        }

        public static string GetTvCacheFilePath(string rootFolder, string targetDirOrFile, string showName, int season, int episode)
        {
            return BuildTvCacheFilePath(rootFolder, targetDirOrFile, showName, season, episode);
        }

        private static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "Unknown";

            string cleaned = string.Join("_", raw.Trim().Split(Path.GetInvalidFileNameChars()));
            cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? "Unknown" : cleaned;
        }

        private static string ResolveGroupFolderName(string targetDirOrFile, string rawTitle, string prefix)
        {
            string cleanTitle = PosterManager.CleanTitle(rawTitle);
            if (!string.IsNullOrWhiteSpace(cleanTitle))
                return SanitizeName(cleanTitle);

            if (!string.IsNullOrWhiteSpace(targetDirOrFile))
            {
                try
                {
                    string dir = File.Exists(targetDirOrFile)
                        ? Path.GetDirectoryName(targetDirOrFile)
                        : targetDirOrFile;

                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        var dirInfo = new DirectoryInfo(dir);
                        if (dirInfo.Name.StartsWith("Season ", StringComparison.OrdinalIgnoreCase) ||
                            Regex.IsMatch(dirInfo.Name, @"(?i)^S\d+$"))
                        {
                            if (dirInfo.Parent != null && !string.IsNullOrWhiteSpace(dirInfo.Parent.Name))
                                return SanitizeName(dirInfo.Parent.Name);
                        }
                        else if (!string.IsNullOrWhiteSpace(dirInfo.Name) &&
                                 !dirInfo.Name.Equals("Films", StringComparison.OrdinalIgnoreCase) &&
                                 !dirInfo.Name.Equals("Film", StringComparison.OrdinalIgnoreCase))
                        {
                            return SanitizeName(dirInfo.Name);
                        }
                    }
                }
                catch { }
            }

            return string.Equals(prefix, "film", StringComparison.OrdinalIgnoreCase)
                ? "Unknown Film"
                : "Unknown Show";
        }

        private static string BuildTvCacheFilePath(string rootFolder, string targetDirOrFile, string showName, int season, int episode)
        {
            string groupFolder = ResolveGroupFolderName(targetDirOrFile, showName, "tv");
            string showCacheDir = Path.Combine(GetMasterSummaryCacheDir(rootFolder, createIfMissing: false), groupFolder);

            string fileName = $"S{season:D2}E{episode:D2}.txt";
            return Path.Combine(showCacheDir, fileName);
        }

        private static string BuildFilmCacheFilePath(string rootFolder, string targetDirOrFile, string rawTitle, string year = null)
        {
            string groupFolder = ResolveGroupFolderName(targetDirOrFile, rawTitle, "film");
            string filmCacheDir = Path.Combine(GetMasterSummaryCacheDir(rootFolder, createIfMissing: false), groupFolder);

            string cleanTitle = PosterManager.CleanTitle(rawTitle);
            string baseName = string.IsNullOrWhiteSpace(cleanTitle) ? "summary" : SanitizeName(cleanTitle);
            if (!string.IsNullOrWhiteSpace(year) && Regex.IsMatch(year.Trim(), @"^(19|20)\d{2}$"))
            {
                baseName = $"{baseName} ({year.Trim()})";
            }

            return Path.Combine(filmCacheDir, baseName + ".txt");
        }

        private static async Task WriteCacheFileAsync(string cachedPath, string content, CancellationToken cancellationToken)
        {
            string cacheDir = Path.GetDirectoryName(cachedPath);
            if (!string.IsNullOrWhiteSpace(cacheDir))
                Directory.CreateDirectory(cacheDir);

            await File.WriteAllTextAsync(cachedPath, content, new UTF8Encoding(false), cancellationToken);
        }

        private static string NormalizeText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            string normalized = text.Replace("\r\n", "\n").Replace("\r", "\n");
            normalized = Regex.Replace(normalized, @"<.*?>", string.Empty);
            return normalized.Trim();
        }

        private static string FormatCacheContent(string summary, double? rating, string source = null)
        {
            string cleanSummary = NormalizeText(summary);
            if (string.IsNullOrWhiteSpace(cleanSummary))
                return string.Empty;

            var headerLines = new System.Collections.Generic.List<string>();

            if (rating.HasValue)
            {
                string formattedRating = rating.Value.ToString("0.0", CultureInfo.InvariantCulture);
                headerLines.Add($"Rating: {formattedRating}/10");
            }

            if (!string.IsNullOrWhiteSpace(source))
            {
                headerLines.Add($"Source: {source.Trim()}");
            }

            return headerLines.Count > 0
                ? $"{string.Join("\n", headerLines)}\n\n{cleanSummary}"
                : cleanSummary;
        }

        private static (string CleanSummary, double? Rating, string Source) ExtractRatingAndSummary(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText))
                return (string.Empty, null, null);

            string normalized = rawText.Replace("\r\n", "\n").Replace("\r", "\n").TrimStart();
            string[] lines = normalized.Split('\n');

            double? parsedRating = null;
            string parsedSource = null;
            int startIndex = 0;

            while (startIndex < lines.Length && startIndex < 3)
            {
                string line = lines[startIndex].Trim();

                if (string.IsNullOrWhiteSpace(line))
                {
                    startIndex++;
                    continue;
                }

                var ratingMatch = Regex.Match(
                    line,
                    @"^(?:★?\s*Rating\s*:\s*)?(\d+(?:\.\d+)?)\s*/\s*10\s*$|^(?:★?\s*Rating\s*:\s*)(\d+(?:\.\d+)?)\s*$",
                    RegexOptions.IgnoreCase);

                if (ratingMatch.Success)
                {
                    string rawNumber = ratingMatch.Groups[1].Success ? ratingMatch.Groups[1].Value : ratingMatch.Groups[2].Value;
                    if (double.TryParse(
                        rawNumber,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double value))
                    {
                        parsedRating = value;
                        startIndex++;
                        continue;
                    }
                }

                var sourceMatch = Regex.Match(
                    line,
                    @"^Source\s*:\s*(.+?)\s*$",
                    RegexOptions.IgnoreCase);

                if (sourceMatch.Success)
                {
                    parsedSource = sourceMatch.Groups[1].Value.Trim();
                    startIndex++;
                    continue;
                }

                break;
            }

            string remainingText = string.Join("\n", lines.Skip(startIndex));
            return (NormalizeText(remainingText), parsedRating, parsedSource);
        }

        /// <summary>
        /// Looks for a local sidecar summary file beside the media or walking up parent folders.
        /// </summary>
        public static string FindLocalSummaryFile(string targetDirOrFile, string rawTitle = null, int season = 0, int episode = 0)
        {
            if (string.IsNullOrEmpty(targetDirOrFile))
                return null;

            string targetDir = targetDirOrFile;
            try
            {
                if (File.Exists(targetDirOrFile))
                {
                    targetDir = Path.GetDirectoryName(targetDirOrFile);
                }
                else if (!Directory.Exists(targetDirOrFile))
                {
                    string parent = Path.GetDirectoryName(targetDirOrFile);
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                        targetDir = parent;
                }
            }
            catch { }

            if (string.IsNullOrEmpty(targetDir) || !Directory.Exists(targetDir))
                return null;

            string cleanTitle = PosterManager.CleanTitle(rawTitle);
            string safeTitle = string.IsNullOrWhiteSpace(cleanTitle)
                ? null
                : SanitizeName(cleanTitle);

            string epCode = (season > 0 && episode > 0) ? $"S{season:D2}E{episode:D2}" : null;

            DirectoryInfo currentDir = new DirectoryInfo(targetDir);
            for (int i = 0; i < 6 && currentDir != null; i++)
            {
                try
                {
                    if (!string.IsNullOrEmpty(epCode))
                    {
                        string[] epCandidates =
                        {
                            Path.Combine(currentDir.FullName, $"{epCode}.summary.txt"),
                            Path.Combine(currentDir.FullName, $"{epCode}.txt")
                        };

                        foreach (var candidate in epCandidates)
                        {
                            if (File.Exists(candidate)) return candidate;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(rawTitle))
                    {
                        string exactTitleTxt = Path.Combine(currentDir.FullName, SanitizeName(rawTitle) + ".txt");
                        if (File.Exists(exactTitleTxt)) return exactTitleTxt;
                    }

                    if (!string.IsNullOrWhiteSpace(safeTitle))
                    {
                        string[] titleCandidates =
                        {
                            Path.Combine(currentDir.FullName, safeTitle + ".txt"),
                            Path.Combine(currentDir.FullName, safeTitle + ".summary.txt")
                        };

                        foreach (var candidate in titleCandidates)
                        {
                            if (File.Exists(candidate)) return candidate;
                        }
                    }

                    foreach (var name in SummaryFileNames)
                    {
                        string candidate = Path.Combine(currentDir.FullName, name);
                        if (File.Exists(candidate)) return candidate;
                    }

                    currentDir = currentDir.Parent;
                }
                catch { break; }
            }

            return null;
        }

        /// <summary>
        /// Saves or updates a custom film summary file beside the target folder and clears stale cached summaries.
        /// </summary>
        public static void SaveCustomFilmSummary(string targetFolder, string rootFolder, string rawTitle, string summaryText, string year = null)
        {
            if (string.IsNullOrWhiteSpace(targetFolder))
                throw new ArgumentException("Target folder is required.", nameof(targetFolder));

            Directory.CreateDirectory(targetFolder);
            string sidecarPath = Path.Combine(targetFolder, "summary.txt");
            File.WriteAllText(sidecarPath, NormalizeText(summaryText), new UTF8Encoding(false));

            string cachedPath = BuildFilmCacheFilePath(rootFolder, targetFolder, rawTitle, year);
            if (File.Exists(cachedPath))
            {
                try { File.Delete(cachedPath); } catch { }
            }
        }

        /// <summary>
        /// Saves or updates a custom TV episode summary file in the show folder and clears stale cached summaries.
        /// </summary>
        public static void SaveCustomTvEpisodeSummary(
            string targetFolder,
            string rootFolder,
            string showName,
            int season,
            int episode,
            string summaryText)
        {
            if (string.IsNullOrWhiteSpace(targetFolder))
                throw new ArgumentException("Target folder is required.", nameof(targetFolder));

            Directory.CreateDirectory(targetFolder);
            string sidecarPath = Path.Combine(targetFolder, $"S{season:D2}E{episode:D2}.summary.txt");
            File.WriteAllText(sidecarPath, NormalizeText(summaryText), new UTF8Encoding(false));

            string cachedPath = BuildTvCacheFilePath(rootFolder, targetFolder, showName, season, episode);
            if (File.Exists(cachedPath))
            {
                try { File.Delete(cachedPath); } catch { }
            }
        }

        /// <summary>
        /// Resolves a film summary: Local sidecar -> SummaryCache/<FilmFolder> -> TMDb API.
        /// </summary>
        public static async Task<SummaryResult> ResolveFilmSummaryAsync(
            string targetDirOrFile,
            string rawTitle,
            string year,
            string rootFolder,
            string tmdbApiKey,
            bool disableApis = false,
            CancellationToken cancellationToken = default)
        {
            string localFile = FindLocalSummaryFile(targetDirOrFile, rawTitle);
            if (!string.IsNullOrEmpty(localFile))
            {
                string rawLocalText = await File.ReadAllTextAsync(localFile, Encoding.UTF8, cancellationToken);
                var (cleanSummary, parsedRating, _) = ExtractRatingAndSummary(rawLocalText);

                if (!string.IsNullOrWhiteSpace(cleanSummary))
                {
                    return new SummaryResult
                    {
                        Summary = cleanSummary,
                        Rating = parsedRating,
                        Source = "Custom File"
                    };
                }
            }

            string cachedPath = BuildFilmCacheFilePath(rootFolder, targetDirOrFile, rawTitle, year);
            if (File.Exists(cachedPath))
            {
                try
                {
                    string rawCachedText = await File.ReadAllTextAsync(cachedPath, Encoding.UTF8, cancellationToken);
                    var (cachedSummary, cachedRating, cachedSource) = ExtractRatingAndSummary(rawCachedText);
                    if (!string.IsNullOrWhiteSpace(cachedSummary))
                    {
                        return new SummaryResult
                        {
                            Summary = cachedSummary,
                            Rating = cachedRating,
                            Source = string.IsNullOrWhiteSpace(cachedSource) ? "Cache" : cachedSource
                        };
                    }
                }
                catch { }
            }

            if (disableApis)
            {
                return new SummaryResult
                {
                    Summary = null,
                    Rating = null,
                    Source = "APIs Disabled"
                };
            }

            if (string.IsNullOrWhiteSpace(tmdbApiKey))
            {
                return new SummaryResult
                {
                    Summary = null,
                    Rating = null,
                    Source = "No API Key"
                };
            }

            string searchTitle = PosterManager.CleanTitle(rawTitle);
            if (string.IsNullOrWhiteSpace(searchTitle))
                return null;

            string yearParam = !string.IsNullOrWhiteSpace(year) && Regex.IsMatch(year.Trim(), @"^(19|20)\d{2}$")
                ? "&year=" + year.Trim()
                : string.Empty;

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MediaControlApp/1.0");

            string tmdbHost = "https://api." + "themoviedb.org";
            string tmdbPath = "/3/search/movie";
            string url = $"{tmdbHost}{tmdbPath}?api_key={Uri.EscapeDataString(tmdbApiKey.Trim())}&query={Uri.EscapeDataString(searchTitle)}{yearParam}";

            HttpResponseMessage response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            string jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(jsonResponse);

            if (!doc.RootElement.TryGetProperty("results", out var resultsArr) || resultsArr.GetArrayLength() == 0)
                return null;

            var firstMatch = resultsArr[0];
            string overview = firstMatch.TryGetProperty("overview", out var plotProp) && plotProp.ValueKind == JsonValueKind.String
                ? NormalizeText(plotProp.GetString())
                : null;

            double? rating = firstMatch.TryGetProperty("vote_average", out var ratProp) && ratProp.ValueKind == JsonValueKind.Number
                ? ratProp.GetDouble()
                : null;

            if (!string.IsNullOrWhiteSpace(overview))
            {
                try
                {
                    string cacheContent = FormatCacheContent(overview, rating, "TMDb");
                    await WriteCacheFileAsync(cachedPath, cacheContent, cancellationToken);
                }
                catch { }
            }

            return new SummaryResult
            {
                Summary = overview,
                Rating = rating,
                Source = "TMDb"
            };
        }

        /// <summary>
        /// Resolves a TV episode summary: Local sidecar -> SummaryCache/<ShowFolder>/SXXEYY.txt -> TVMaze API.
        /// </summary>
        public static async Task<SummaryResult> ResolveTvEpisodeSummaryAsync(
            string targetDirOrFile,
            string showName,
            int season,
            int episode,
            string rootFolder,
            bool disableApis = false,
            CancellationToken cancellationToken = default,
            int? tvMazeShowId = null)
        {
            // 1. Always prefer user-provided summaries beside the media.
            string localFile = FindLocalSummaryFile(targetDirOrFile, showName, season, episode);
            if (!string.IsNullOrEmpty(localFile))
            {
                string rawLocalText = await File.ReadAllTextAsync(localFile, Encoding.UTF8, cancellationToken);
                var (cleanSummary, parsedRating, _) = ExtractRatingAndSummary(rawLocalText);

                if (!string.IsNullOrWhiteSpace(cleanSummary))
                {
                    return new SummaryResult
                    {
                        Summary = cleanSummary,
                        Rating = parsedRating,
                        Source = "Custom File"
                    };
                }
            }

            // 2. Use a separate online cache per TVMaze show ID.
            // Your original, manually managed SXXEYY cache is preserved on disk.
            string cachedPath = BuildTvCacheFilePath(rootFolder, targetDirOrFile, showName, season, episode);
            if (tvMazeShowId.HasValue)
            {
                cachedPath = Path.Combine(
                    Path.GetDirectoryName(cachedPath)!,
                    "TVMaze_" + tvMazeShowId.Value,
                    Path.GetFileName(cachedPath));
            }

            if (File.Exists(cachedPath))
            {
                try
                {
                    string rawCachedText = await File.ReadAllTextAsync(cachedPath, Encoding.UTF8, cancellationToken);
                    var (cachedSummary, cachedRating, cachedSource) = ExtractRatingAndSummary(rawCachedText);
                    if (!string.IsNullOrWhiteSpace(cachedSummary))
                    {
                        return new SummaryResult
                        {
                            Summary = cachedSummary,
                            Rating = cachedRating,
                            Source = string.IsNullOrWhiteSpace(cachedSource) ? "Cache" : cachedSource
                        };
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }

            if (disableApis)
            {
                return new SummaryResult
                {
                    Summary = null,
                    Rating = null,
                    Source = "APIs Disabled"
                };
            }

            string searchShow = PosterManager.CleanTitle(showName);
            if (string.IsNullOrWhiteSpace(searchShow) && !tvMazeShowId.HasValue)
                return null;

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MediaControlApp/1.0");

            // ID-specific endpoint returns a JSON array; single-search embeds an array.
            string searchUrl = tvMazeShowId.HasValue
                ? $"https://api.tvmaze.com/shows/{tvMazeShowId.Value}/episodes"
                : $"https://api.tvmaze.com/singlesearch/shows?q={Uri.EscapeDataString(searchShow)}&embed=episodes";

            using HttpResponseMessage response = await client.GetAsync(searchUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            string jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(jsonResponse);

            JsonElement episodesArray;
            if (tvMazeShowId.HasValue)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    return null;
                episodesArray = doc.RootElement;
            }
            else
            {
                if (!doc.RootElement.TryGetProperty("_embedded", out var embedded) ||
                    !embedded.TryGetProperty("episodes", out episodesArray) ||
                    episodesArray.ValueKind != JsonValueKind.Array)
                    return null;
            }

            foreach (var epElem in episodesArray.EnumerateArray())
            {
                if (!epElem.TryGetProperty("season", out var sProp) ||
                    sProp.ValueKind != JsonValueKind.Number ||
                    !epElem.TryGetProperty("number", out var nProp) ||
                    nProp.ValueKind != JsonValueKind.Number)
                    continue;

                if (sProp.GetInt32() == season && nProp.GetInt32() == episode)
                {
                    string summary = epElem.TryGetProperty("summary", out var sumProp) &&
                                     sumProp.ValueKind == JsonValueKind.String
                        ? NormalizeText(sumProp.GetString())
                        : null;

                    double? rating = epElem.TryGetProperty("rating", out var ratObj) &&
                                     ratObj.ValueKind == JsonValueKind.Object &&
                                     ratObj.TryGetProperty("average", out var avgProp) &&
                                     avgProp.ValueKind == JsonValueKind.Number
                        ? avgProp.GetDouble()
                        : null;

                    if (!string.IsNullOrWhiteSpace(summary))
                    {
                        try
                        {
                            string cacheContent = FormatCacheContent(summary, rating, "TVMaze");
                            await WriteCacheFileAsync(cachedPath, cacheContent, cancellationToken);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch { }
                    }

                    return new SummaryResult
                    {
                        Summary = summary,
                        Rating = rating,
                        Source = "TVMaze"
                    };
                }
            }

            return null;
        }
    }
}