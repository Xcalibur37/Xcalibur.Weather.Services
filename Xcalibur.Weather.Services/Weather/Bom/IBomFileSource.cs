namespace Xcalibur.Weather.Services.Weather.Bom
{
    /// <summary>
    /// Provides access to the Bureau of Meteorology's public product files.
    /// </summary>
    public interface IBomFileSource
    {
        /// <summary>
        /// Lists the available product file names.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns>The file names.</returns>
        Task<IReadOnlyList<string>> ListFilesAsync(CancellationToken token);

        /// <summary>
        /// Downloads a product file.
        /// </summary>
        /// <param name="fileName">The file name.</param>
        /// <param name="token">The token.</param>
        /// <returns>The file content, positioned at the start.</returns>
        Task<Stream> DownloadAsync(string fileName, CancellationToken token);
    }
}
