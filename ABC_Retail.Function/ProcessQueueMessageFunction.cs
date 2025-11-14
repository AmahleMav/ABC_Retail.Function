using System;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Azure;
using Azure.Data.Tables;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace ABC_Retail.Function
{
    public class ProcessQueueMessageFunction
    {
        private readonly TableServiceClient _tableService;
        private readonly ILogger _logger;

        public ProcessQueueMessageFunction(TableServiceClient tableServiceClient, ILoggerFactory loggerFactory)
        {
            _tableService = tableServiceClient ?? throw new ArgumentNullException(nameof(tableServiceClient));
            _logger = loggerFactory.CreateLogger<ProcessQueueMessageFunction>();
        }

        [Function("ProcessQueueMessageFunction")]
        public async Task Run([QueueTrigger("orderprocessingqueue", Connection = "AzureStorage")] string encodedMessage, FunctionContext context)
        {
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(encodedMessage));
                _logger.LogInformation("Processing queue message: {msg}", json);

                var tableClient = _tableService.GetTableClient("QueueProcessingLog");
                await tableClient.CreateIfNotExistsAsync();

                var entity = new TableEntity("Queue", Guid.NewGuid().ToString())
                {
                    { "Payload", json },
                    { "ProcessedAt", DateTime.UtcNow }
                };
                await tableClient.AddEntityAsync(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process queue message.");
                throw; // let Functions host handle retry policy
            }
        }
    }
}
