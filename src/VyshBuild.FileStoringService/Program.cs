using VyshBuild.Contracts;
using VyshBuild.FileStoringService.Storage;

var builder = WebApplication.CreateBuilder(args);
var storagePath = Environment.GetEnvironmentVariable("STORAGE_PATH") ?? Path.Combine(AppContext.BaseDirectory, "data", "store");
builder.Services.AddSingleton(_ => new LocalFileArtifactStorage(storagePath));

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { service = "FileStoringService", status = "Healthy" }));

app.MapPost("/api/artifacts", async (HttpRequest req, LocalFileArtifactStorage storage, CancellationToken ct) =>
{
    if (!req.HasFormContentType)
        return Results.BadRequest(new ApiErrorResponse("FileStoringService", "Неверный формат", "Ожидается multipart/form-data."));

    var form = await req.ReadFormAsync(ct);
    var student = form["studentName"].ToString().Trim();
    var assignment = form["assignmentId"].ToString().Trim();
    var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();

    if (string.IsNullOrWhiteSpace(student) || string.IsNullOrWhiteSpace(assignment) || file is null)
        return Results.BadRequest(new ApiErrorResponse("FileStoringService", "Не заполнены поля", "Нужны studentName, assignmentId и file."));

    if (file.Length > 20 * 1024 * 1024)
        return Results.BadRequest(new ApiErrorResponse("FileStoringService", "Файл слишком большой", "Максимум 20 МБ."));

    await using var stream = file.OpenReadStream();
    var record = await storage.SaveAsync(student, assignment, file.FileName, stream, ct);
    return Results.Created($"/api/artifacts/{record.ArtifactId}", record);
});

app.MapGet("/api/artifacts/{artifactId:guid}/content", async (Guid artifactId, LocalFileArtifactStorage storage, CancellationToken ct) =>
{
    var res = await storage.OpenContentAsync(artifactId, ct);
    return res is null
        ? Results.NotFound(new ApiErrorResponse("FileStoringService", "Артефакт не найден", $"ArtifactId '{artifactId}' отсутствует."))
        : Results.File(res.Value.Content, "application/octet-stream", res.Value.Record.FileName);
});

app.MapGet("/api/submissions", (string? assignmentId, LocalFileArtifactStorage storage, CancellationToken ct) =>
    storage.ListAsync(assignmentId, ct));

app.MapGet("/api/submissions/{submissionId:guid}", async (Guid submissionId, LocalFileArtifactStorage storage, CancellationToken ct) =>
{
    var rec = await storage.GetBySubmissionIdAsync(submissionId, ct);
    return rec is null
        ? Results.NotFound(new ApiErrorResponse("FileStoringService", "Сдача не найдена", $"SubmissionId '{submissionId}' отсутствует."))
        : Results.Ok(rec);
});

app.Run();
