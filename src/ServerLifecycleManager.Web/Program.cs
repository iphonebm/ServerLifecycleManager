using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using ServerLifecycleManager.Application.Database;
using ServerLifecycleManager.Application.Email;
using ServerLifecycleManager.Application.Integrations;
using ServerLifecycleManager.Application.Reforms;
using ServerLifecycleManager.Infrastructure.Email;
using ServerLifecycleManager.Infrastructure.Integrations;
using ServerLifecycleManager.Infrastructure.Persistence;
using ServerLifecycleManager.Web.Components;
using ServerLifecycleManager.Web.Security;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddAuthentication(DevelopmentAuthenticationHandler.SchemeName)
        .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DevelopmentAuthenticationHandler>(
            DevelopmentAuthenticationHandler.SchemeName,
            _ => { });
}
else
{
    builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme)
        .AddNegotiate();
}
builder.Services.AddAuthorization(options =>
    options.AddPolicy(AuthorizationPolicies.Administrators, policy =>
        policy.RequireAuthenticatedUser().RequireRole(AuthorizationPolicies.AdministratorsGroup)));
builder.Services.AddCascadingAuthenticationState();
builder.Services.Configure<IntegrationOptions>(builder.Configuration.GetSection(IntegrationOptions.SectionName));
builder.Services.Configure<EmailGatewayOptions>(builder.Configuration.GetSection(EmailGatewayOptions.SectionName));
builder.Services.AddDataProtection().SetApplicationName("ServerLifecycleManager");
var configuredDatabaseConnectionString = builder.Configuration.GetConnectionString("ServerLifecycleManager");
if (string.IsNullOrWhiteSpace(configuredDatabaseConnectionString) && builder.Environment.IsDevelopment())
{
    configuredDatabaseConnectionString = "Server=(localdb)\\MSSQLLocalDB;Database=ServerLifecycleManager;Integrated Security=True;TrustServerCertificate=True";
    builder.Configuration["ConnectionStrings:ServerLifecycleManager"] = configuredDatabaseConnectionString;
}

builder.Services.AddDbContext<ServerLifecycleManagerDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("ServerLifecycleManager");
    options.UseSqlServer(string.IsNullOrWhiteSpace(connectionString)
        ? string.Empty
        : DatabaseConnectionStringPolicy.EnforceTransportSecurity(connectionString, builder.Environment.IsStaging()));
});
builder.Services.AddScoped<ISmtpGatewaySettingsManager, SmtpGatewaySettingsManager>();
builder.Services.AddScoped<IIntegrationConnectorSettingsManager, IntegrationConnectorSettingsManager>();
builder.Services.AddScoped<IDatabaseSchemaManager, DatabaseSchemaManager>();
builder.Services.AddSingleton<ISqlServerSetupManager, SqlServerSetupManager>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddHttpClient("GLPI", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("VCenter", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("Nutanix", client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IIntegrationConnectionTester, IntegrationConnectionTester>();
builder.Services.AddScoped<ActiveDirectoryInventoryLookup>();
builder.Services.AddScoped<ServerLifecycleManager.Application.Workflows.IDirectoryPrincipalChecker>(services => services.GetRequiredService<ActiveDirectoryInventoryLookup>());
builder.Services.AddScoped<DnsInventoryLookup>();
builder.Services.AddScoped<VCenterInventoryLookup>();
builder.Services.AddScoped<NutanixInventoryLookup>();
builder.Services.AddScoped<IInventoryLookupHistory, InventoryLookupHistoryService>();
builder.Services.AddScoped<IServerInventoryLookup, ServerInventoryLookup>();
builder.Services.AddScoped<IReformRequestService, ReformRequestService>();
builder.Services.AddScoped<ServerLifecycleManager.Application.Workflows.IWorkflowAdministrationService, WorkflowAdministrationService>();
builder.Services.AddScoped<ServerLifecycleManager.Application.Workflows.IResponsibleRoleService, ResponsibleRoleService>();
builder.Services.AddMudServices();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

await app.Services.GetRequiredService<ISqlServerSetupManager>().LoadSavedConnectionAsync();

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
