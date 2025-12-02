$ErrorActionPreference = "Stop"

Write-Host "⏳ Fetching Swagger definition from running app..." -ForegroundColor Cyan

$swaggerUrl = "http://localhost:5000/swagger/v1/swagger.json"
$tempSwaggerFile = [System.IO.Path]::GetTempFileName() + ".json"
$outputFile = "Models/GeneratedModels.cs"
$namespace = "Demo.Models"

try {
    # 1. Download Swagger JSON to temp file
    Invoke-WebRequest -Uri $swaggerUrl -OutFile $tempSwaggerFile -UseBasicParsing
    Write-Host "✅ Swagger definition downloaded." -ForegroundColor Green

    # 2. Run NSwag to generate models
    Write-Host "⏳ Generating C# models..." -ForegroundColor Cyan
    
    # Ensure directory exists
    New-Item -ItemType Directory -Force -Path "Models" | Out-Null

    # Run NSwag
    # We use openapi2csclient to generate C# code
    # /GenerateClientClasses:false -> Don't generate HttpClient code
    # /GenerateDtoTypes:true -> Generate the models (DTOs)
    # /Namespace:$namespace -> Set the namespace
    # /Output:$outputFile -> Where to save
    # /JsonLibrary:SystemTextJson -> Use System.Text.Json annotations
    
    dotnet tool run nswag openapi2csclient `
        /Input:$tempSwaggerFile `
        /Output:$outputFile `
        /Namespace:$namespace `
        /GenerateClientClasses:false `
        /GenerateClientInterfaces:false `
        /GenerateDtoTypes:true `
        /JsonLibrary:SystemTextJson `
        /ClassStyle:Poco `
        /GenerateDataAnnotations:true `
        /ArrayType:System.Collections.Generic.List `
        /ArrayInstanceType:System.Collections.Generic.List `
        /ResponseArrayType:System.Collections.Generic.List

    Write-Host "✅ Models generated successfully at $outputFile" -ForegroundColor Green

} catch {
    Write-Host "❌ Error: $($_.Exception.Message)" -ForegroundColor Red
    if ($_.Exception.Message -like "*connection*") {
        Write-Host "   (Is the app running on localhost:5000?)" -ForegroundColor Yellow
    }
    exit 1
} finally {
    # 3. Cleanup
    if (Test-Path $tempSwaggerFile) {
        Remove-Item $tempSwaggerFile -ErrorAction SilentlyContinue
    }
}
