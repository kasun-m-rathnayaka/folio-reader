using Folio.Domain.Entities;
using Folio.Domain.Enums;

namespace Folio.Application.Common.Interfaces;

/// <summary>
/// Repository interface for background job queuing and monitoring.
/// </summary>
public interface IJobRepository
{
    Task<Job?> GetNextPendingJobAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Job>> GetActiveJobsAsync(CancellationToken cancellationToken = default);
    Task AddAsync(Job job, CancellationToken cancellationToken = default);
    void Update(Job job);
    /// <summary>Puts jobs left Running by a crash or a closed window back in the queue; returns how many.</summary>
    Task<int> RequeueInterruptedJobsAsync(CancellationToken cancellationToken = default);
}

