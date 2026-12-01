using System.Data;
using System.Security.Claims;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Workflows;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class ResponsibleRoleService(ServerLifecycleManagerDbContext dbContext, ILogger<ResponsibleRoleService> logger) : IResponsibleRoleService
{
	public async Task<IReadOnlyList<ResponsibleRoleInfo>> GetRolesAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		if (AdministratorName(user) is null)
		{
			throw new UnauthorizedAccessException("La gestion des rôles est réservée aux administrateurs.");
		}

		return await dbContext.ResponsibleRoles.AsNoTracking().OrderBy(role => role.Name)
			.Select(role => new ResponsibleRoleInfo(role.Id, role.Name, role.PrincipalType, role.PrincipalName))
			.ToListAsync(cancellationToken);
	}

	public async Task<ResponsibleRoleResult> SaveAsync(ResponsibleRoleInput input, ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		var userName = AdministratorName(user);
		if (userName is null) return new(false, "La gestion des rôles est réservée aux administrateurs.");
		var name = input.Name?.Trim() ?? string.Empty;
		var principal = input.PrincipalName?.Trim() ?? string.Empty;
		if (name.Length is < 1 or > 50 || name.Any(char.IsControl)) return new(false, "Le nom du rôle est obligatoire et limité à 50 caractères.");
		if (!DirectoryPrincipalTypes.All.Contains(input.PrincipalType)) return new(false, "Sélectionnez un compte ou un groupe AD.");
		var slash = principal.IndexOf('\\');
		if (principal.Length > 256 || slash <= 0 || slash == principal.Length - 1 || principal.LastIndexOf('\\') != slash || principal.Any(char.IsControl))
			return new(false, "Renseignez le compte ou groupe au format DOMAINE\\nom.");
		if (WorkflowRoles.All.Any(role => string.Equals(role, name, StringComparison.OrdinalIgnoreCase)))
			return new(false, "Ce nom est réservé à un rôle existant.");

		try
		{
			await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
			var existing = input.Id is { } id ? await dbContext.ResponsibleRoles.SingleOrDefaultAsync(role => role.Id == id, cancellationToken) : null;
			if (input.Id.HasValue && existing is null) return new(false, "Ce rôle n’existe plus ; actualisez la liste.");
			if (existing is not null && !string.Equals(existing.Name, name, StringComparison.Ordinal))
				return new(false, "Le nom d’un rôle existant ne peut pas être modifié ; créez un nouveau rôle.");
			var nameKey = name.ToUpperInvariant();
			if (await dbContext.ResponsibleRoles.AnyAsync(role => role.NameKey == nameKey && role.Id != (input.Id ?? Guid.Empty), cancellationToken))
				return new(false, "Un rôle porte déjà ce nom.");
			var isNew = existing is null;
			if (existing is null)
			{
				existing = new ResponsibleRoleEntity { Id = Guid.NewGuid(), Name = name, NameKey = nameKey };
				dbContext.ResponsibleRoles.Add(existing);
			}
			existing.PrincipalType = input.PrincipalType;
			existing.PrincipalName = principal;
			AddAudit(isNew ? "Rôle responsable créé" : "Rôle responsable modifié", existing.Id, userName);
			await dbContext.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return new(true, isNew ? "Rôle créé." : "Association enregistrée.");
		}
		catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
		{
			return new(false, "Un rôle porte déjà ce nom.");
		}
		catch (Exception exception) when (exception is SqlException or DbUpdateException)
		{
			logger.LogError(exception, "Impossible d’enregistrer le rôle responsable.");
			return new(false, "Impossible d’enregistrer le rôle. Vérifiez la connexion et les migrations SQL.");
		}
	}

	public async Task<ResponsibleRoleResult> DeleteAsync(Guid id, ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		var userName = AdministratorName(user);
		if (userName is null) return new(false, "La gestion des rôles est réservée aux administrateurs.");
		if (id == Guid.Empty) return new(false, "Identifiant de rôle invalide.");
		try
		{
			await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
			var role = await dbContext.ResponsibleRoles.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
			if (role is null) return new(false, "Ce rôle n’existe plus ; actualisez la liste.");
			if (await dbContext.WorkflowSteps.AnyAsync(step => step.ResponsibleRole == role.Name, cancellationToken))
				return new(false, "Ce rôle est utilisé par un workflow ; retirez-le des étapes avant de le supprimer.");
			dbContext.ResponsibleRoles.Remove(role);
			AddAudit("Rôle responsable supprimé", id, userName);
			await dbContext.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return new(true, "Rôle supprimé.");
		}
		catch (Exception exception) when (exception is SqlException or DbUpdateException)
		{
			logger.LogError(exception, "Impossible de supprimer le rôle responsable.");
			return new(false, "Impossible de supprimer le rôle. Vérifiez la connexion et les migrations SQL.");
		}
	}

	private void AddAudit(string action, Guid id, string userName) => dbContext.AuditLogs.Add(new AuditLogEntity
	{
		Action = action, EntityName = "ResponsibleRole", EntityId = id.ToString("D"), UserName = userName, CreatedAtUtc = DateTimeOffset.UtcNow
	});

	private static string? AdministratorName(ClaimsPrincipal user)
	{
		var name = user.Identity?.Name?.Trim();
		return user.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(name) && name.Length <= 256 && user.IsInRole("SRVREF_ADMIN") ? name : null;
	}
}
