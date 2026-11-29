using RosterSensei.Application.Interfaces;

namespace RosterSensei.Tests.Infrastructure;

// Stands in for the DemoImport:Paused setting.
public sealed class FakeDemoImportSwitch : IDemoImportSwitch
{
    public bool IsPaused { get; set; }
}
