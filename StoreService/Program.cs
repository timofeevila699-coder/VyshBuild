using System.Text.Json;
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var uploadsDirectory = Path.Combine(app.Environment.ContentRootPath , "uploads");
Directory.CreateDirectory(uploadsDirectory);
app.MapGet("/assignments/{assignmentId:int}/submissions", async (int assignmentId) =>
{
    var result = new List<JsonElement>();
    foreach (var item in Directory.EnumerateFiles(uploadsDirectory ,"*.json"))
    {
        var json = await File.ReadAllTextAsync(item);
        var form = JsonSerializer.Deserialize<JsonElement>(json);
        if(form.GetProperty("assignmentID").GetInt32() == assignmentId)
        {
            result.Add(form);
        }
    }
    return Results.Ok(result);
});
app.MapPost("/submissions" , async (HttpRequest request) =>
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest("Отправьте данные в виде формы.");
    }
    var form = await request.ReadFormAsync();
    var studentName = form["studentName"].ToString();
    if (string.IsNullOrWhiteSpace(studentName))
    {
        return Results.BadRequest("Укажи имя студента.");
    }
    int assignmentID;
    bool success  = int.TryParse(form["assignmentID"].ToString() , out assignmentID);
    if(!success || assignmentID <= 0)
    {
        return Results.BadRequest("Укажите корректный номер задания");
    }
    IFormFile? file = form.Files.GetFile("file");
    if(file == null || file.Length == 0)
    {
        return Results.BadRequest("Некорректный файл");
    }
    var submissionId = Guid.NewGuid();
    var filePath = Path.Combine(uploadsDirectory , $"{submissionId}.zip");
    await using (var stream = File.Create(filePath))
    {
        await file.CopyToAsync(stream);
    }
    var metadata = new {submissionId , studentName , assignmentID , fileName = file.FileName , submittedAt = DateTimeOffset.UtcNow };
    var metadataPath = Path.Combine(uploadsDirectory , $"{submissionId}.json");
    var json  = JsonSerializer.Serialize(metadata);
    var tempPath = $"{metadataPath}.tmp";
    try
    {
        await File.WriteAllTextAsync(tempPath, json);
        File.Move(tempPath, metadataPath);
    }
    finally
    {
        File.Delete(tempPath);
    }
        return Results.Ok(metadata);
});
app.MapGet("/submissions/{submissionId:guid}/file" , (Guid submissionId) =>
{
    var filePath = Path.Combine(uploadsDirectory , $"{submissionId}.zip");
    if (!File.Exists(filePath))
    {
        return Results.NotFound("Файл не существует.");
    }
    return Results.File(filePath , "application/zip");
});
app.Run();
