# Comprehensive Document Processing Pipeline

## Overview
This Azure Functions project now implements a sophisticated 5-step document processing pipeline for educational content ingestion and AI-powered analysis.

## Pipeline Architecture

### Step 1: Load Blob → Parse Pages → (OCR if needed) → Build PageBlocks
- **Function**: `LoadBlobAndBuildPageBlocks`
- **Purpose**: Downloads PDF from Azure Blob Storage, extracts text and images from each page
- **Features**:
  - PDF parsing with UglyToad.PdfPig
  - Automatic OCR detection for sparse text pages
  - Image asset extraction and cataloging
  - Page dimension capture for layout analysis

### Step 2: Run SemanticChunker
- **Function**: `RunSemanticChunker`
- **Purpose**: Intelligent chunking based on educational content structure
- **Features**:
  - Section detection (chapters, units, topics)
  - Sentence boundary analysis with abbreviation handling
  - Educational pattern recognition (questions, lists, headers)
  - Metadata enrichment (chunk type, word count, page mapping)

### Step 3: Upsert to Pinecone
- **Function**: `GenerateAndUpsertVectors`
- **Purpose**: Generate embeddings and store in vector database
- **Features**:
  - OpenAI embedding generation (1536 dimensions)
  - Rich metadata for semantic search
  - Pinecone vector database integration
  - Educational context preservation

### Step 4: Write Metadata to Azure SQL
- **Function**: `WriteMetadataToSQL`
- **Purpose**: Persist structured metadata with execution strategies
- **Features**:
  - Entity Framework Core integration
  - Execution strategy for resilience
  - UploadedFile and SyllabusChunk records
  - Educational taxonomy mapping

### Step 5: Write Normalized Chunks to Blob Storage
- **Function**: `WriteToChunkStorage`
- **Purpose**: Cold storage for reprocessing and archival
- **Features**:
  - JSON serialization of complete processing results
  - Image asset preservation
  - Processing statistics capture
  - Timestamped blob storage

## Key Data Models

### Core Processing Models
- `PageBlock`: PDF page with text, images, and dimensions
- `SemanticChunk`: Intelligent text chunks with educational metadata
- `ChunkMetadata`: Educational taxonomy and content classification
- `FileMetadata`: Document classification (class, subject, chapter)

### Storage Models
- `UploadedFile`: SQL record for processed documents
- `SyllabusChunk`: SQL record for searchable chunks
- `PineconeVector`: Vector database record with embeddings
- `ChunkStorageData`: Complete processing results for cold storage

### Asset Models
- `ImageAsset`: Extracted PDF images with metadata
- `ProcessingStatistics`: Pipeline performance metrics

## Educational Features

### Content Classification
- Automatic chapter/unit/section detection
- Question vs. content vs. list identification
- Educational pattern recognition
- Multi-page content correlation

### Metadata Enrichment
- Grade/class extraction from filename
- Subject and chapter mapping
- Page number tracking
- Word count analysis
- Content type classification

## Technical Capabilities

### PDF Processing
- Text extraction with layout preservation
- Image extraction and cataloging
- OCR integration for sparse text pages
- Multi-page document handling

### AI Integration
- OpenAI embedding generation
- Pinecone vector database
- Semantic similarity search
- Educational content understanding

### Data Persistence
- Azure SQL Database with Entity Framework
- Azure Blob Storage for assets
- Execution strategies for reliability
- JSON serialization for cold storage

## Mock vs. Production Implementation

### Current Mock Services
- OpenAI embedding generation (random vectors)
- Pinecone vector upserts (simulated API)
- Azure SQL operations (Entity Framework simulation)
- Blob storage writes (logging only)

### Production Requirements
Replace mock implementations with:
- Azure OpenAI Service for embeddings
- Actual Pinecone API integration
- Entity Framework DbContext configuration
- Azure Blob Storage SDK operations

## Usage Example

```csharp
// Triggered by blob upload
[FunctionName("ProcessTextbook")]
public static async Task Run(
    [BlobTrigger("textbooks/{name}", Connection = "AzureWebJobsStorage")] Stream myBlob,
    string name,
    ILogger log)
{
    // 5-step comprehensive processing pipeline
    var pageBlocks = await LoadBlobAndBuildPageBlocks(myBlob, name, log);
    var chunks = await RunSemanticChunker(pageBlocks, metadata, log);
    var vectors = await GenerateAndUpsertVectors(chunks, metadata, name, log);
    await WriteMetadataToSQL(metadata, chunks, vectors, name, log);
    await WriteToChunkStorage(chunks, pageBlocks, name, log);
}
```

## Next Steps for Production

1. **Replace Mock Services**: Implement actual Azure OpenAI, Pinecone, and SQL integrations
2. **Add Configuration**: Environment-specific settings for different deployment stages  
3. **Error Handling**: Comprehensive exception handling and retry policies
4. **Monitoring**: Application Insights integration for pipeline observability
5. **Testing**: Unit tests for each pipeline step and integration tests
6. **Performance**: Optimize for large document processing and batch operations

## File Structure

```
StudyAIIngestion/
├── ProcessTextbook.cs          # Main Azure Function with 5-step pipeline
├── host.json                   # Azure Functions configuration
├── local.settings.json         # Local development settings
├── StudyAIIngestion.csproj     # Project dependencies
├── Program.cs                  # Application entry point
└── Services/                   # (Future: Service implementations)
```

## Dependencies

- **Azure Functions**: v4.0 with .NET 8.0 in-process model
- **UglyToad.PdfPig**: v1.7.0-custom-5 for PDF processing
- **Microsoft.EntityFrameworkCore.SqlServer**: v9.0.10 for SQL operations
- **Azure.Storage.Blobs**: v12.26.0 for blob storage
- **System.Text.Json**: Built-in JSON serialization

This comprehensive pipeline transforms simple PDF uploads into a sophisticated educational content processing system with AI-powered analysis, semantic search capabilities, and multi-tier storage architecture.