# StudyAIIngestion

An Azure Functions project built with .NET 8.0.

## Project Structure

- `HttpExample.cs` - Sample HTTP trigger function
- `Program.cs` - Application entry point
- `host.json` - Azure Functions host configuration
- `local.settings.json` - Local development settings
- `StudyAIIngestion.csproj` - Project file

## Prerequisites

- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Azure Functions Core Tools](https://docs.microsoft.com/en-us/azure/azure-functions/functions-run-local)

## Getting Started

1. Install Azure Functions Core Tools:
   ```powershell
   npm install -g azure-functions-core-tools@4 --unsafe-perm true
   ```

2. Restore dependencies:
   ```powershell
   dotnet restore
   ```

3. Run the function locally:
   ```powershell
   func start
   ```

4. Test the HTTP function:
   ```
   http://localhost:7071/api/HttpExample
   ```

## Deployment

Deploy to Azure using:
```powershell
func azure functionapp publish <your-function-app-name>
```