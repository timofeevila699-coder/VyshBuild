using System.Text.Json;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient("Store" , (HttpClient client) =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:StoreUrl"] ?? "http://localhost:5214");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient("Build" ,(HttpClient client) =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:BuildUrl"] ?? "http://localhost:5254");
    client.Timeout = TimeSpan.FromSeconds(10);
});
var app = builder.Build();

app.MapGet("/assignments/{assignmentId:int}/reports", async (int assignmentId, IHttpClientFactory clientFactory, HttpRequest request) =>
{
    var storeClient = clientFactory.CreateClient("Store");
    try
    {
    using var storeResponse = await storeClient.GetAsync($"/assignments/{assignmentId}/submissions", request.HttpContext.RequestAborted);
    if (!storeResponse.IsSuccessStatusCode)
    {
        return Results.Json(new{ message = "Не удалось получить список сдач из Store."}, statusCode: 502);
    }
    var body = await storeResponse.Content.ReadAsStringAsync();
    var arr = JsonSerializer.Deserialize<JsonElement[]>(body) ?? [];
    var buildClient = clientFactory.CreateClient("Build");
    var result = new List<object>();
        foreach (var submission in arr)
        {
            var submissionId = submission.GetProperty("submissionId").GetGuid();
            using var buildResponse = await buildClient.GetAsync($"/builds/{submissionId}",request.HttpContext.RequestAborted);
            JsonElement? report = null;
            if (buildResponse.IsSuccessStatusCode)
            {
                var reportBody = await buildResponse.Content.ReadAsStringAsync();
                report = JsonSerializer.Deserialize<JsonElement>(reportBody);
            }
            else if ((int)buildResponse.StatusCode != 404)
            {
                return Results.Json(new{message = "Не удалось получить отчёт из Build Service."}, statusCode: 502);
            }
            result.Add(new { submission, report });
        }
    return Results.Ok(result);
    }
    catch (HttpRequestException)
    {
        return Results.Json(new{message = "Не удалось получить сводку. Один из сервисов недоступен."}, statusCode: 503);
    }
    catch (OperationCanceledException ex) when (ex.InnerException is TimeoutException)
    {
        return Results.Json(new{message = "Один из сервисов не ответил вовремя."}, statusCode: 504);
    }
});
app.MapPost("/submissions" , async (IHttpClientFactory clientFactory , HttpRequest request) =>
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest("Отправьте данные в виде формы.");
    }
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if(file is null)
    {
        return Results.BadRequest("Прикрепите файл.");
    }
    using var outgoingForm = new MultipartFormDataContent();
    outgoingForm.Add(new StringContent(form["studentName"].ToString()) , "studentName");
    outgoingForm.Add(new StringContent(form["assignmentID"].ToString()) , "assignmentID");
    outgoingForm.Add(new StreamContent(file.OpenReadStream()) , "file" , file.FileName);
    var storeClient = clientFactory.CreateClient("Store");
    string body;
    try
    {
        using var otvet = await storeClient.PostAsync("/submissions", outgoingForm, request.HttpContext.RequestAborted);
        body = await otvet.Content.ReadAsStringAsync();
        if (!otvet.IsSuccessStatusCode)
        {
            return Results.Content(body,contentType: otvet.Content.Headers.ContentType?.ToString(),statusCode: (int)otvet.StatusCode);
        }
    }
    catch (HttpRequestException)
    {
        return Results.Json(new{message = "Store недоступен. Не удалось подтвердить сохранение работы."}, statusCode: 503);
    }
    catch (OperationCanceledException ex) when (ex.InnerException is TimeoutException)
    {
        return Results.Json(new{message = "Store не ответил вовремя. Не удалось подтвердить сохранение работы."}, statusCode: 504);
    }
        var submission = JsonSerializer.Deserialize<JsonElement>(body);
        var submissionId = submission.GetProperty("submissionId").GetGuid();
        try
    {
        var buildClient = clientFactory.CreateClient("Build");
        using var buildResponse = await buildClient.PostAsync($"/builds/{submissionId}",content: null,cancellationToken: request.HttpContext.RequestAborted);
        if (!buildResponse.IsSuccessStatusCode)
        {
            return Results.Json(new {submissionId , message = "Работа сохранена. Сервис проверки вернул ошибку."} , statusCode:502);
        }
        var buildOtvet = await buildResponse.Content.ReadAsStringAsync();
        return Results.Content(buildOtvet ,contentType: buildResponse.Content.Headers.ContentType?.ToString() , statusCode: (int)buildResponse.StatusCode);
    }
    catch (HttpRequestException)
    {
        return Results.Json(new{submissionId, message = "Работа сохранена. Сервис проверки недоступен."}, statusCode: 503);
    }
    catch (OperationCanceledException ex) when (ex.InnerException is TimeoutException)
    {
        return Results.Json(new{submissionId,message = "Работа сохранена. Сервис проверки не ответил вовремя."}, statusCode: 504);
    }
});
app.Run();
