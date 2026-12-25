namespace Scorecard.Domain.Jobs;

/// <summary>BR-4: AKTİF → TAMAMLANDI | İPTAL; a closed job is never reopened.</summary>
public enum JobStatus
{
    Active = 1,
    Completed = 2,
    Cancelled = 3,
}
