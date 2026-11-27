using System.Net;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

internal static class MecmAdminServiceHttpClient
{
	public static HttpClient Create(MecmRuntimeSettings settings)
	{
		var handler = new HttpClientHandler
		{
			AllowAutoRedirect = false
		};

		if (string.IsNullOrWhiteSpace(settings.Username))
		{
			handler.UseDefaultCredentials = true;
		}
		else
		{
			var separator = settings.Username.IndexOf('\\');
			handler.Credentials = separator > 0 && separator < settings.Username.Length - 1
				? new NetworkCredential(settings.Username[(separator + 1)..], settings.Password, settings.Username[..separator])
				: new NetworkCredential(settings.Username, settings.Password);
		}

		return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
	}
}