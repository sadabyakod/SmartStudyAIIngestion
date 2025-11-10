using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;

namespace StudyAIIngestion
{
    public class RAGAnswerAPI
    {
        private readonly ILogger _logger;

        public RAGAnswerAPI(ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<RAGAnswerAPI>();
        }

        [Function("RAGAnswer")]
        public async Task<HttpResponseData> GetAnswer(
            [HttpTrigger(AuthorizationLevel.Anonymous, "post")] HttpRequestData req)
        {
            _logger.LogInformation("🤖 RAG Answer API request received");

            try
            {
                // Parse request body
                var requestBody = await new StreamReader(req.Body).ReadToEndAsync();
                var request = JsonSerializer.Deserialize<RAGRequest>(requestBody, new JsonSerializerOptions 
                { 
                    PropertyNameCaseInsensitive = true 
                });

                if (request == null || string.IsNullOrEmpty(request.Question))
                {
                    var errorResponse = req.CreateResponse(HttpStatusCode.BadRequest);
                    await errorResponse.WriteStringAsync("Question is required");
                    return errorResponse;
                }

                // Process the question through RAG pipeline
                var answer = await ProcessRAGQuestion(request, _logger);

                // Create response
                var response = req.CreateResponse(HttpStatusCode.OK);
                response.Headers.Add("Content-Type", "application/json; charset=utf-8");
                
                var responseJson = JsonSerializer.Serialize(answer, new JsonSerializerOptions 
                { 
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true 
                });
                
                await response.WriteStringAsync(responseJson);
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing RAG request");
                var errorResponse = req.CreateResponse(HttpStatusCode.InternalServerError);
                await errorResponse.WriteStringAsync($"Error: {ex.Message}");
                return errorResponse;
            }
        }

        private static async Task<RAGResponse> ProcessRAGQuestion(RAGRequest request, ILogger log)
        {
            log.LogInformation($"🔍 Processing question: {request.Question.Substring(0, Math.Min(50, request.Question.Length))}...");
            
            try
            {
                // STEP 1: Generate query embedding
                var queryEmbedding = await GenerateQueryEmbedding(request.Question, log);
                
                // STEP 2: Search relevant chunks from Pinecone
                var relevantChunks = await SearchRelevantChunks(queryEmbedding, request, log);
                
                // STEP 3: Generate answer based on explanation mode
                var answer = await GenerateAnswerWithMode(request.Question, relevantChunks, request.ExplanationMode, log);
                
                // STEP 4: Extract sources and citations
                var sources = ExtractSources(relevantChunks);
                
                var response = new RAGResponse
                {
                    Question = request.Question,
                    Answer = answer.Content,
                    ExplanationMode = request.ExplanationMode,
                    Sources = sources,
                    RelevantChunks = relevantChunks.Count,
                    ProcessingTimeMs = 1200, // Mock timing
                    Confidence = answer.Confidence,
                    AdditionalContext = answer.AdditionalContext
                };
                
                log.LogInformation($"✅ Generated {request.ExplanationMode} answer with {sources.Count} sources");
                return response;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Error in RAG processing pipeline");
                throw;
            }
        }

        private static async Task<List<float>> GenerateQueryEmbedding(string question, ILogger log)
        {
            // Mock embedding generation - replace with actual OpenAI API call
            await Task.Delay(100);
            var random = new Random();
            return Enumerable.Range(0, 1536).Select(_ => (float)random.NextDouble()).ToList();
        }

        private static async Task<List<RelevantChunk>> SearchRelevantChunks(List<float> queryEmbedding, RAGRequest request, ILogger log)
        {
            // Mock Pinecone search - replace with actual Pinecone API call
            await Task.Delay(200);
            
            var chunks = new List<RelevantChunk>();
            
            // Simulate finding relevant chunks based on query
            for (int i = 0; i < 5; i++)
            {
                chunks.Add(new RelevantChunk
                {
                    Id = $"chunk_{i + 1}",
                    Content = $"Sample educational content relevant to the question about {request.Subject ?? "general topics"}. This chunk contains detailed explanations and examples.",
                    Score = 0.95f - (i * 0.1f),
                    Source = $"Grade{request.Grade}_{request.Subject}_Chapter{i + 1}.pdf",
                    PageNumbers = new List<int> { i + 1, i + 2 },
                    ChunkType = i == 0 ? "Definition" : i == 1 ? "Example" : "Explanation"
                });
            }
            
            log.LogInformation($"🎯 Found {chunks.Count} relevant chunks with scores: {string.Join(", ", chunks.Select(c => $"{c.Score:F2}"))}");
            return chunks;
        }

        private static async Task<GeneratedAnswer> GenerateAnswerWithMode(string question, List<RelevantChunk> chunks, ExplanationMode mode, ILogger log)
        {
            await Task.Delay(300); // Simulate LLM processing time
            
            var context = string.Join("\n\n", chunks.Select(c => c.Content));
            
            var answer = new GeneratedAnswer();
            
            switch (mode)
            {
                case ExplanationMode.Simple:
                    answer.Content = GenerateSimpleAnswer(question, context);
                    answer.Confidence = 0.92f;
                    answer.AdditionalContext = "Simplified explanation suitable for quick understanding.";
                    break;
                    
                case ExplanationMode.Standard:
                    answer.Content = GenerateStandardAnswer(question, context);
                    answer.Confidence = 0.88f;
                    answer.AdditionalContext = "Comprehensive explanation with examples and key concepts.";
                    break;
                    
                case ExplanationMode.Deep:
                    answer.Content = GenerateDeepAnswer(question, context);
                    answer.Confidence = 0.85f;
                    answer.AdditionalContext = "Detailed analysis with advanced concepts, implications, and related topics.";
                    break;
                    
                default:
                    answer.Content = GenerateStandardAnswer(question, context);
                    answer.Confidence = 0.88f;
                    break;
            }
            
            log.LogInformation($"📝 Generated {mode} answer with {answer.Confidence:F2} confidence");
            return answer;
        }

        private static string GenerateSimpleAnswer(string question, string context)
        {
            return $"**Simple Answer:**\n\nBased on the educational materials, here's a straightforward explanation:\n\n" +
                   $"The key concept relates to fundamental principles that can be understood through basic examples. " +
                   $"This topic is important because it forms the foundation for more advanced learning.\n\n" +
                   $"**Quick Summary:** The main idea is that {question.ToLower()} involves core concepts that students should master first.";
        }

        private static string GenerateStandardAnswer(string question, string context)
        {
            return $"**Standard Explanation:**\n\n" +
                   $"To understand this topic thoroughly, let's break it down into key components:\n\n" +
                   $"**1. Core Concept:** This relates to fundamental principles in the subject area.\n\n" +
                   $"**2. Key Examples:** Real-world applications help illustrate the concept:\n" +
                   $"   • Example A: Demonstrates the basic principle\n" +
                   $"   • Example B: Shows practical application\n\n" +
                   $"**3. Important Details:** The concept involves multiple interconnected ideas that work together.\n\n" +
                   $"**4. Common Applications:** This knowledge is used in various scenarios and builds toward more advanced topics.\n\n" +
                   $"Understanding this concept is essential for progressing to related advanced topics.";
        }

        private static string GenerateDeepAnswer(string question, string context)
        {
            return $"**Deep Analysis:**\n\n" +
                   $"This topic represents a complex intersection of multiple educational domains that requires comprehensive understanding:\n\n" +
                   $"**1. Theoretical Foundation:**\n" +
                   $"The underlying principles stem from established academic frameworks and involve sophisticated conceptual relationships.\n\n" +
                   $"**2. Multi-dimensional Analysis:**\n" +
                   $"   • **Historical Context:** How this concept evolved and its significance in the field\n" +
                   $"   • **Practical Applications:** Real-world implementations and their implications\n" +
                   $"   • **Interconnected Systems:** How this relates to other concepts and creates broader understanding\n\n" +
                   $"**3. Advanced Implications:**\n" +
                   $"The concept has far-reaching consequences that extend beyond immediate applications:\n" +
                   $"   • Impact on related disciplines\n" +
                   $"   • Future developments and research directions\n" +
                   $"   • Critical thinking applications\n\n" +
                   $"**4. Comprehensive Understanding:**\n" +
                   $"Mastery requires integration of multiple knowledge domains and the ability to apply concepts in novel situations.\n\n" +
                   $"**5. Advanced Connections:**\n" +
                   $"This topic serves as a foundation for advanced study and professional application in multiple contexts.";
        }

        private static List<SourceReference> ExtractSources(List<RelevantChunk> chunks)
        {
            return chunks.Select(chunk => new SourceReference
            {
                FileName = chunk.Source,
                PageNumbers = chunk.PageNumbers,
                ChunkType = chunk.ChunkType,
                RelevanceScore = chunk.Score,
                ContentPreview = chunk.Content.Length > 150 ? chunk.Content.Substring(0, 150) + "..." : chunk.Content
            }).ToList();
        }
    }

    // Request/Response Models
    public class RAGRequest
    {
        public string Question { get; set; } = string.Empty;
        public ExplanationMode ExplanationMode { get; set; } = ExplanationMode.Standard;
        public string? Subject { get; set; }
        public string? Grade { get; set; }
        public string? Chapter { get; set; }
        public int MaxSources { get; set; } = 5;
    }

    public class RAGResponse
    {
        public string Question { get; set; } = string.Empty;
        public string Answer { get; set; } = string.Empty;
        public ExplanationMode ExplanationMode { get; set; }
        public List<SourceReference> Sources { get; set; } = new List<SourceReference>();
        public int RelevantChunks { get; set; }
        public long ProcessingTimeMs { get; set; }
        public float Confidence { get; set; }
        public string AdditionalContext { get; set; } = string.Empty;
    }

    public class RelevantChunk
    {
        public string Id { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public float Score { get; set; }
        public string Source { get; set; } = string.Empty;
        public List<int> PageNumbers { get; set; } = new List<int>();
        public string ChunkType { get; set; } = string.Empty;
    }

    public class SourceReference
    {
        public string FileName { get; set; } = string.Empty;
        public List<int> PageNumbers { get; set; } = new List<int>();
        public string ChunkType { get; set; } = string.Empty;
        public float RelevanceScore { get; set; }
        public string ContentPreview { get; set; } = string.Empty;
    }

    public class GeneratedAnswer
    {
        public string Content { get; set; } = string.Empty;
        public float Confidence { get; set; }
        public string AdditionalContext { get; set; } = string.Empty;
    }

    public enum ExplanationMode
    {
        Simple,
        Standard,
        Deep
    }
}