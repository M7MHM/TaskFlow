using Microsoft.EntityFrameworkCore;
using TaskFlow.Notifications.Endpoints;
using TaskFlow.Notifications.Health;
using TaskFlow.Notifications.Messaging;
using TaskFlow.Notifications.Persistence;
using TaskFlow.Notifications.Security;

var builder = WebApplication.CreateBuilder(args);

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

// Readiness: this service's database and (registered by MassTransit, see MessagingRegistration) the message bus.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<NotificationsDbContext>("notifications-db", tags: [HealthEndpoints.ReadyTag]);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Development only: production applies migrations as an explicit deployment step.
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
