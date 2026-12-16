namespace RosterSensei.Api.RateLimiting;

// Leaves an endpoint out of the per-user change limit (see RateLimits). Only for endpoints that overwrite a
// bounded amount of the user's own data, like availability painting, where quick bursts are normal use.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SkipChangeLimitAttribute : Attribute
{
}
