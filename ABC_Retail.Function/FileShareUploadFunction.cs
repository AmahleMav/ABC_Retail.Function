using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Azure.Storage.Files.Shares;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace ABC_Retail.Function
{
    public class FileShareUploadFunction
    {
        private readonly ShareServiceClient _shareService;
        private readonly ILogger _logger;

        public FileShareUploadFunction(ShareServiceClient shareServiceClient, ILoggerFactory loggerFactory)
        {
            _shareService = shareServiceClient ?? throw new ArgumentNullException(nameof(shareServiceClient));
            _logger = loggerFactory.CreateLogger<FileShareUploadFunction>();
        }

        [Function("FileShareUploadFunction")]
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Function, "post", Route = "files/upload")] HttpRequestData req)
        {
            var contentType = req.Headers.GetValues("Content-Type").FirstOrDefault() ?? string.Empty;
            var shareName = "contracts";
            var share = _shareService.GetShareClient(shareName);
            await share.CreateIfNotExistsAsync();

            if (contentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase))
            {
                var boundary = HeaderUtilities.RemoveQuotes(MediaTypeHeaderValue.Parse(contentType).Boundary).Value;
                var reader = new MultipartReader(boundary, req.Body);
                var section = await reader.ReadNextSectionAsync();
                while (section != null)
                {
                    var hasContentDispositionHeader = ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var contentDisposition);
                    if (hasContentDispositionHeader && contentDisposition.DispositionType.Equals("form-data") && !string.IsNullOrEmpty(contentDisposition.FileName.Value))
                    {
                        var fileName = contentDisposition.FileName.Value.Trim('"');
                        var fileClient = share.GetRootDirectoryClient().GetFileClient(fileName);

                        using var ms = new MemoryStream();
                        await section.Body.CopyToAsync(ms);
                        ms.Position = 0;

                        await fileClient.CreateAsync(ms.Length);
                        ms.Position = 0;
                        await fileClient.UploadRangeAsync(new Azure.HttpRange(0, ms.Length), ms);

                        var resp = req.CreateResponse(HttpStatusCode.Created);
                        await resp.WriteStringAsync(JsonSerializer.Serialize(new { ok = true, filePath = $"{shareName}/{fileName}" }));
                        return resp;
                    }
                    section = await reader.ReadNextSectionAsync();
                }

                var bad = req.CreateResponse(HttpStatusCode.BadRequest);
                await bad.WriteStringAsync("No file found in multipart payload.");
                return bad;
            }

            // JSON base64 fallback
            var body = await new StreamReader(req.Body).ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(body))
            {
                var bad = req.CreateResponse(HttpStatusCode.BadRequest);
                await bad.WriteStringAsync("Request body required.");
                return bad;
            }

            try
            {
                var doc = JsonDocument.Parse(body);
                var fileName = doc.RootElement.GetProperty("fileName").GetString() ?? Guid.NewGuid().ToString();
                var base64 = doc.RootElement.GetProperty("contentBase64").GetString() ?? string.Empty;
                var bytes = Convert.FromBase64String(base64);

                var fileClient = share.GetRootDirectoryClient().GetFileClient(fileName);
                using var ms = new MemoryStream(bytes);
                await fileClient.CreateAsync(ms.Length);
                ms.Position = 0;
                await fileClient.UploadRangeAsync(new Azure.HttpRange(0, ms.Length), ms);

                var resp = req.CreateResponse(HttpStatusCode.Created);
                await resp.WriteStringAsync(JsonSerializer.Serialize(new { ok = true, filePath = $"{shareName}/{fileName}" }));
                return resp;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to upload file to share.");
                var err = req.CreateResponse(HttpStatusCode.BadRequest);
                await err.WriteStringAsync("Invalid JSON or base64.");
                return err;
            }
        }
    }
}
