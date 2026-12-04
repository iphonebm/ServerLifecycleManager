using ServerLifecycleManager.Application.Workflows;

namespace ServerLifecycleManager.Web.Security;

public static class AuthorizationPolicies
{
	public const string Administrators = "Administrators";
	public const string AdministratorsGroup = WorkflowRoles.Admin;
}
