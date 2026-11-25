using Microsoft.AspNetCore.Authentication.Negotiate;
using MudBlazor.Services;
using ServerLifecycleManager.Application.Email;
using ServerLifecycleManager.Application.Integrations;
using ServerLifecycleManager.Infrastructure.Email;
using ServerLifecycleManager.Infrastructure.Integrations;
using ServerLifecycleManager.Web.Components;
using ServerLifecycleManager.Web.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme)
    .AddNegotiate();
builder.Services.AddAuthorization(options =>
    options.AddPolicy(AuthorizationPolicies.Administrators, policy =>
        policy.RequireAuthenticatedUser().RequireRole(AuthorizationPolicies.AdministratorsGroup)));
builder.Services.AddCascadingAuthenticationState();
builder.Services.Configure<IntegrationOptions>(builder.Configuration.GetSection(IntegrationOptions.SectionName));
builder.Services.Configure<EmailGatewayOptions>(builder.Configuration.GetSection(EmailGatewayOptions.SectionName));
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddHttpClient("GLPI", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("MECM", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        UseDefaultCredentials = true,
        AllowAutoRedirect = false
    });
builder.Services.AddScoped<IIntegrationConnectionTester, IntegrationConnectionTester>();
builder.Services.AddMudServices();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
