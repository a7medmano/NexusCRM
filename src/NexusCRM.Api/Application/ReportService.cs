using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Caching;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>
/// The pipeline report, cached per tenant in Redis for a minute. Two rules make the numbers
/// trustworthy: totals are grouped by currency (EGP is never added to USD), and every write that
/// touches a deal invalidates the key, so the cache can only ever make a read faster.
/// </summary>
public sealed class ReportService(AppDbContext dbContext, DashboardCache dashboardCache, TimeProvider timeProvider)
{
    public async Task<PipelineReportResponse> GetAsync(bool refresh, CancellationToken cancellationToken)
    {
        var tenantId = dbContext.CurrentTenantId;

        if (!refresh)
        {
            var cached = await dashboardCache.GetAsync<PipelineReportResponse>(tenantId, cancellationToken);
            if (cached is not null)
            {
                return cached with { ServedFromCache = true };
            }
        }

        var report = await BuildAsync(cancellationToken);
        await dashboardCache.SetAsync(tenantId, report, cancellationToken);
        return report;
    }

    private async Task<PipelineReportResponse> BuildAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        var facts = await dbContext.Deals
            .AsNoTracking()
            .Select(deal => new DealFact(deal.Stage, deal.AmountMinor, deal.Currency))
            .ToListAsync(cancellationToken);

        var overdue = await dbContext.Activities
            .AsNoTracking()
            .CountAsync(activity => activity.CompletedAt == null && activity.DueAt < now, cancellationToken);

        var open = facts.Where(fact => fact.Stage is not (DealStage.Won or DealStage.Lost)).ToList();
        var won = facts.Where(fact => fact.Stage == DealStage.Won).ToList();
        var lost = facts.Where(fact => fact.Stage == DealStage.Lost).ToList();

        var currencies = facts
            .Select(fact => fact.Currency)
            .Distinct()
            .OrderBy(currency => currency, StringComparer.Ordinal)
            .ToList();

        var totals = currencies
            .Select(currency =>
            {
                var openAmount = open.Where(fact => fact.Currency == currency).Sum(fact => fact.AmountMinor);
                var wonAmount = won.Where(fact => fact.Currency == currency).Sum(fact => fact.AmountMinor);

                return new CurrencyTotal(
                    currency,
                    openAmount,
                    wonAmount,
                    Money.Format(openAmount, currency),
                    Money.Format(wonAmount, currency));
            })
            .ToList();

        var stages = facts
            .GroupBy(fact => new { fact.Stage, fact.Currency })
            .OrderBy(group => group.Key.Stage)
            .ThenBy(group => group.Key.Currency, StringComparer.Ordinal)
            .Select(group =>
            {
                var amount = group.Sum(fact => fact.AmountMinor);
                return new StageTotal(
                    group.Key.Stage,
                    group.Key.Currency,
                    group.Count(),
                    amount,
                    Money.Format(amount, group.Key.Currency));
            })
            .ToList();

        return new PipelineReportResponse(
            now,
            ServedFromCache: false,
            open.Count,
            won.Count,
            lost.Count,
            overdue,
            totals,
            stages);
    }

    private sealed record DealFact(DealStage Stage, long AmountMinor, string Currency);
}
