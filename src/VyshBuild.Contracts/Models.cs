namespace VyshBuild.Contracts;

public sealed record SubmissionRecord(
    Guid SubmissionId,
    Guid ArtifactId,
    string StudentName,
    string AssignmentId,
    string FileName,
    long FileSizeBytes,
    int AttemptNumber,
    DateTimeOffset SubmittedAtUtc);

public sealed record AnalyzeRequest(
    Guid SubmissionId,
    Guid ArtifactId,
    string StudentName,
    string AssignmentId,
    string FileName,
    int AttemptNumber);

public sealed record BuildCheckResult(string Name, bool Passed, string Details);

public sealed record BuildReport(
    Guid ReportId,
    Guid SubmissionId,
    Guid ArtifactId,
    string StudentName,
    string AssignmentId,
    string FileName,
    int AttemptNumber,
    string Status,
    bool Passed,
    string Summary,
    IReadOnlyList<BuildCheckResult> Checks,
    IReadOnlyList<string> BuildLog,
    DateTimeOffset AnalyzedAtUtc);

public sealed record AssignmentReportsSummary(
    string AssignmentId,
    int TotalSubmissions,
    int GreenCount,
    int RedCount,
    double PassRatePercent,
    IReadOnlyList<BuildReport> Reports);

public sealed record SubmissionWithReportResponse(
    SubmissionRecord Submission,
    BuildReport Report,
    string ReportCardUrl);

public sealed record ApiErrorResponse(
    string Service,
    string Error,
    string Details,
    Guid? SubmissionId = null,
    Guid? ArtifactId = null);
