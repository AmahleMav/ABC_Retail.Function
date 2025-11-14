using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace ABC_Retail.Function
{
    public class BlobUploadFunction
    {
        private readonly BlobServiceClient _blobService;
        private readonly ILogger _logger;

        public BlobUploadFunction(BlobServiceClient blobServiceClient, ILoggerFactory loggerFactory)
        {
            _blobService = blobServiceClient ?? throw new ArgumentNullException(nameof(blobServiceClient));
            _logger = loggerFactory.CreateLogger<BlobUploadFunction>();
        }

        [Function("BlobUploadFunction")]
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Function, "post", Route = "blobs/upload")] HttpRequestData req)
        {
            var contentType = req.Headers.GetValues("Content-Type").FirstOrDefault() ?? string.Empty;
            string containerName = "productimages";
            var container = _blobService.GetBlobContainerClient(containerName);
            await container.CreateIfNotExistsAsync(PublicAccessType.Blob);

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
                        var blobClient = container.GetBlobClient(fileName);
                        await blobClient.UploadAsync(section.Body, overwrite: true);

                        var resp = req.CreateResponse(HttpStatusCode.Created);
                        await resp.WriteStringAsync(JsonSerializer.Serialize(new { ok = true, blobUri = blobClient.Uri.ToString() }));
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
                var root = doc.RootElement;
                var fileName = root.GetProperty("fileName").GetString() ?? Guid.NewGuid().ToString();
                var base64 = root.GetProperty("contentBase64").GetString() ?? string.Empty;
                var bytes = Convert.FromBase64String(base64);

                var blobClient = container.GetBlobClient(fileName);
                using var ms = new MemoryStream(bytes);
                await blobClient.UploadAsync(ms, overwrite: true);

                var resp = req.CreateResponse(HttpStatusCode.Created);
                await resp.WriteStringAsync(JsonSerializer.Serialize(new { ok = true, blobUri = blobClient.Uri.ToString() }));
                return resp;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to upload blob.");
                var err = req.CreateResponse(HttpStatusCode.BadRequest);
                await err.WriteStringAsync("Invalid JSON or base64.");
                return err;
            }
        }
    }
}
