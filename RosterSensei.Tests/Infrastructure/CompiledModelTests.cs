using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Persistence.CompiledModel;

namespace RosterSensei.Tests.Infrastructure;

// The app runs on the model in Persistence/CompiledModel. If it no longer matches what the entities and
// OnModelCreating describe, it has to be generated again (see the README next to it).
public class CompiledModelTests
{
    // No connection is opened: building and comparing the models needs only the provider.
    private const string NoServer = "Host=localhost;Database=none";

    [Fact]
    public void The_compiled_model_matches_the_code()
    {
        using var fromCode = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(NoServer).Options);
        using var compiled = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(NoServer).UseModel(AppDbContextModel.Instance).Options);

        var expected = fromCode.Model.ToDebugString(MetadataDebugStringOptions.LongDefault);
        var actual = compiled.Model.ToDebugString(MetadataDebugStringOptions.LongDefault);

        Assert.True(expected == actual, "The compiled model is out of date; run dotnet ef dbcontext optimize (see its README).");
    }

    [Fact]
    public void Postgres_contexts_use_the_compiled_model()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseRosterSenseiPostgres(NoServer).Options);

        var core = context.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>();
        Assert.Same(AppDbContextModel.Instance, core?.Model);
    }
}
