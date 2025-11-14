using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Azure.Storage.Queues;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace ABC_Retail.Function
{
    public class EnqueueMessageFunction
    {
        private readonly QueueServiceClient _queueService;
        private readonly ILogger _logger;

        public EnqueueMessageFunction(QueueServiceClient queueServiceClient, ILoggerFactory loggerFactory)
        {
            _queueService = queueServiceClient ?? throw new ArgumentNullException(nameof(queueServiceClient));
            _logger = loggerFactory.CreateLogger<EnqueueMessageFunction>();
        }

        [Function("EnqueueMessageFunction")]
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Function, "post", Route = "queues/enqueue")] HttpRequestData req)
        {
            var body = await new StreamReader(req.Body).ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(body))
            {
                var bad = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
                await bad.WriteStringAsync("Request body required.");
                return bad;
            }

            try
            {
                var json = JsonDocument.Parse(body).RootElement.GetRawText();
                var queueClient = _queueService.GetQueueClient("orderprocessingqueue");
                await queueClient.CreateIfNotExistsAsync();

                var encoded = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
                await queueClient.SendMessageAsync(encoded);

                var resp = req.CreateResponse(System.Net.HttpStatusCode.Accepted);
                await resp.WriteStringAsync(JsonSerializer.Serialize(new { ok = true }));
                return resp;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to enqueue message.");
                var err = req.CreateResponse(System.Net.HttpStatusCode.InternalServerError);
                await err.WriteStringAsync("Failed to enqueue message.");
                return err;
            }
        }
    }
}
