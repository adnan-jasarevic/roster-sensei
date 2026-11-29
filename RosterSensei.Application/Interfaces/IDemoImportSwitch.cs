namespace RosterSensei.Application.Interfaces;

// Server-side switch that turns demo import off for every team, for example after a CS2 update
// breaks the demo reader. Read on every request, so a configuration reload applies it without a restart.
public interface IDemoImportSwitch
{
    bool IsPaused { get; }
}
