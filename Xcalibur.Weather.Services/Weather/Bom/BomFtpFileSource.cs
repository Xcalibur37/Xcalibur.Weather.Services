using System.Net;

namespace Xcalibur.Weather.Services.Weather.Bom
{
    /// <summary>
    /// Reads products from the Bureau of Meteorology's anonymous FTP service, its supported channel
    /// for automated access (the website and app API reject automated requests).
    /// </summary>
    public sealed class BomFtpFileSource : IBomFileSource
    {
        private readonly string _directoryUrl;

        /// <summary>
        /// Initializes a new instance of the <see cref="BomFtpFileSource"/> class.
        /// </summary>
        /// <param name="directoryUrl">The FTP directory, ending in "/"; the warning products when omitted.</param>
        public BomFtpFileSource(string directoryUrl = ServiceUrls.WeatherAlerts.BomAlertsUrl)
        {
            _directoryUrl = directoryUrl;
        }

        /// <inheritdoc />
        public async Task<IReadOnlyList<string>> ListFilesAsync(CancellationToken token)
        {
            await using var content = await RequestAsync(_directoryUrl,
                WebRequestMethods.Ftp.ListDirectory, token);
            using var reader = new StreamReader(content);

            var files = new List<string>();
            while (await reader.ReadLineAsync(token) is { } line)
            {
                files.Add(line[(line.LastIndexOf('/') + 1)..]);
            }
            return files;
        }

        /// <inheritdoc />
        public Task<Stream> DownloadAsync(string fileName, CancellationToken token) =>
            RequestAsync(_directoryUrl + fileName, WebRequestMethods.Ftp.DownloadFile, token);

        private static async Task<Stream> RequestAsync(string url, string method, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            // HttpClient does not support FTP
#pragma warning disable SYSLIB0014
            var request = (FtpWebRequest)WebRequest.Create(url);
#pragma warning restore SYSLIB0014
            request.Method = method;
            await using var registration = token.Register(request.Abort);

            try
            {
                using var response = await request.GetResponseAsync();
                await using var stream = response.GetResponseStream();
                var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, token);
                buffer.Position = 0;
                return buffer;
            }
            catch (Exception ex) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException("The BOM FTP request was cancelled.", ex, token);
            }
        }
    }
}
