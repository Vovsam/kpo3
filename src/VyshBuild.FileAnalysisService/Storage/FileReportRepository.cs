using System.Text.Json;
using VyshBuild.Contracts;

namespace VyshBuild.FileAnalysisService.Storage;

public sealed class FileReportRepository
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<BuildReport> _reports;

    public FileReportRepository(string basePath)
    {
        Directory.CreateDirectory(basePath);
        _filePath = Path.Combine(basePath, "reports.json");
        _reports = File.Exists(_filePath)
            ? JsonSerializer.Deserialize<List<BuildReport>>(File.ReadAllText(_filePath)) ?? []
            : [];
    }

    public async Task SaveAsync(BuildReport report, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _reports.Add(report);
            await File.WriteAllTextAsync(_filePath, JsonSerializer.Serialize(_reports, JsonOpts), ct);
        }
        finally { _gate.Release(); }
    }

    public async Task<BuildReport?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return _reports.FirstOrDefault(r => r.ReportId == id); }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<BuildReport>> GetByAssignmentAsync(string assignmentId, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return _reports
                .Where(r => r.AssignmentId.Equals(assignmentId.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.AnalyzedAtUtc)
                .ToList();
        }
        finally { _gate.Release(); }
    }
}
