using System.Net;
using VyshBuild.Contracts;

namespace VyshBuild.FileAnalysisService.Rendering;

public static class ReportHtmlRenderer
{
    public static string RenderBuildCard(BuildReport r)
    {
        var color = r.Passed ? "#22c55e" : "#ef4444";
        var checks = string.Join("", r.Checks.Select(c =>
            $"<li>[{(c.Passed ? "✓" : "✗")}] <b>{E(c.Name)}</b>: {E(c.Details)}</li>"));
        var log = E(string.Join("\n", r.BuildLog));

        return $$"""
<!DOCTYPE html>
<html lang="ru"><head><meta charset="utf-8"><title>ВышBuild — {{E(r.StudentName)}}</title>
<style>
  body { font-family: Segoe UI, sans-serif; background: #0f172a; color: #e2e8f0; padding: 24px; }
  .card { max-width: 760px; margin: 0 auto; background: #1e293b; border-top: 6px solid {{color}}; border-radius: 12px; padding: 24px; }
  .badge { display: inline-block; background: {{color}}; color: #0f172a; font-weight: 700; padding: 4px 12px; border-radius: 999px; }
  pre { background: #020617; padding: 14px; border-radius: 8px; overflow-x: auto; }
</style></head><body>
  <div class="card">
    <span class="badge">{{(r.Passed ? "GREEN · SUCCESS" : "RED · FAILED")}}</span>
    <h2>{{E(r.StudentName)}} — {{E(r.AssignmentId)}} (попытка #{{r.AttemptNumber}})</h2>
    <p>Файл: <b>{{E(r.FileName)}}</b> · {{E(r.Summary)}}</p>
    <ul>{{checks}}</ul>
    <h3>Лог сборки</h3>
    <pre>{{log}}</pre>
  </div>
</body></html>
""";
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);
}
