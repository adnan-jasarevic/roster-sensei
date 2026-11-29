using RosterSensei.Application.Interfaces;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace RosterSensei.Tests.Infrastructure;

// Passes every call on to the real repository, but runs an action right before each manager write,
// to put a concurrent change in the gap between a service's checks and its save.
public class RaceTeamRepository : DispatchProxy
{
    private ITeamRepository _inner = null!;
    private Action _beforeManagerWrite = null!;

    public static ITeamRepository Wrap(ITeamRepository inner, Action beforeManagerWrite)
    {
        var proxy = Create<ITeamRepository, RaceTeamRepository>();
        var race = (RaceTeamRepository)(object)proxy;
        race._inner = inner;
        race._beforeManagerWrite = beforeManagerWrite;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name == nameof(ITeamRepository.WriteAsManagerAsync))
            _beforeManagerWrite();

        try
        {
            return targetMethod.Invoke(_inner, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Throw(ex.InnerException);
            throw;
        }
    }
}
