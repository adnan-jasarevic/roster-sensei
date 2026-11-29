using RosterSensei.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace RosterSensei.Infrastructure.Services;

// DemoImport:Paused in configuration (appsettings or the DemoImport__Paused environment variable).
public sealed class ConfigurationDemoImportSwitch : IDemoImportSwitch
{
    private readonly IConfiguration _configuration;

    public ConfigurationDemoImportSwitch(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool IsPaused => _configuration.GetValue<bool>("DemoImport:Paused");
}
