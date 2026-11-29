namespace RosterSensei.Application.Interfaces;

// The server-side switch that turns demo import off for every team, for example after a CS2 update
// breaks the demo reader. Read on every request, so flipping it needs no restart where the host
// reloads configuration.
public interface IDemoImportSwitch
{
    bool IsPaused { get; }
}
