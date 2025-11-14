using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Azure;
using Azure.Data.Tables;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace ABC_Retail.Function
{
    public class TableInsertFunction
    {
        private readonly TableClient _tableClient;
        private readonly ILogger _logger;

        public TableInsertFunction(TableServiceClient tableServiceClient, ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<TableInsertFunction>();

            var tableClient = tableServiceClient ?? throw new ArgumentNullException(nameof(tableServiceClient));
            _tableClient = tableClient.GetTableClient("CustomerProfiles");
            _tableClient.CreateIfNotExists();
        }

        [Function("TableInsertFunction")]
        public async Task<HttpResponseData> RunAsync(
            [HttpTrigger(AuthorizationLevel.Function, "post", Route = "profiles")] HttpRequestData req)
        {
            var requestBody = await new StreamReader(req.Body).ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(requestBody))
            {
                var bad = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
                await bad.WriteStringAsync("Request body required.");
                return bad;
            }

            CustomerProfileEntity entity;
            try
            {
                entity = JsonSerializer.Deserialize<CustomerProfileEntity>(requestBody, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                if (entity == null)
                {
                    var bad = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
                    await bad.WriteStringAsync("Invalid JSON payload.");
                    return bad;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JSON deserialization failed.");
                var bad = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
                await bad.WriteStringAsync("Invalid JSON payload.");
                return bad;
            }

            if (string.IsNullOrWhiteSpace(entity.PartitionKey)) entity.PartitionKey = "Customer";
            if (string.IsNullOrWhiteSpace(entity.RowKey)) entity.RowKey = Guid.NewGuid().ToString();
            entity.CreatedDate = entity.CreatedDate == default ? DateTime.UtcNow : entity.CreatedDate;

            try
            {
                await _tableClient.AddEntityAsync(entity);
            }
            catch (RequestFailedException rfex) when (rfex.Status == 409)
            {
                await _tableClient.UpdateEntityAsync(entity, ETag.All);
            }

            var response = req.CreateResponse(System.Net.HttpStatusCode.Created);
            await response.WriteStringAsync(JsonSerializer.Serialize(new { ok = true, partition = entity.PartitionKey, row = entity.RowKey }));
            return response;
        }

        private class CustomerProfileEntity : ITableEntity
        {
            public string PartitionKey { get; set; } = "Customer";
            public string RowKey { get; set; } = Guid.NewGuid().ToString();
            public string Email { get; set; } = string.Empty;
            public string FirstName { get; set; } = string.Empty;
            public string LastName { get; set; } = string.Empty;
            public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

            public ETag ETag { get; set; }
            public DateTimeOffset? Timestamp { get; set; }
        }
    }
}
