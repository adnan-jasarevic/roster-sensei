# Compiled model

The EF Core model of `AppDbContext`, built ahead of time by `dotnet ef dbcontext optimize`. Building the model
at runtime took about 5 s of every start on Render's free CPU; loading this one is close to free.

It's only used with Postgres (`UseRosterSenseiPostgres`), never by the `dotnet ef` tools themselves, and the
SQLite tests build their own model as before.

Whenever the model changes (an entity, a property, `OnModelCreating`, usually together with a new migration),
generate it again from the repository root:

```
Jwt__Key=design-time-only-key-not-used-for-tokens-0000 dotnet ef dbcontext optimize \
  --project RosterSensei.Infrastructure --startup-project RosterSensei.Api \
  --output-dir Persistence/CompiledModel --namespace RosterSensei.Infrastructure.Persistence.CompiledModel
rm RosterSensei.Infrastructure/Persistence/CompiledModel/AppDbContextAssemblyAttributes.cs
```

The last line matters: that file would make EF Core use this Postgres model everywhere, the SQLite tests
included. `CompiledModelTests` fails when this model and the code no longer match.
