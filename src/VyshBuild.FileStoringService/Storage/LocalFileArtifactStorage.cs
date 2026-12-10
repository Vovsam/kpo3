using System.Text.Json;
using VyshBuild.Contracts;

namespace VyshBuild.FileStoringService.Storage;

public sealed class LocalFileArtifactStorage
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _artifactsDir;
    private readonly string _indexPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<SubmissionRecord> _records;

    public LocalFileArtifactStorage(string basePath)
    {
        _artifactsDir = Path.Combine(basePath, "artifacts");
        Directory.CreateDirectory(_artifactsDir);
        _indexPath = Path.Combine(basePath, "submissions.json");
        _records = File.Exists(_indexPath)
            ? JsonSerializer.Deserialize<List<SubmissionRecord>>(File.ReadAllText(_indexPath)) ?? []
            : [];
    }

    public async Task<SubmissionRecord> SaveAsync(string student, string assignment, string fileName, Stream content, CancellationToken ct)
    {
        var artifactId = Guid.NewGuid();
        var safeName = string.IsNullOrWhiteSpace(Path.GetFileName(fileName)) ? "submission.bin" : Path.GetFileName(fileName);
        var path = Path.Combine(_artifactsDir, artifactId.ToString("N"));

        long size;
        await using (var fs = File.Create(path))
        {
            await content.CopyToAsync(fs, ct);
            size = fs.Length;
        }

        await _gate.WaitAsync(ct);
        try
        {
            var attempt = _records.Count(r =>
                r.StudentName.Equals(student, StringComparison.OrdinalIgnoreCase) &&
                r.AssignmentId.Equals(assignment, StringComparison.OrdinalIgnoreCase)) + 1;

            var record = new SubmissionRecord(Guid.NewGuid(), artifactId, student, assignment, safeName, size, attempt, DateTimeOffset.UtcNow);
            _records.Add(record);
            await File.WriteAllTextAsync(_indexPath, JsonSerializer.Serialize(_records, JsonOpts), ct);
            return record;
        }
        finally { _gate.Release(); }
    }

    public async Task<SubmissionRecord?> GetBySubmissionIdAsync(Guid id, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return _records.FirstOrDefault(r => r.SubmissionId == id); }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<SubmissionRecord>> ListAsync(string? assignmentId, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var q = string.IsNullOrWhiteSpace(assignmentId)
                ? _records
                : _records.Where(r => r.AssignmentId.Equals(assignmentId.Trim(), StringComparison.OrdinalIgnoreCase));
            return q.OrderByDescending(r => r.SubmittedAtUtc).ToList();
        }
        finally { _gate.Release(); }
    }

    public async Task<(SubmissionRecord Record, Stream Content)?> OpenContentAsync(Guid artifactId, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        SubmissionRecord? rec;
        try { rec = _records.FirstOrDefault(r => r.ArtifactId == artifactId); }
        finally { _gate.Release(); }

        var path = Path.Combine(_artifactsDir, artifactId.ToString("N"));
        return rec is not null && File.Exists(path) ? (rec, File.OpenRead(path)) : null;
    }
}
