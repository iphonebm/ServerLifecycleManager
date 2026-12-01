using System.Security.Claims;

namespace ServerLifecycleManager.Application.Workflows;

public static class DirectoryPrincipalTypes
{
	public const string User = "Compte";
	public const string Group = "Groupe";
	public static readonly IReadOnlyList<string> All = [User, Group];
}

public sealed record ResponsibleRoleInfo(Guid Id, string Name, string PrincipalType, string PrincipalName);
public sealed record ResponsibleRoleInput(Guid? Id, string Name, string PrincipalType, string PrincipalName);
public sealed record ResponsibleRoleResult(bool IsSuccess, string Message);

public interface IResponsibleRoleService
{
	Task<IReadOnlyList<ResponsibleRoleInfo>> GetRolesAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
	Task<ResponsibleRoleResult> SaveAsync(ResponsibleRoleInput input, ClaimsPrincipal user, CancellationToken cancellationToken = default);
	Task<ResponsibleRoleResult> DeleteAsync(Guid id, ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
