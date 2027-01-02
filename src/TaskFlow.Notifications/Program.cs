using Microsoft.EntityFrameworkCore;
using TaskFlow.Notifications.Endpoints;
using TaskFlow.Notifications.Health;
using TaskFlow.Notifications.Messaging;
using TaskFlow.Notifications.Persistence;
using TaskFlow.Notifications.Security;
using TaskFlow.Notifications.Telemetry;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTelemetry(builder.Configuration);

var connectionString = builder.Configuration.GetConnectionString("Notifications")
    ?? throw new InvalidOperationException("Connection string 'Notifications' is not configured.");

builder.Services.AddDbContext<NotificationsDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMessaging(builder.Configuration);

builder.Services.AddProblemDetails();
builder.Services.AddOptions<NotificationsOptions>()
    .BindConfiguration(NotificationsOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddJwtAuthentication();
builder.Services.AddTenantStatus();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<NotificationsDbContext>("notifications-db", tags: [HealthEndpoints.ReadyTag]);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapNotificationEndpoints();

await app.RunAsync();

public partial class Program;
