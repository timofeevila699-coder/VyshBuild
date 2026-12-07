using System.IO.Compression;
using System.Text.Json;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient("Store" , (HttpClient client) =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:StoreUrl"] ?? "http://localhost:5214");
});
var app = builder.Build();
var reportsDirectory = Path.Combine(app.Environment.ContentRootPath, "reports");
Directory.CreateDirectory(reportsDirectory);
app.MapGet("builds/{submissionId:guid}" , (Guid submissionId) =>
{
    var pathGetReport  = Path.Combine(reportsDirectory , $"{submissionId}.json");
    if (!File.Exists(pathGetReport))
    {
        return Results.NotFound("Отчет еще не создан.");
    }
    return Results.File(pathGetReport , "application/json");
});
app.MapPost("/builds/{submissionId:guid}" , async (Guid submissionId , IHttpClientFactory clientFactory) =>
{
    var storeClient = clientFactory.CreateClient("Store");
    using var response = await storeClient.GetAsync($"/submissions/{submissionId}/file");
    if (!response.IsSuccessStatusCode)
    {
        return Results.StatusCode((int)response.StatusCode);
    }
    var array = await response.Content.ReadAsByteArrayAsync();
    using var stream = new MemoryStream(array);
    bool hasProject = false , hasSources = false;
    string? message = null;
    try
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach(var entry in archive.Entries)
        {
            if(entry.Name.EndsWith(".csproj" , StringComparison.OrdinalIgnoreCase))
            {
                hasProject = true;
            }
            if(entry.Name.EndsWith(".cs" , StringComparison.OrdinalIgnoreCase))
            {
                hasSources = true;
            }
        }
    }
    catch(InvalidDataException)
    {
        hasProject = false;
        hasSources = false;
        message = "Не удалось прочитать ZIP.";
    }
    var report = new
    {
        submissionId,
        hasProject,
        hasSources,
        passed = hasProject && hasSources,
        message,
        checkedAt = DateTimeOffset.UtcNow
    };
    var json = JsonSerializer.Serialize(report);
    var reportPath = Path.Combine(reportsDirectory, $"{submissionId}.json");
    var tempPath = $"{reportPath}.{Guid.NewGuid()}.tmp";
    try
    {
        await File.WriteAllTextAsync(tempPath, json);
        File.Move(tempPath, reportPath, overwrite: true);
    }
    finally
    {
        File.Delete(tempPath);
    }
    return Results.Ok(report);
});
app.Run();
