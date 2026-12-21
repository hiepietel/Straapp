using Microsoft.EntityFrameworkCore;
using Straapp.Application.Abstractions;
using Straapp.Domain.Sync;

namespace Straapp.Persistence.Repositories;

internal sealed class SyncRunRepository(StraappDbContext db) : ISyncRunRepository
{
    public async Task SaveAsync(SyncRun run, CancellationToken ct = default)
    {
        // The sync shares this context: whatever a failed save of its own left behind must not fail this one too.
        db.ChangeTracker.Clear();
        try
        {
            // Adds it while it has no id yet.
            db.SyncRuns.Update(run);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public Task<int> FailRunningAsync(string message, CancellationToken ct = default) =>
        db.SyncRuns
            .Where(r => r.State == SyncRunState.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.State, SyncRunState.Failed)
                .SetProperty(r => r.Message, message), ct);

    public Task DeleteOldestAsync(int keep, CancellationToken ct = default) =>
        NewestFirst.Skip(keep).ExecuteDeleteAsync(ct);

    public async Task<IReadOnlyList<SyncRun>> GetPageAsync(int skip, int take, CancellationToken ct = default) =>
        await NewestFirst.AsNoTracking().Skip(skip).Take(take).ToListAsync(ct);

    private IQueryable<SyncRun> NewestFirst => db.SyncRuns.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id);
}
