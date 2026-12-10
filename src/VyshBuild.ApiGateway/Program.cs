using System.Net.Http.Headers;
using System.Net.Http.Json;
using VyshBuild.ApiGateway.Clients;
using VyshBuild.Contracts;

var builder = WebApplication.CreateBuilder(args);
var storeUrl = Environment.GetEnvironmentVariable("FILE_STORING_URL") ?? "http://localhost:5001";
var analysisUrl = Environment.GetEnvironmentVariable("FILE_ANALYSIS_URL") ?? "http://localhost:5002";

builder.Services.AddHttpClient("Store", c => { c.BaseAddress = new Uri(storeUrl.TrimEnd('/') + "/"); c.Timeout = TimeSpan.FromSeconds(10); });
builder.Services.AddHttpClient("Analysis", c => { c.BaseAddress = new Uri(analysisUrl.TrimEnd('/') + "/"); c.Timeout = TimeSpan.FromSeconds(15); });

var app = builder.Build();

app.MapGet("/health", async (IHttpClientFactory f, CancellationToken ct) =>
{
    var storeOk = await DownstreamHelper.PingAsync(f.CreateClient("Store"), ct);
    var analysisOk = await DownstreamHelper.PingAsync(f.CreateClient("Analysis"), ct);
    var ok = storeOk && analysisOk;
    return Results.Json(new
    {
        service = "ApiGateway",
        status = ok ? "Healthy" : "Degraded",
        fileStoringService = storeOk ? "Healthy" : "Unavailable",
        fileAnalysisService = analysisOk ? "Healthy" : "Unavailable"
    }, statusCode: ok ? 200 : 503);
});

// Синхронный сценарий сдачи: Gateway -> Store -> Analyze
app.MapPost("/api/submissions", async (HttpRequest req, IHttpClientFactory f, CancellationToken ct) =>
{
    if (!req.HasFormContentType)
        return Results.BadRequest(new ApiErrorResponse("ApiGateway", "Неверный формат", "Ожидается multipart/form-data."));

    var form = await req.ReadFormAsync(ct);
    var student = form["studentName"].ToString().Trim();
    var assignment = form["assignmentId"].ToString().Trim();
    var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();

    if (string.IsNullOrWhiteSpace(student) || string.IsNullOrWhiteSpace(assignment) || file is null)
        return Results.BadRequest(new ApiErrorResponse("ApiGateway", "Не заполнены поля", "Нужны studentName, assignmentId и file."));

    var storeClient = f.CreateClient("Store");
    var storeRes = await DownstreamHelper.SendAsync<SubmissionRecord>("FileStoringService", async () =>
    {
        using var mp = new MultipartFormDataContent();
        mp.Add(new StringContent(student), "studentName");
        mp.Add(new StringContent(assignment), "assignmentId");
        await using var stream = file.OpenReadStream();
        using var sc = new StreamContent(stream);
        sc.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        mp.Add(sc, "file", file.FileName);
        return await storeClient.PostAsync("api/artifacts", mp, ct);
    }, ct: ct);

    if (!storeRes.IsSuccess || storeRes.Value is null)
        return Results.Json(storeRes.Error, statusCode: storeRes.StatusCode);

    return await RunAnalysisAsync(storeRes.Value, f.CreateClient("Analysis"), ct);
});

app.MapPost("/api/submissions/{submissionId:guid}/analyze", async (Guid submissionId, IHttpClientFactory f, CancellationToken ct) =>
{
    var storeClient = f.CreateClient("Store");
    var subRes = await DownstreamHelper.SendAsync<SubmissionRecord>("FileStoringService",
        () => storeClient.GetAsync($"api/submissions/{submissionId}", ct), submissionId, ct: ct);

    if (!subRes.IsSuccess || subRes.Value is null)
        return Results.Json(subRes.Error, statusCode: subRes.StatusCode);

    return await RunAnalysisAsync(subRes.Value, f.CreateClient("Analysis"), ct);
});

app.MapGet("/api/submissions", async (string? assignmentId, IHttpClientFactory f, CancellationToken ct) =>
{
    var url = string.IsNullOrWhiteSpace(assignmentId) ? "api/submissions" : $"api/submissions?assignmentId={Uri.EscapeDataString(assignmentId)}";
    var res = await DownstreamHelper.SendAsync<List<SubmissionRecord>>("FileStoringService", () => f.CreateClient("Store").GetAsync(url, ct), ct: ct);
    return res.IsSuccess ? Results.Ok(res.Value) : Results.Json(res.Error, statusCode: res.StatusCode);
});

app.MapGet("/api/reports/{reportId:guid}", async (Guid reportId, IHttpClientFactory f, CancellationToken ct) =>
{
    var res = await DownstreamHelper.SendAsync<BuildReport>("FileAnalysisService", () => f.CreateClient("Analysis").GetAsync($"api/reports/{reportId}", ct), ct: ct);
    return res.IsSuccess ? Results.Ok(res.Value) : Results.Json(res.Error, statusCode: res.StatusCode);
});

app.MapGet("/api/reports/{reportId:guid}/card", async (Guid reportId, IHttpClientFactory f, CancellationToken ct) =>
{
    var res = await DownstreamHelper.SendAsync<string>("FileAnalysisService", () => f.CreateClient("Analysis").GetAsync($"api/reports/{reportId}/card", ct), ct: ct);
    return res.IsSuccess && res.Value is not null ? Results.Content(res.Value, "text/html; charset=utf-8") : Results.Json(res.Error, statusCode: res.StatusCode);
});

async Task<IResult> GetAssignmentReports(string assignmentId, IHttpClientFactory f, CancellationToken ct)
{
    var res = await DownstreamHelper.SendAsync<AssignmentReportsSummary>("FileAnalysisService",
        () => f.CreateClient("Analysis").GetAsync($"api/assignments/{Uri.EscapeDataString(assignmentId)}/reports", ct), ct: ct);
    return res.IsSuccess ? Results.Ok(res.Value) : Results.Json(res.Error, statusCode: res.StatusCode);
}

app.MapGet("/assignments/{assignmentId}/reports", GetAssignmentReports);
app.MapGet("/api/assignments/{assignmentId}/reports", GetAssignmentReports);

app.Run();

static async Task<IResult> RunAnalysisAsync(SubmissionRecord sub, HttpClient analysisClient, CancellationToken ct)
{
    var req = new AnalyzeRequest(sub.SubmissionId, sub.ArtifactId, sub.StudentName, sub.AssignmentId, sub.FileName, sub.AttemptNumber);
    var hint = $"Файл сохранён (submissionId={sub.SubmissionId}), но сервис анализа недоступен. Повторите через POST /api/submissions/{sub.SubmissionId}/analyze.";
    var res = await DownstreamHelper.SendAsync<BuildReport>("FileAnalysisService",
        () => analysisClient.PostAsJsonAsync("api/reports/analyze", req, ct), sub.SubmissionId, sub.ArtifactId, hint, ct);

    if (!res.IsSuccess || res.Value is null)
        return Results.Json(res.Error, statusCode: res.StatusCode);

    return Results.Created($"/api/reports/{res.Value.ReportId}",
        new SubmissionWithReportResponse(sub, res.Value, $"/api/reports/{res.Value.ReportId}/card"));
}
