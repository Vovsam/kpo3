using System.Net;
using VyshBuild.Contracts;
using VyshBuild.FileAnalysisService.Analysis;
using VyshBuild.FileAnalysisService.Rendering;
using VyshBuild.FileAnalysisService.Storage;

var builder = WebApplication.CreateBuilder(args);
var reportsPath = Environment.GetEnvironmentVariable("REPORTS_PATH") ?? Path.Combine(AppContext.BaseDirectory, "data", "analysis");
var storeUrl = Environment.GetEnvironmentVariable("FILE_STORING_URL") ?? "http://localhost:5001";

builder.Services.AddSingleton(_ => new FileReportRepository(reportsPath));
builder.Services.AddSingleton<BuildHeuristicAnalyzer>();
builder.Services.AddHttpClient("Store", c =>
{
    c.BaseAddress = new Uri(storeUrl.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { service = "FileAnalysisService", status = "Healthy" }));

app.MapPost("/api/reports/analyze", async (
    AnalyzeRequest req, IHttpClientFactory factory, BuildHeuristicAnalyzer analyzer, FileReportRepository repo, CancellationToken ct) =>
{
    byte[] content;
    try
    {
        using var res = await factory.CreateClient("Store").GetAsync($"api/artifacts/{req.ArtifactId}/content", ct);
        if (res.StatusCode == HttpStatusCode.NotFound)
            return Results.NotFound(new ApiErrorResponse("FileAnalysisService", "Артефакт не найден", $"ArtifactId '{req.ArtifactId}' отсутствует.", req.SubmissionId, req.ArtifactId));
        if (!res.IsSuccessStatusCode)
            return Results.Json(new ApiErrorResponse("FileAnalysisService", "Ошибка FileStoringService", $"HTTP {(int)res.StatusCode}", req.SubmissionId, req.ArtifactId), statusCode: 502);

        content = await res.Content.ReadAsByteArrayAsync(ct);
    }
    catch (TaskCanceledException)
    {
        return Results.Json(new ApiErrorResponse("FileAnalysisService", "Таймаут FileStoringService", "Не удалось скачать файл вовремя.", req.SubmissionId, req.ArtifactId), statusCode: 504);
    }
    catch (HttpRequestException ex)
    {
        return Results.Json(new ApiErrorResponse("FileAnalysisService", "FileStoringService недоступен", ex.Message, req.SubmissionId, req.ArtifactId), statusCode: 503);
    }

    var report = analyzer.Analyze(req, content);
    await repo.SaveAsync(report, ct);
    return Results.Created($"/api/reports/{report.ReportId}", report);
});

app.MapGet("/api/reports/{reportId:guid}", async (Guid reportId, FileReportRepository repo, CancellationToken ct) =>
    await repo.GetByIdAsync(reportId, ct) is { } r
        ? Results.Ok(r)
        : Results.NotFound(new ApiErrorResponse("FileAnalysisService", "Отчёт не найден", $"ReportId '{reportId}' отсутствует.")));

app.MapGet("/api/reports/{reportId:guid}/card", async (Guid reportId, FileReportRepository repo, CancellationToken ct) =>
    await repo.GetByIdAsync(reportId, ct) is { } r
        ? Results.Content(ReportHtmlRenderer.RenderBuildCard(r), "text/html; charset=utf-8")
        : Results.NotFound(new ApiErrorResponse("FileAnalysisService", "Отчёт не найден", $"ReportId '{reportId}' отсутствует.")));

app.MapGet("/api/assignments/{assignmentId}/reports", async (string assignmentId, FileReportRepository repo, CancellationToken ct) =>
{
    var reports = await repo.GetByAssignmentAsync(assignmentId, ct);
    var green = reports.Count(r => r.Passed);
    var rate = reports.Count == 0 ? 0.0 : Math.Round(green * 100.0 / reports.Count, 1);
    return Results.Ok(new AssignmentReportsSummary(assignmentId, reports.Count, green, reports.Count - green, rate, reports));
});

app.Run();
