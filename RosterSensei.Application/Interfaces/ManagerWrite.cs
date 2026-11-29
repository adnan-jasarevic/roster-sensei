namespace RosterSensei.Application.Interfaces;

// The result of ITeamRepository.WriteAsManagerAsync: how it ended, and what the write returned when it ran.
public readonly record struct ManagerWrite<T>(WriteOutcome Outcome, T? Value)
{
    public bool Done => Outcome == WriteOutcome.Done;
}
