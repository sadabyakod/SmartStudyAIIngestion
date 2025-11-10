using System.IO;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace StudyAIIngestion
{
    public class BlobTriggerFunction
    {
        private readonly ILogger _logger;

        public BlobTriggerFunction(ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<BlobTriggerFunction>();
        }

        [Function("BlobTriggerFunction")]
        public void Run([BlobTrigger("samples-workitems/{name}", Connection = "AzureWebJobsStorage")] Stream myBlob, string name)
        {
            _logger.LogInformation($"C# Blob trigger function processed blob\n Name:{name} \n Size: {myBlob.Length} Bytes");
            
            // Add your blob processing logic here
            // For example, read the blob content:
            using (var reader = new StreamReader(myBlob))
            {
                var content = reader.ReadToEnd();
                _logger.LogInformation($"Blob content preview: {content.Substring(0, Math.Min(100, content.Length))}...");
            }
        }
    }
}