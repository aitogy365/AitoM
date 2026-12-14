using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Assistant;

/// <summary>Cấu hình Trợ lý AI (mục "Assistant"; khóa API đặt qua biến môi trường Assistant__ApiKey – không ghi vào kho mã).</summary>
public sealed class AssistantOptions
{
    public string? ApiKey { get; set; }
    /// <summary>Mặc định Claude Opus 5.5; có thể đổi sang claude-sonnet-5-5 / claude-haiku-5-5 để giảm chi phí (quyết định của chủ dự án).</summary>
    public string Model { get; set; } = "claude-opus-5-5";
    public int DailyLimitPerUser { get; set; } = 60;
    public int MaxQuestionChars { get; set; } = 800;
    public static AssistantOptions From(IConfiguration c) => c.GetSection("Assistant").Get<AssistantOptions>() ?? new AssistantOptions();
    public bool Configured => !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed record AskTurn(string From, string Text);
public sealed record AskIn(string Question, string? Route, List<string>? Where, List<string>? Tips, string? Lang, List<AskTurn>? History);
public sealed record AiAction(string Label, string Route, string Kb);
public sealed record AiAnswer(string Answer, List<string> Steps, List<AiAction> Actions);

/// <summary>Đếm lượt/ngày/người trong bộ nhớ (giới hạn lạm dụng; số liệu tính phí ở ops.assistant_usage).</summary>
public sealed class AssistantLimiter
{
    private readonly ConcurrentDictionary<string, int> _n = new();
    public bool TryHit(Guid account, DateOnly day, int limit) => TryHit($"ai:{account:N}", day, limit);
    public bool TryHit(string key, DateOnly day, int limit)
    {
        var k = $"{day:yyyyMMdd}:{key}";
        var v = _n.AddOrUpdate(k, 1, (_, x) => x + 1);
        if (_n.Count > 20_000) foreach (var old in _n.Keys.Where(x => !x.StartsWith($"{day:yyyyMMdd}:", StringComparison.Ordinal)).ToList()) _n.TryRemove(old, out _);
        return v <= limit;
    }
}

/// <summary>
/// Trợ lý AI (Claude) cho AitoMonitoring – dịch vụ trả phí theo khách hàng (chủ dự án 29/11/2026).
/// Chỉ gửi: câu hỏi, vị trí màn hình, việc cần làm hiện trên màn hình, vai trò, vài lượt hỏi gần nhất – KHÔNG gửi số liệu quan trắc.
/// Bộ tri thức /assist-kb.json (cùng nguồn với trợ lý ngoại tuyến) nằm trong system prompt, có prompt caching.
/// Trả lời theo lược đồ JSON cố định; tuyến điều hướng chỉ được lấy từ danh sách tuyến của bộ tri thức (lọc lại phía máy chủ).
/// </summary>
public sealed class AssistantAi(AssistantOptions o, ILogger<AssistantAi> log)
{
    private static readonly SemaphoreSlim KbLock = new(1, 1);
    private static (string Path, DateTime Stamp, string Text, HashSet<string> Routes, HashSet<string> Ids)? _kb;

    /// <summary>Bộ tri thức dạng chữ gọn cho system prompt (bỏ các bước chỉ tay); đọc lại khi tệp đổi.</summary>
    public static async Task<(string Text, HashSet<string> Routes, HashSet<string> Ids)?> KnowledgeAsync(string? webRoot)
    {
        if (webRoot is null) return null;
        var path = Path.Combine(webRoot, "assist-kb.json");
        if (!File.Exists(path)) return null;
        var stamp = File.GetLastWriteTimeUtc(path);
        if (_kb is { } c && c.Path == path && c.Stamp == stamp) return (c.Text, c.Routes, c.Ids);
        await KbLock.WaitAsync();
        try
        {
            var root = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
            var sb = new StringBuilder();
            var routes = new HashSet<string>(StringComparer.Ordinal) { "ban-do", "du-lieu", "du-lieu/phan-tich", "du-lieu/bao-cao", "cai-dat", "tools" };
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var it in root["items"]!.AsArray())
            {
                var kind = it!["kind"]!.GetValue<string>();
                if (kind is "ui" or "note") continue; // nhãn giao diện tự động – quá nhiều cho system prompt; trợ lý ngoại tuyến vẫn dùng
                var id = it["id"]!.GetValue<string>(); ids.Add(id);
                var route = it["route"]?.GetValue<string>();
                if (route is not null) routes.Add(route);
                sb.Append("## [").Append(id).Append("] ").Append(it["title"]!["vi"]).Append(" | ").Append(it["title"]!["en"]).Append('\n');
                sb.Append("kind=").Append(it["kind"]).Append("; role=").Append(it["role"]).Append("; route=").Append(route ?? "-").Append("; showMe=").Append(it["tour"] is JsonArray { Count: > 0 } ? "yes" : "no").Append('\n');
                sb.Append(it["answer"]!["vi"]).Append('\n');
                foreach (var st in it["steps"]!.AsArray()) sb.Append("- ").Append(st!["vi"]).Append('\n');
                sb.Append('\n');
            }
            _kb = (path, stamp, sb.ToString(), routes, ids);
            return (_kb.Value.Text, routes, ids);
        }
        finally { KbLock.Release(); }
    }

    private const string Rules = """
        Bạn là Trợ lý của phần mềm AitoMonitoring (quan trắc công trình: đập, nền đắp, hố đào, kết cấu; cảm biến dây rung, datalogger, máy thu thập, cảnh báo, báo cáo, Tools tính toán, AitoGeoConvert) do Aitogy Co.,Ltd phát triển.
        Nhiệm vụ: hiểu ý người dùng, trả lời ngắn gọn – chính xác – dễ làm theo, chỉ đúng màn hình và từng bước thao tác.

        Nguyên tắc:
        - Chỉ dựa vào BỘ TRI THỨC dưới đây và ngữ cảnh màn hình được gửi kèm. Không bịa tính năng, nút, menu hay con số không có trong bộ tri thức. Không chắc thì nói rõ và đề nghị gọi hỗ trợ +84 867 751 331.
        - Trả lời bằng ngôn ngữ của người dùng (mặc định tiếng Việt; nếu lang = en thì tiếng Anh). Văn phong thân thiện, chuyên nghiệp, không dài dòng.
        - Người dùng vai trò "viewer" (khách hàng) KHÔNG có menu Cài đặt: không hướng dẫn họ thao tác trong Cài đặt; nếu cần, đề nghị liên hệ AITOGY.
        - Câu hỏi kỹ thuật chuyên môn (địa kỹ thuật, trắc địa, cảm biến) được trả lời ngắn theo hiểu biết chung, nhưng mọi thao tác trên phần mềm phải theo bộ tri thức.
        - Không yêu cầu và không lặp lại mật khẩu, khóa bí mật hay dữ liệu cá nhân.
        - "steps": các bước thao tác cụ thể (tối đa 8), mỗi bước một câu; để trống nếu không cần.
        - "actions": tối đa 3 nút. Mỗi nút có "label" ngắn; "route" là một tuyến CÓ TRONG bộ tri thức (trường route=…) để mở màn hình, hoặc chuỗi rỗng; "kb" là id mục có showMe=yes để chỉ tay từng bước, hoặc chuỗi rỗng. Không tạo tuyến mới.
        """;

    private static readonly Dictionary<string, JsonElement> Schema = new()
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        ["required"] = JsonSerializer.SerializeToElement(new[] { "answer", "steps", "actions" }),
        ["properties"] = JsonSerializer.SerializeToElement(new
        {
            answer = new { type = "string" },
            steps = new { type = "array", items = new { type = "string" } },
            actions = new
            {
                type = "array",
                items = new
                {
                    type = "object", additionalProperties = false, required = new[] { "label", "route", "kb" },
                    properties = new { label = new { type = "string" }, route = new { type = "string" }, kb = new { type = "string" } },
                },
            },
        }),
    };

    public sealed record Result(AiAnswer? Answer, long InputTokens, long OutputTokens, long CacheRead, string? Error);

    public async Task<Result> AskAsync(AskIn q, string role, string? webRoot, CancellationToken ct)
    {
        var kb = await KnowledgeAsync(webRoot);
        if (kb is null) return new(null, 0, 0, 0, "Thiếu bộ tri thức assist-kb.json");
        var client = new AnthropicClient { ApiKey = o.ApiKey };
        var ctx = new StringBuilder();
        ctx.Append("NGỮ CẢNH\nlang=").Append(q.Lang == "en" ? "en" : "vi").Append("; role=").Append(role).Append('\n');
        ctx.Append("Màn hình đang mở: ").Append(q.Route ?? "-").Append(" (").Append(string.Join(" › ", q.Where ?? [])).Append(")\n");
        if (q.Tips is { Count: > 0 }) ctx.Append("Việc cần làm đang hiện trên màn hình: ").Append(string.Join(" | ", q.Tips.Take(8))).Append('\n');
        if (q.History is { Count: > 0 })
        {
            ctx.Append("Hội thoại gần đây:\n");
            foreach (var h in q.History.TakeLast(6)) ctx.Append(h.From == "me" ? "Người dùng: " : "Trợ lý: ").Append(Clip(h.Text, 400)).Append('\n');
        }
        ctx.Append("\nCÂU HỎI: ").Append(Clip(q.Question, o.MaxQuestionChars));
        try
        {
            var resp = await client.Messages.Create(new MessageCreateParams
            {
                Model = o.Model,
                MaxTokens = 4000,
                OutputConfig = new OutputConfig { Effort = Effort.Low, Format = new JsonOutputFormat { Schema = Schema } },
                System = new List<TextBlockParam>
                {
                    new() { Text = Rules + "\n\nBỘ TRI THỨC AitoMonitoring\n\n" + kb.Value.Text, CacheControl = new CacheControlEphemeral() },
                },
                Messages = [new UserMessageParam { Content = ctx.ToString() }],
            }, ct);
            long inT = resp.Usage.InputTokens, outT = resp.Usage.OutputTokens, cr = resp.Usage.CacheReadInputTokens ?? 0;
            if (resp.StopReason == StopReason.Refusal) return new(null, inT, outT, cr, "Mô hình từ chối câu hỏi này");
            var text = string.Concat(resp.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
            var a = JsonSerializer.Deserialize<AiAnswer>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (a is null) return new(null, inT, outT, cr, "Trả lời không đúng định dạng");
            // chỉ giữ tuyến/mục có thật trong bộ tri thức
            var acts = a.Actions.Where(x => (x.Route.Length > 0 && kb.Value.Routes.Contains(x.Route)) || (x.Kb.Length > 0 && kb.Value.Ids.Contains(x.Kb)))
                .Select(x => x with { Route = kb.Value.Routes.Contains(x.Route) ? x.Route : "", Kb = kb.Value.Ids.Contains(x.Kb) ? x.Kb : "" }).Take(3).ToList();
            return new(a with { Steps = a.Steps.Take(8).ToList(), Actions = acts }, inT, outT, cr, null);
        }
        catch (AnthropicRateLimitException ex) { log.LogWarning(ex, "Trợ lý AI: giới hạn tốc độ"); return new(null, 0, 0, 0, "Dịch vụ AI đang bận – dùng trợ lý ngoại tuyến"); }
        catch (AnthropicApiException ex) { log.LogWarning(ex, "Trợ lý AI: lỗi API"); return new(null, 0, 0, 0, "Dịch vụ AI tạm lỗi – dùng trợ lý ngoại tuyến"); }
        catch (AnthropicIOException ex) { log.LogWarning(ex, "Trợ lý AI: lỗi mạng"); return new(null, 0, 0, 0, "Không kết nối được dịch vụ AI"); }
        catch (JsonException ex) { log.LogWarning(ex, "Trợ lý AI: JSON"); return new(null, 0, 0, 0, "Trả lời không đúng định dạng"); }
    }

    private static string Clip(string s, int n) => s.Length > n ? s[..n] : s;

    /// <summary>Ghi lượt dùng theo tháng (tính phí).</summary>
    public static async Task RecordAsync(AitoDbContext db, string customerKey, DateTimeOffset now, Result r, CancellationToken ct)
    {
        var month = new DateOnly(now.Year, now.Month, 1);
        var u = await db.AssistantUsage.SingleOrDefaultAsync(x => x.Month == month && x.CustomerKey == customerKey, ct);
        if (u is null) { u = new AssistantUsage { Month = month, CustomerKey = customerKey }; db.AssistantUsage.Add(u); }
        u.Questions++; u.InputTokens += r.InputTokens; u.OutputTokens += r.OutputTokens; u.CacheReadTokens += r.CacheRead; u.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
    }
}
