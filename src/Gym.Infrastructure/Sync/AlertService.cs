using System.Text.Json;
using Gym.Infrastructure.Services;

namespace Gym.Infrastructure.Sync;

/// <summary>The admin's alerts (Admin app, Dashboard) and the member change log (Admin app, Members).</summary>
public sealed class AlertService(GymDbContext db, GymClock clock)
{
    public const int MaxAlerts = 200;
    public const int MaxChanges = 200;

    /// <summary>The data of an entry that edits nothing (an older Admin app shows it as "no field changed").</summary>
    private static readonly UpdateMemberRequest NoEdit = new("", "");

    /// <summary>The alerts, newest first; without <paramref name="includeResolved"/> only the ones not marked as seen.</summary>
    public async Task<IReadOnlyList<AlertDto>> ListAsync(bool includeResolved, CancellationToken ct = default)
    {
        var alerts = await db.SyncAlerts.AsNoTracking()
            .Where(a => includeResolved || a.ResolvedAt == null)
            .OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Take(MaxAlerts)
            .ToListAsync(ct);

        var memberIds = alerts.Where(a => a.MemberId is not null).Select(a => a.MemberId!.Value).Distinct().ToList();
        var productIds = alerts.Where(a => a.ProductId is not null).Select(a => a.ProductId!.Value).Distinct().ToList();
        var staffIds = alerts.Where(a => a.StaffId is not null).Select(a => a.StaffId!.Value).Distinct().ToList();
        var members = await db.Members.AsNoTracking()
            .Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, m.MemberNo, m.FirstName, m.FatherName, m.LastName })
            .ToDictionaryAsync(m => m.Id, ct);
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.NameEn, p.NameAr })
            .ToDictionaryAsync(p => p.Id, ct);
        var staff = await db.Staff.AsNoTracking()
            .Where(s => staffIds.Contains(s.Id))
            .Select(s => new { s.Id, s.FullName })
            .ToDictionaryAsync(s => s.Id, s => s.FullName, ct);

        return alerts.Select(a =>
        {
            var member = a.MemberId is { } memberId && members.TryGetValue(memberId, out var m) ? m : null;
            var product = a.ProductId is { } productId && products.TryGetValue(productId, out var p) ? p : null;
            return new AlertDto(
                a.Id,
                a.Kind,
                a.At,
                a.Station,
                a.MemberId,
                member is null ? null : Member.JoinNames(member.FirstName, member.FatherName, member.LastName),
                member?.MemberNo,
                a.ProductId,
                product?.NameEn,
                product?.NameAr,
                a.StaffId is { } staffId ? staff.GetValueOrDefault(staffId) : null,
                a.OpKind,
                a.Code,
                a.Detail,
                a.ResolvedAt);
        }).ToList();
    }

    /// <summary>Marks an alert as seen (it leaves the dashboard list; it stays in the history).</summary>
    public async Task ResolveAsync(long id, int staffId, CancellationToken ct = default)
    {
        var alert = await db.SyncAlerts.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new NotFoundException("alert_not_found", $"Alert {id} does not exist.");
        if (alert.ResolvedAt is null)
        {
            alert.ResolvedAt = clock.UtcNow;
            alert.ResolvedById = staffId;
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>The member's change log, newest first: the edits of his data, and the renewals whose start day was chosen.</summary>
    public async Task<IReadOnlyList<MemberChangeDto>> MemberChangesAsync(Guid memberId, CancellationToken ct = default)
    {
        if (!await db.Members.AnyAsync(m => m.Id == memberId, ct))
        {
            throw new NotFoundException("member_not_found", $"Member {memberId} does not exist.");
        }

        var changes = await db.MemberChanges.AsNoTracking()
            .Where(c => c.MemberId == memberId)
            .OrderByDescending(c => c.EditedAt).ThenByDescending(c => c.Id)
            .Take(MaxChanges)
            .ToListAsync(ct);
        var entityId = memberId.ToString();
        var starts = await db.AuditLog.AsNoTracking()
            .Where(a => a.Entity == AuditEntities.Member && a.EntityId == entityId && a.Action == AuditActions.RenewalStart)
            .OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Take(MaxChanges)
            .ToListAsync(ct);
        var staffIds = changes.Select(c => c.StaffId).Concat(starts.Select(a => a.StaffId)).OfType<int>().Distinct().ToList();
        var staff = await db.Staff.AsNoTracking()
            .Where(s => staffIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        return changes.Select(c => new MemberChangeDto(
                c.Id,
                c.MemberId,
                c.EditedAt,
                c.RecordedAt,
                c.Station,
                c.StaffId is { } staffId ? staff.GetValueOrDefault(staffId) : null,
                c.Outcome,
                JsonSerializer.Deserialize<UpdateMemberRequest>(c.Values, GymJson.Options)!,
                c.Previous is { } previous ? JsonSerializer.Deserialize<UpdateMemberRequest>(previous, GymJson.Options) : null))
            .Concat(starts
                .Select(a => (Entry: a, Start: RenewalStartDetail.Read(a.Detail)))
                .Where(x => x.Start is not null)
                .Select(x => new MemberChangeDto(
                    x.Entry.Id,
                    memberId,
                    x.Entry.At,
                    x.Entry.At,
                    x.Entry.Station,
                    x.Entry.StaffId is { } by ? staff.GetValueOrDefault(by) : null,
                    MemberChangeOutcomes.Applied,
                    NoEdit,
                    NoEdit,
                    x.Start)))
            .OrderByDescending(c => c.EditedAt)
            .Take(MaxChanges)
            .ToList();
    }
}
