namespace Xcalibur.Weather.Services.Weather.Bom
{
    /// <summary>
    /// Provides the Bureau of Meteorology's warning area boundaries (zipped shapefiles).
    /// </summary>
    public interface IBomBoundarySource
    {
        /// <summary>
        /// Opens a boundary product.
        /// </summary>
        /// <param name="productCode">The product code (e.g., "IDM00001").</param>
        /// <param name="token">The token.</param>
        /// <returns>The zip content, or null if it is not available yet.</returns>
        Task<Stream?> OpenAsync(string productCode, CancellationToken token);
    }
}
