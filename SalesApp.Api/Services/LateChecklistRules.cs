using SalesApp.DTOs;
using SalesApp.Models;

namespace SalesApp.Services
{
    public enum ContactSituation
    {
        NoContact,
        NoResponse,
        Effective
    }

    /// <summary>Minimal view of a checklist item needed to compute stats.</summary>
    public readonly record struct ChecklistItemSnapshot(LateChecklistOutcome Outcome, ContactSituation Situation);

    /// <summary>Who may see which checklist items. Global = superadmin.</summary>
    public sealed record LateChecklistScope(bool IsGlobal, IReadOnlySet<Guid> UserIds, IReadOnlySet<int> InternalIds);

    /// <summary>Pure rules for the late checklist (no I/O).</summary>
    public static class LateChecklistRules
    {
        public static DateTime MonthStartUtc(DateTime nowUtc) =>
            new(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Counts distinct calendar months a contract was late within the last 12 months.</summary>
        public static int CountLateMonthsLastYear(IEnumerable<(DateTime OpenedAt, DateTime? ClosedAt)> cycles, DateTime nowUtc)
        {
            var windowStart = MonthStartUtc(nowUtc.AddMonths(-11));
            var windowEnd = MonthStartUtc(nowUtc);
            var months = new HashSet<(int Year, int Month)>();

            foreach (var (openedAt, closedAt) in cycles)
            {
                var start = MonthStartUtc(openedAt);
                if (start < windowStart) start = windowStart;
                var end = MonthStartUtc(closedAt ?? nowUtc);
                if (end > windowEnd) end = windowEnd;

                for (var cur = start; cur <= end; cur = cur.AddMonths(1))
                    months.Add((cur.Year, cur.Month));
            }
            return months.Count;
        }

        public static int DaysLate(DateTime openedAtUtc, DateTime nowUtc) =>
            Math.Max(0, (int)(nowUtc.Date - openedAtUtc.Date).TotalDays);

        /// <summary>Funnel position: any effective contact wins; otherwise any attempt means "no response"; else none.</summary>
        public static ContactSituation SituationOf(IEnumerable<ContactResult> results)
        {
            var list = results.ToList();
            if (list.Count == 0) return ContactSituation.NoContact;
            return list.Contains(ContactResult.Effective) ? ContactSituation.Effective : ContactSituation.NoResponse;
        }

        public static bool IsVisible(LateChecklistScope scope, int? sellerInternalId, IEnumerable<Guid> assignedUserIds)
        {
            if (scope.IsGlobal) return true;
            if (sellerInternalId.HasValue && scope.InternalIds.Contains(sellerInternalId.Value)) return true;
            return assignedUserIds.Any(scope.UserIds.Contains);
        }

        public static double Pct(int part, int whole) =>
            whole == 0 ? 0 : Math.Round(part * 100.0 / whole, 1);

        public static LateChecklistStatsRowDto BuildRow(Guid? userId, string name, IReadOnlyCollection<ChecklistItemSnapshot> items)
        {
            var late = items.Count;
            var effective = items.Count(i => i.Situation == ContactSituation.Effective);
            var noResponse = items.Count(i => i.Situation == ContactSituation.NoResponse);
            var contacted = effective + noResponse;
            var recovered = items.Count(i => i.Outcome == LateChecklistOutcome.Recovered);

            return new LateChecklistStatsRowDto
            {
                UserId = userId,
                Name = name,
                Late = late,
                Contacted = contacted,
                NoContact = late - contacted,
                Effective = effective,
                NoResponse = noResponse,
                Recovered = recovered,
                Lost = items.Count(i => i.Outcome == LateChecklistOutcome.Lost),
                ContactedPct = Pct(contacted, late),
                EffectivePct = Pct(effective, contacted),
                NoResponsePct = Pct(noResponse, contacted),
                RecoveredPct = Pct(recovered, late)
            };
        }

        /// <summary>Validates who the caller can assign. Returns an error message or null when valid.</summary>
        public static string? ValidateAssignees(bool isSuperAdmin, IReadOnlySet<Guid> allowedAssignees, IEnumerable<Guid> requested)
        {
            if (isSuperAdmin) return null;
            return requested.All(allowedAssignees.Contains)
                ? null
                : "Só é possível atribuir você mesmo ou subordinados diretos.";
        }
    }
}
