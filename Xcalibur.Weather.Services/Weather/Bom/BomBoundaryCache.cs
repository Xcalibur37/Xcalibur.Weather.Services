using System.Collections.Concurrent;
using System.IO.Compression;

namespace Xcalibur.Weather.Services.Weather.Bom
{
    /// <summary>
    /// Downloads boundary files from the Bureau of Meteorology once and keeps them on this machine. BOM's terms
    /// do not allow supplying its data to others, so the files are not shipped with the library.
    /// </summary>
    public sealed class BomBoundaryCache : IBomBoundarySource
    {
        private static readonly TimeSpan MaximumAge = TimeSpan.FromDays(30);
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(3);
        private static readonly ConcurrentDictionary<string, Lazy<Task>> Downloads = new(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, bool> CleanedDirectories = new(StringComparer.Ordinal);

        private readonly IBomFileSource _source;
        private readonly string _directory;
        private readonly TimeSpan _maximumWait;

        /// <summary>
        /// Raised when a boundary file that a request stopped waiting for has been downloaded, so warnings left
        /// out of that request can now be fetched.
        /// </summary>
        public static event EventHandler? LateDownloadCompleted;

        /// <summary>
        /// Initializes a new instance of the <see cref="BomBoundaryCache"/> class.
        /// </summary>
        /// <param name="source">The source of the boundary files; BOM's FTP service when omitted.</param>
        /// <param name="directory">The cache directory; under the local application data folder when omitted.</param>
        /// <param name="maximumWait">How long a caller waits for a first download before going on without it.</param>
        public BomBoundaryCache(IBomFileSource? source = null, string? directory = null, TimeSpan? maximumWait = null)
        {
            _source = source ?? new BomFtpFileSource(ServiceUrls.WeatherAlerts.BomBoundariesUrl);
            _directory = directory ?? GetDefaultDirectory();
            _maximumWait = maximumWait ?? TimeSpan.FromSeconds(10);
            if (CleanedDirectories.TryAdd(_directory, true)) DeleteAbandonedDownloads(_directory);
        }

        /// <inheritdoc />
        public async Task<Stream?> OpenAsync(string productCode, CancellationToken token)
        {
            var path = Path.Combine(_directory, $"{productCode}.zip");
            var cached = File.Exists(path);

            // If the file is cached and not too old, return it immediately; otherwise start a download in the background
            if (cached && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) <= MaximumAge)
                return File.Exists(path)
                    ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)
                    : null;

            // The download outlives the request so that a slow one is ready for the next refresh
            var download = Downloads.GetOrAdd(path,
                key => new Lazy<Task>(() => Task.Run(() => DownloadAsync($"{productCode}.zip", key), token))).Value;

            // If the file is cached, return it immediately; otherwise wait for the download to complete or time out
            if (cached)
            {
                return File.Exists(path)
                    ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)
                    : null;
            }

            // If the file is not cached, wait for the download to complete or time out; if it times out, return null
            try
            {
                await download.WaitAsync(_maximumWait, token);
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
            {
                _ = download.ContinueWith(_ => LateDownloadCompleted?.Invoke(null, EventArgs.Empty),
                    CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
                if (ex is OperationCanceledException) throw;
                return null;
            }

            return File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
        }

        /// <summary>
        /// Downloads a boundary file to the cache directory, replacing any existing file. If the download is
        /// </summary>
        /// <param name="fileName">Name of the file.</param>
        /// <param name="path">The path.</param>
        private async Task DownloadAsync(string fileName, string path)
        {
            var partial = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using var timeout = new CancellationTokenSource(DownloadTimeout);
                Directory.CreateDirectory(_directory);
                await using (var content = await _source.DownloadAsync(fileName, timeout.Token))
                await using (var file = File.Create(partial))
                {
                    await content.CopyToAsync(file, timeout.Token);
                }

                // A dropped FTP connection can end without an error; a truncated zip cannot be opened
                await using (var archive = await ZipFile.OpenReadAsync(partial, timeout.Token))
                {
                    _ = archive.Entries.Count;
                }
                File.Move(partial, path, true);
            }
            finally
            {
                Downloads.TryRemove(path, out _);
                if (File.Exists(partial)) File.Delete(partial);
            }
        }

        /// <summary>
        /// Partial files are left behind when the app is closed or crashes during a download.
        /// </summary>
        /// <param name="directory">The directory.</param>
        private static void DeleteAbandonedDownloads(string directory)
        {
            if (!Directory.Exists(directory)) return;

            // Delete partial files that are older than the timeout; a newer one may still be downloading in another instance of the app
            foreach (var partial in Directory.GetFiles(directory, "*.zip.*.tmp"))
            {
                try
                {
                    // A newer one may still be downloading in another instance of the app
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(partial) > DownloadTimeout) File.Delete(partial);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Left for a later start
                }
            }
        }

        /// <summary>
        /// %LOCALAPPDATA% on Windows, ~/.local/share on Linux, ~/Library/Application Support on macOS.
        /// </summary>
        /// <returns></returns>
        private static string GetDefaultDirectory()
        {
            // Without DoNotVerify, a folder that does not exist yet (common on Linux) is reported as empty
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);

            // If the folder is not available, fall back to the temporary folder; this is common on Linux when running as root
            if (string.IsNullOrEmpty(root))
            {
                return Path.Combine(Path.GetTempPath(), "Xcalibur.Weather", "BomBoundaries");
            }

            // If the folder is available, try to create the cache folder under it; if that fails, fall back to the temporary folder
            try
            {
                return Directory.CreateDirectory(Path.Combine(root, "Xcalibur.Weather", "BomBoundaries")).FullName;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Accounts without a writable home folder fall back to the temporary folder
            }
            return Path.Combine(Path.GetTempPath(), "Xcalibur.Weather", "BomBoundaries");
        }
    }
}
