using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace StudyAIIngestion
{
    public class QueueTriggerFunction
    {
        private readonly ILogger _logger;

        public QueueTriggerFunction(ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<QueueTriggerFunction>();
        }

        [Function("QueueTriggerFunction")]
        public void Run([QueueTrigger("myqueue-items", Connection = "AzureWebJobsStorage")] string myQueueItem)
        {
            _logger.LogInformation($"C# Queue trigger function processed: {myQueueItem}");
            
            // Add your queue message processing logic here
            try
            {
                // Process the queue message
                _logger.LogInformation($"Processing queue item: {myQueueItem}");
                
                // Your business logic here
                
                _logger.LogInformation("Queue item processed successfully");
            }
            catch (System.Exception ex)
            {
                _logger.LogError($"Error processing queue item: {ex.Message}");
                throw; // Re-throw to move message to poison queue
            }
        }
    }
}