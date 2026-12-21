using System.Security.Cryptography;
using System.Text.Json;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AitoGSM.Infrastructure.Access;

public sealed record IssuedCredential(Guid SourceIdentityId, string Token);

/// <summary>
/// Tài khoản, phạm vi quyền, cấp/thu hồi quyền dự án và danh tính máy (ICD-06 §3–4, §6; HN-08; HN-10).
/// Phạm vi luôn đọc lại từ CSDL ở mỗi yêu cầu → thu hồi có hiệu lực ngay (ICD06-T05).
/// </summary>
public sealed class AccessService(AitoDbContext db, TimeProvider clock, IOptions<DemoOptions> demo)
{
    /// <summary>WEB-16: tài khoản demo công khai (mật khẩu đã công khai → không khóa khi nhập sai, chặn tự đổi mật khẩu/MFA).</summary>
    public bool IsDemo(Account a) => demo.Value.IsDemoEmail(a.Email);

    public async Task<bool> IsDemoAsync(Guid accountId, CancellationToken ct) =>
        demo.Value.Enabled && await FindActiveAsync(accountId, ct) is { } a && IsDemo(a);

    private static readonly PasswordHasher<Account> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword(new Account { Email = "x", DisplayName = "x", PasswordHash = "", Role = Roles.CustomerViewer }, "khong-dung");

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static string HashPassword(Account a, string password) => Hasher.HashPassword(a, password);

    /// <summary>Số lần sai liên tiếp trước khi khóa tạm và thời gian khóa (tham số G1-5, cấu hình được).</summary>
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Xác thực email/mật khẩu. Luôn chạy phép băm để không lộ "email có tồn tại" qua thời gian phản hồi.
    /// Sai {MaxFailedLogins} lần liên tiếp → khóa tạm; khi đang khóa trả cùng kết quả "sai" (không lộ trạng thái khóa).
    /// </summary>
    /// <param name="resetFailuresOnSuccess">false khi còn bước MFA phía sau: chỉ xóa bộ đếm sai khi qua ĐỦ hai lớp
    /// (nếu không, kẻ biết mật khẩu thử mã MFA vô hạn vì bộ đếm bị xóa trước mỗi lần thử).</param>
    public async Task<Account?> VerifyPasswordAsync(string email, string password, CancellationToken ct, bool resetFailuresOnSuccess = true)
    {
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.Email == NormalizeEmail(email), ct);
        var result = Hasher.VerifyHashedPassword(acc ?? new Account { Email = "x", DisplayName = "x", PasswordHash = "", Role = Roles.CustomerViewer },
            acc?.PasswordHash ?? DummyHash, password);
        if (acc is null || acc.Status != "active") return null;

        // WEB-16: tài khoản demo – mật khẩu công khai, khóa tạm chỉ giúp người lạ phá demo → không đếm sai, không khóa.
        if (IsDemo(acc)) return result == PasswordVerificationResult.Failed ? null : acc;

        var now = clock.GetUtcNow();
        if (acc.LockoutUntil is { } until && until > now) return null;

        if (result == PasswordVerificationResult.Failed)
        {
            acc.FailedLoginCount++;
            if (acc.FailedLoginCount >= MaxFailedLogins)
            {
                acc.LockoutUntil = now + LockoutDuration;
                acc.FailedLoginCount = 0;
                Audit("he-thong", "account.lockout", "account", acc.AccountId, null, new { until = acc.LockoutUntil }, "login");
            }
            await db.SaveChangesAsync(ct);
            return null;
        }

        if (resetFailuresOnSuccess && (acc.FailedLoginCount != 0 || acc.LockoutUntil is not null))
        {
            acc.FailedLoginCount = 0;
            acc.LockoutUntil = null;
            await db.SaveChangesAsync(ct);
        }
        return acc;
    }

    /// <summary>Đăng nhập thành công đủ các lớp: xóa bộ đếm sai.</summary>
    public async Task ResetFailuresAsync(Account acc, CancellationToken ct)
    {
        if (acc.FailedLoginCount == 0 && acc.LockoutUntil is null) return;
        acc.FailedLoginCount = 0; acc.LockoutUntil = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Mã MFA sai: tính như một lần đăng nhập sai (cùng ngưỡng khóa tạm).</summary>
    public async Task RegisterFailureAsync(Account acc, CancellationToken ct)
    {
        acc.FailedLoginCount++;
        if (acc.FailedLoginCount >= MaxFailedLogins)
        {
            acc.LockoutUntil = clock.GetUtcNow() + LockoutDuration;
            acc.FailedLoginCount = 0;
            Audit("he-thong", "account.lockout", "account", acc.AccountId, null, new { until = acc.LockoutUntil, reason = "mfa" }, "login");
        }
        await db.SaveChangesAsync(ct);
    }

    public Task<Account?> FindActiveAsync(Guid accountId, CancellationToken ct) =>
        db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.AccountId == accountId && a.Status == "active", ct);

    public async Task<AccessScope?> GetScopeAsync(Guid accountId, CancellationToken ct)
    {
        var acc = await FindActiveAsync(accountId, ct);
        if (acc is null) return null;
        if (acc.Role == Roles.AitogyAdmin) return new AccessScope(acc.AccountId, acc.Role, new HashSet<Guid>());
        var now = clock.GetUtcNow();
        // Chỉ dự án đang được cấp VÀ thuộc đúng khách hàng của tài khoản (phòng thủ hai lớp cùng trigger CSDL).
        var projects = await (from g in db.ProjectGrants.AsNoTracking()
                              join p in db.Projects.AsNoTracking() on g.ProjectId equals p.ProjectId
                              where g.AccountId == accountId && g.SupersededAt == null && g.EffectiveFrom <= now
                                    && (g.EffectiveTo == null || g.EffectiveTo > now) && p.CustomerId == acc.CustomerId
                              select g.ProjectId).Distinct().ToListAsync(ct);
        return new AccessScope(acc.AccountId, acc.Role, projects.ToHashSet());
    }

    /// <summary>Cấp quyền xem + tải một dự án cho tài khoản khách hàng (chỉ dự án của chính khách hàng đó).</summary>
    public async Task<(ProjectGrant? Grant, IReadOnlyList<string> Errors)> GrantAsync(
        AccessScope actor, Guid accountId, Guid projectId, string reason, string correlationId, CancellationToken ct)
    {
        var target = await FindActiveAsync(accountId, ct);
        if (target is null) return (null, ["Tài khoản không tồn tại hoặc không hoạt động"]);
        if (target.Role != Roles.CustomerViewer) return (null, ["Chỉ cấp quyền dự án cho tài khoản khách hàng; tài khoản AITOGY đã có toàn quyền"]);
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.ProjectId == projectId, ct);
        if (project is null) return (null, ["Dự án không tồn tại"]);
        if (project.CustomerId != target.CustomerId) return (null, ["Dự án không thuộc khách hàng của tài khoản này"]);

        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await CloseOpenGrantsAsync(accountId, projectId, now, ct);
        var grant = new ProjectGrant
        {
            GrantId = Guid.CreateVersion7(), AccountId = accountId, ProjectId = projectId,
            EffectiveFrom = now, RecordedAt = now, GrantedBy = actor.AccountId.ToString(), ChangeReason = reason,
        };
        db.ProjectGrants.Add(grant);
        Audit(actor.AccountId.ToString(), "grant.set", "project_grant", grant.GrantId, projectId, new { accountId, reason }, correlationId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (grant, []);
    }

    public async Task<bool> RevokeGrantAsync(AccessScope actor, Guid accountId, Guid projectId, string reason, string correlationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var closed = await CloseOpenGrantsAsync(accountId, projectId, now, ct);
        if (closed == 0) return false;
        Audit(actor.AccountId.ToString(), "grant.revoke", "project_grant", null, projectId, new { accountId, reason }, correlationId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task<int> CloseOpenGrantsAsync(Guid accountId, Guid projectId, DateTimeOffset now, CancellationToken ct)
    {
        var open = await db.ProjectGrants
            .Where(g => g.AccountId == accountId && g.ProjectId == projectId && g.SupersededAt == null && (g.EffectiveTo == null || g.EffectiveTo > now))
            .ToListAsync(ct);
        foreach (var g in open) g.EffectiveTo = g.EffectiveFrom < now ? now : g.EffectiveFrom.AddTicks(1);
        await db.SaveChangesAsync(ct);
        return open.Count;
    }

    /// <summary>Cấp danh tính máy cho collector. Token chỉ trả về MỘT lần; CSDL chỉ lưu bản băm.</summary>
    public async Task<IssuedCredential> IssueCredentialAsync(AccessScope actor, Guid projectId, string displayName, string correlationId, CancellationToken ct)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var identity = new SourceIdentity
        {
            SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = displayName, SecretHash = IngestionService.HashToken(token),
        };
        db.SourceIdentities.Add(identity);
        Audit(actor.AccountId.ToString(), "credential.issue", "source_identity", identity.SourceIdentityId, projectId, new { displayName }, correlationId);
        await db.SaveChangesAsync(ct);
        return new IssuedCredential(identity.SourceIdentityId, token);
    }

    public async Task<SourceIdentity?> FindCredentialAsync(Guid sourceIdentityId, CancellationToken ct) =>
        await db.SourceIdentities.AsNoTracking().SingleOrDefaultAsync(s => s.SourceIdentityId == sourceIdentityId, ct);

    public async Task RevokeCredentialAsync(AccessScope actor, Guid sourceIdentityId, string reason, string correlationId, CancellationToken ct)
    {
        var s = await db.SourceIdentities.SingleAsync(x => x.SourceIdentityId == sourceIdentityId, ct);
        s.Status = "revoked";
        s.RevokedAt = clock.GetUtcNow();
        Audit(actor.AccountId.ToString(), "credential.revoke", "source_identity", s.SourceIdentityId, s.ProjectId, new { reason }, correlationId);
        await db.SaveChangesAsync(ct);
    }

    public void Audit(string actor, string action, string targetKind, Guid? targetId, Guid? projectId, object? detail, string correlationId) =>
        db.AuditEvents.Add(new AuditEvent
        {
            AuditId = Guid.CreateVersion7(), At = clock.GetUtcNow(), Actor = actor, Action = action, TargetKind = targetKind,
            TargetId = targetId, ProjectId = projectId, CorrelationId = correlationId,
            Detail = detail is null ? null : JsonSerializer.SerializeToDocument(detail),
        });
}
