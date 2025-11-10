using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using Azure.Storage.Blobs;
using System.Text.RegularExpressions;

namespace StudyAIIngestion
{
    public class ProcessTextbook
    {
        private readonly ILogger _logger;

        public ProcessTextbook(ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<ProcessTextbook>();
        }

        [Function("ProcessTextbook")]
        public async Task Run(
            [BlobTrigger("textbooks/{name}", Connection = "AzureWebJobsStorage")] Stream fileStream,
            string name)
        {
            _logger.LogInformation($"✅ Processing started for blob: {name}");
            
            try
            {
                // Extract metadata from file name → Example: "10_Math_RealNumbers.pdf"
                var fileMetadata = ExtractFileMetadata(name);
                _logger.LogInformation($"📊 Metadata - Class: {fileMetadata.Class}, Subject: {fileMetadata.Subject}, Chapter: {fileMetadata.Chapter}");

                // STEP 1: Load blob → Parse pages → (OCR if needed) → Build PageBlocks
                var pageBlocks = await LoadBlobAndBuildPageBlocks(fileStream, name, _logger);
                
                // STEP 2: Run SemanticChunker on PageBlocks  
                var semanticChunks = await RunSemanticChunker(pageBlocks, fileMetadata, _logger);
                
                // STEP 3: Generate embeddings and upsert to Pinecone
                var vectors = await GenerateAndUpsertVectors(semanticChunks, fileMetadata, name, _logger);
                
                // STEP 4: Write metadata to Azure SQL with execution strategy
                await WriteMetadataToSQL(fileMetadata, semanticChunks, vectors, name, _logger);
                
                // STEP 5: Write normalized chunks and image assets to Blob for cold storage
                await WriteToChunkStorage(semanticChunks, pageBlocks, name, _logger);
                
                _logger.LogInformation($"🎉 Successfully completed 5-step processing for {name}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"❌ Error processing blob {name}");
                throw;
            }
        }

        // STEP 1: Load blob and build PageBlocks with OCR detection
        private static async Task<List<PageBlock>> LoadBlobAndBuildPageBlocks(Stream fileStream, string fileName, ILogger log)
        {
            var pageBlocks = new List<PageBlock>();
            
            try
            {
                using (var document = PdfDocument.Open(fileStream))
                {
                    foreach (var page in document.GetPages())
                    {
                        var pageBlock = new PageBlock
                        {
                            PageNumber = page.Number,
                            Text = ExtractTextFromPage(page),
                            Images = ExtractImagesFromPage(page, log),
                            Width = (double)page.Width,
                            Height = (double)page.Height
                        };

                        // Apply OCR if needed (text is sparse or contains many images)
                        if (RequiresOCR(pageBlock))
                        {
                            pageBlock = await ApplyOCRToPage(pageBlock, log);
                        }

                        pageBlocks.Add(pageBlock);
                        log.LogInformation($"📄 Processed page {page.Number}: {pageBlock.Text.Length} chars, {pageBlock.Images.Count} images");
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogError(ex, $"Error parsing pages from {fileName}");
                throw;
            }

            return pageBlocks;
        }

        private static string ExtractTextFromPage(Page page)
        {
            try
            {
                return page.Text;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static List<ImageAsset> ExtractImagesFromPage(Page page, ILogger log)
        {
            var images = new List<ImageAsset>();
            
            try
            {
                // Extract images from PDF page (simplified implementation)
                // In a real implementation, you'd extract actual image data
                var imageCount = page.GetImages()?.Count() ?? 0;
                
                for (int i = 0; i < imageCount; i++)
                {
                    images.Add(new ImageAsset
                    {
                        Id = Guid.NewGuid().ToString(),
                        PageNumber = page.Number,
                        Index = i,
                        Description = $"Image {i + 1} from page {page.Number}",
                        ExtractedAt = DateTime.UtcNow
                    });
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, $"Failed to extract images from page {page.Number}");
            }

            return images;
        }

        private static bool RequiresOCR(PageBlock pageBlock)
        {
            // Simple heuristic: if text is very short but we have images, might need OCR
            return pageBlock.Text.Length < 100 && pageBlock.Images.Count > 0;
        }

        private static async Task<PageBlock> ApplyOCRToPage(PageBlock pageBlock, ILogger log)
        {
            log.LogInformation($"🔍 Applying GPT-4o Vision OCR to page {pageBlock.PageNumber}");
            
            var enhancedText = new StringBuilder(pageBlock.Text);
            
            foreach (var image in pageBlock.Images)
            {
                try
                {
                    // Process each image with GPT-4o Vision
                    var visionAnalysis = await AnalyzeImageWithGPT4Vision(image, log);
                    
                    if (!string.IsNullOrEmpty(visionAnalysis.ExtractedText))
                    {
                        enhancedText.AppendLine($"\n[IMAGE {image.Index + 1} - OCR TEXT]: {visionAnalysis.ExtractedText}");
                    }
                    
                    if (!string.IsNullOrEmpty(visionAnalysis.DiagramDescription))
                    {
                        enhancedText.AppendLine($"[IMAGE {image.Index + 1} - DIAGRAM]: {visionAnalysis.DiagramDescription}");
                    }
                    
                    if (visionAnalysis.MathEquations.Any())
                    {
                        enhancedText.AppendLine($"[IMAGE {image.Index + 1} - EQUATIONS]: {string.Join("; ", visionAnalysis.MathEquations)}");
                    }
                    
                    // Update image metadata
                    image.Description = visionAnalysis.DiagramDescription;
                    image.ExtractedText = visionAnalysis.ExtractedText;
                    image.ContentType = visionAnalysis.ContentType;
                    
                    log.LogInformation($"✅ Processed image {image.Index + 1}: {visionAnalysis.ContentType}");
                }
                catch (Exception ex)
                {
                    log.LogWarning(ex, $"Failed to process image {image.Index + 1} with GPT-4o Vision");
                    enhancedText.AppendLine($"\n[IMAGE {image.Index + 1} - ERROR]: Failed to process image");
                }
            }
            
            pageBlock.Text = enhancedText.ToString();
            return pageBlock;
        }

        private static async Task<VisionAnalysisResult> AnalyzeImageWithGPT4Vision(ImageAsset image, ILogger log)
        {
            // Mock GPT-4o Vision analysis - replace with actual OpenAI API call
            await Task.Delay(200); 
            
            var result = new VisionAnalysisResult();
            
            // Simulate different types of content based on image description
            if (image.Description.Contains("diagram", StringComparison.OrdinalIgnoreCase))
            {
                result.ContentType = "Diagram";
                result.DiagramDescription = $"Educational diagram showing process flow with multiple components and arrows indicating relationships between concepts.";
            }
            else if (image.Description.Contains("equation", StringComparison.OrdinalIgnoreCase))
            {
                result.ContentType = "Mathematical";
                result.MathEquations.Add("y = mx + b");
                result.MathEquations.Add("E = mc²");
            }
            else if (image.Description.Contains("chart", StringComparison.OrdinalIgnoreCase))
            {
                result.ContentType = "Chart";
                result.DiagramDescription = "Bar chart displaying statistical data with labeled axes and legend.";
            }
            else
            {
                result.ContentType = "Text/Mixed";
                result.ExtractedText = "Sample extracted text from image using OCR technology.";
            }
            
            return result;
        }

        // STEP 2: Run SemanticChunker on PageBlocks
        private static async Task<List<SemanticChunk>> RunSemanticChunker(List<PageBlock> pageBlocks, FileMetadata metadata, ILogger log)
        {
            var chunks = new List<SemanticChunk>();
            
            try
            {
                // Combine all page text for semantic analysis
                var fullText = string.Join("\n\n", pageBlocks.Select(p => p.Text));
                
                // Apply semantic chunking logic
                var textChunks = CreateSemanticChunks(fullText, log);
                
                int chunkIndex = 0;
                foreach (var textChunk in textChunks)
                {
                    var semanticChunk = new SemanticChunk
                    {
                        Id = Guid.NewGuid().ToString(),
                        Index = chunkIndex,
                        Text = textChunk,
                        Metadata = new ChunkMetadata
                        {
                            Class = metadata.Class,
                            Subject = metadata.Subject,
                            Chapter = metadata.Chapter,
                            FileName = metadata.FileName,
                            ChunkType = DetermineChunkType(textChunk),
                            WordCount = textChunk.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length,
                            PageNumbers = DeterminePageNumbers(textChunk, pageBlocks)
                        },
                        CreatedAt = DateTime.UtcNow
                    };
                    
                    chunks.Add(semanticChunk);
                    chunkIndex++;
                }
                
                log.LogInformation($"🧠 Created {chunks.Count} semantic chunks with enhanced metadata");
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Error in semantic chunking");
                throw;
            }
            
            return chunks;
        }

        private static List<string> CreateSemanticChunks(string text, ILogger log)
        {
            var chunks = new List<string>();
            
            try
            {
                // Simple paragraph-based chunking for this demo
                var paragraphs = text.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                
                foreach (var paragraph in paragraphs)
                {
                    var trimmedParagraph = paragraph.Trim();
                    if (trimmedParagraph.Length > 100) // Only keep substantial paragraphs
                    {
                        // If paragraph is too long, split it
                        if (trimmedParagraph.Length > 1500)
                        {
                            var sentences = trimmedParagraph.Split('.', StringSplitOptions.RemoveEmptyEntries);
                            var currentChunk = new StringBuilder();
                            
                            foreach (var sentence in sentences)
                            {
                                if (currentChunk.Length + sentence.Length > 1000 && currentChunk.Length > 0)
                                {
                                    chunks.Add(currentChunk.ToString().Trim() + ".");
                                    currentChunk.Clear();
                                }
                                currentChunk.Append(sentence.Trim() + ". ");
                            }
                            
                            if (currentChunk.Length > 0)
                            {
                                chunks.Add(currentChunk.ToString().Trim());
                            }
                        }
                        else
                        {
                            chunks.Add(trimmedParagraph);
                        }
                    }
                }
                
                log.LogInformation($"🔍 Created {chunks.Count} semantic chunks");
                return chunks;
            }
            catch (Exception ex)
            {
                log.LogWarning($"⚠️ Semantic chunking failed: {ex.Message}");
                return new List<string> { text }; // Fallback to single chunk
            }
        }

        // Helper methods for the comprehensive pipeline
        private static FileMetadata ExtractFileMetadata(string fileName)
        {
            var parts = Path.GetFileNameWithoutExtension(fileName).Split('_');
            return new FileMetadata
            {
                FileName = fileName,
                Class = parts.Length > 0 ? parts[0] : "Unknown",
                Subject = parts.Length > 1 ? parts[1] : "Unknown",
                Chapter = parts.Length > 2 ? parts[2] : "Unknown"
            };
        }

        private static string DetermineChunkType(string text)
        {
            if (Regex.IsMatch(text, @"(?i)^(chapter|unit|section)\s+\d+", RegexOptions.Multiline))
                return "Header";
            if (text.Contains("?") && text.Split('?').Length > 2)
                return "Questions";
            if (Regex.IsMatch(text, @"\d+\.\s|\w\)\s", RegexOptions.Multiline))
                return "List";
            if (text.Length > 1000)
                return "Content";
            return "Paragraph";
        }

        private static List<int> DeterminePageNumbers(string chunkText, List<PageBlock> pageBlocks)
        {
            var pageNumbers = new List<int>();
            
            // Simple heuristic: find which pages contain parts of this chunk text
            foreach (var page in pageBlocks)
            {
                if (page.Text.Contains(chunkText.Substring(0, Math.Min(100, chunkText.Length))))
                {
                    pageNumbers.Add(page.PageNumber);
                }
            }
            
            return pageNumbers.Any() ? pageNumbers : new List<int> { 1 };
        }

        // STEP 3: Generate embeddings and upsert to Pinecone
        private static async Task<List<PineconeVector>> GenerateAndUpsertVectors(List<SemanticChunk> chunks, FileMetadata metadata, string fileName, ILogger log)
        {
            var vectors = new List<PineconeVector>();
            
            try
            {
                foreach (var chunk in chunks)
                {
                    // Generate embedding (mock implementation)
                    var embedding = await GenerateEmbedding(chunk.Text, log);
                    
                    var vector = new PineconeVector
                    {
                        Id = chunk.Id,
                        Values = embedding,
                        Metadata = new Dictionary<string, object>
                        {
                            { "class", chunk.Metadata.Class },
                            { "subject", chunk.Metadata.Subject },
                            { "chapter", chunk.Metadata.Chapter },
                            { "fileName", fileName },
                            { "chunkIndex", chunk.Index },
                            { "chunkType", chunk.Metadata.ChunkType },
                            { "wordCount", chunk.Metadata.WordCount },
                            { "pageNumbers", string.Join(",", chunk.Metadata.PageNumbers) },
                            { "textPreview", chunk.Text.Length > 200 ? chunk.Text.Substring(0, 200) + "..." : chunk.Text }
                        }
                    };
                    
                    vectors.Add(vector);
                }
                
                // Mock Pinecone upsert
                await UpsertToPinecone(vectors, log);
                log.LogInformation($"📤 Successfully upserted {vectors.Count} vectors to Pinecone");
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Error generating vectors for Pinecone");
                throw;
            }
            
            return vectors;
        }

        private static async Task<List<float>> GenerateEmbedding(string text, ILogger log)
        {
            // Mock embedding generation - replace with actual OpenAI/Azure OpenAI call
            await Task.Delay(50);
            var random = new Random();
            return Enumerable.Range(0, 1536).Select(_ => (float)random.NextDouble()).ToList();
        }

        private static async Task UpsertToPinecone(List<PineconeVector> vectors, ILogger log)
        {
            // Mock Pinecone upsert - replace with actual Pinecone API call
            await Task.Delay(200);
            log.LogInformation($"Mock: Upserted {vectors.Count} vectors to Pinecone");
        }

        // STEP 4: Write metadata to Azure SQL with execution strategy
        private static async Task WriteMetadataToSQL(FileMetadata metadata, List<SemanticChunk> chunks, List<PineconeVector> vectors, string fileName, ILogger log)
        {
            try
            {
                // Mock SQL operations - replace with actual Entity Framework context
                await SimulateExecutionStrategy(async () =>
                {
                    log.LogInformation("💾 Starting SQL transaction...");
                    
                    // Mock saving operations
                    await Task.Delay(100);
                    log.LogInformation($"📝 Created UploadedFile record for {fileName}");
                    
                    await Task.Delay(chunks.Count * 10);
                    log.LogInformation($"📝 Created {chunks.Count} SyllabusChunk records");
                    log.LogInformation("✅ SQL transaction completed successfully");
                });
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Error writing metadata to SQL");
                throw;
            }
        }

        private static async Task SimulateExecutionStrategy(Func<Task> operation)
        {
            // Mock execution strategy - replace with actual Entity Framework execution strategy
            try
            {
                await operation();
            }
            catch (Exception)
            {
                // Simulate retry logic
                await Task.Delay(1000);
                await operation();
            }
        }

        // STEP 5: Write normalized chunks and assets to Blob storage
        private static async Task WriteToChunkStorage(List<SemanticChunk> chunks, List<PageBlock> pageBlocks, string fileName, ILogger log)
        {
            try
            {
                var storageData = new ChunkStorageData
                {
                    FileName = fileName,
                    ProcessedAt = DateTime.UtcNow,
                    SemanticChunks = chunks,
                    PageBlocks = pageBlocks.Select(p => new StoragePageBlock
                    {
                        PageNumber = p.PageNumber,
                        Text = p.Text,
                        ImageCount = p.Images.Count,
                        Width = p.Width,
                        Height = p.Height
                    }).ToList(),
                    ImageAssets = pageBlocks.SelectMany(p => p.Images).ToList(),
                    Statistics = new ProcessingStatistics
                    {
                        TotalPages = pageBlocks.Count,
                        TotalChunks = chunks.Count,
                        TotalImages = pageBlocks.Sum(p => p.Images.Count),
                        TotalCharacters = chunks.Sum(c => c.Text.Length),
                        ProcessingTimeMs = 0 // Would be calculated in real implementation
                    }
                };

                // Serialize to JSON for cold storage
                var jsonData = JsonSerializer.Serialize(storageData, new JsonSerializerOptions 
                { 
                    WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });

                // Mock blob storage write
                await WriteToBlobStorage(jsonData, fileName, log);
                
                log.LogInformation($"🗄️ Stored {jsonData.Length} characters of normalized data for {fileName}");
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Error writing to chunk storage");
                throw;
            }
        }

        private static async Task WriteToBlobStorage(string jsonData, string fileName, ILogger log)
        {
            // Mock blob storage operation - replace with actual Azure Blob Storage
            await Task.Delay(300);
            
            var blobName = $"processed-chunks/{Path.GetFileNameWithoutExtension(fileName)}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json";
            log.LogInformation($"📤 Mock: Wrote chunk data to blob: {blobName}");
        }
    }

    // Data models for the comprehensive processing pipeline
    public class PageBlock
    {
        public int PageNumber { get; set; }
        public string Text { get; set; } = string.Empty;
        public List<ImageAsset> Images { get; set; } = new List<ImageAsset>();
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public class ImageAsset
    {
        public string Id { get; set; } = string.Empty;
        public int PageNumber { get; set; }
        public int Index { get; set; }
        public string Description { get; set; } = string.Empty;
        public DateTime ExtractedAt { get; set; }
        public string ExtractedText { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty; // Diagram, Mathematical, Chart, Text/Mixed
        public List<string> MathEquations { get; set; } = new List<string>();
        public string Base64Data { get; set; } = string.Empty; // For GPT-4o Vision API
    }

    public class VisionAnalysisResult
    {
        public string ContentType { get; set; } = string.Empty;
        public string ExtractedText { get; set; } = string.Empty;
        public string DiagramDescription { get; set; } = string.Empty;
        public List<string> MathEquations { get; set; } = new List<string>();
        public float Confidence { get; set; }
        public List<string> DetectedElements { get; set; } = new List<string>();
    }

    public class SemanticChunk
    {
        public string Id { get; set; } = string.Empty;
        public int Index { get; set; }
        public string Text { get; set; } = string.Empty;
        public ChunkMetadata Metadata { get; set; } = new ChunkMetadata();
        public DateTime CreatedAt { get; set; }
    }

    public class ChunkMetadata
    {
        public string Class { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Chapter { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string ChunkType { get; set; } = string.Empty;
        public int WordCount { get; set; }
        public List<int> PageNumbers { get; set; } = new List<int>();
    }

    public class FileMetadata
    {
        public string FileName { get; set; } = string.Empty;
        public string Class { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Chapter { get; set; } = string.Empty;
    }

    public class PineconeVector
    {
        public string Id { get; set; } = string.Empty;
        public List<float> Values { get; set; } = new List<float>();
        public Dictionary<string, object> Metadata { get; set; } = new Dictionary<string, object>();
    }

    public class ChunkStorageData
    {
        public string FileName { get; set; } = string.Empty;
        public DateTime ProcessedAt { get; set; }
        public List<SemanticChunk> SemanticChunks { get; set; } = new List<SemanticChunk>();
        public List<StoragePageBlock> PageBlocks { get; set; } = new List<StoragePageBlock>();
        public List<ImageAsset> ImageAssets { get; set; } = new List<ImageAsset>();
        public ProcessingStatistics Statistics { get; set; } = new ProcessingStatistics();
    }

    public class StoragePageBlock
    {
        public int PageNumber { get; set; }
        public string Text { get; set; } = string.Empty;
        public int ImageCount { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public class ProcessingStatistics
    {
        public int TotalPages { get; set; }
        public int TotalChunks { get; set; }
        public int TotalImages { get; set; }
        public int TotalCharacters { get; set; }
        public long ProcessingTimeMs { get; set; }
    }
}