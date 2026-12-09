using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Persistence;

/// <summary>Nobody signed in. For design-time DbContext factories (`dotnet ef migrations add`).</summary>
public sealed class NoCurrentUser : ICurrentUser
{
    public UserId? UserId => null;

    public string? UserName => null;

    public TenantId? TenantId => null;
}
