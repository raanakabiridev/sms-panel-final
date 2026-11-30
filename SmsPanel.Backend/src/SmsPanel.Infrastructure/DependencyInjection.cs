using Hangfire;
using Hangfire.SqlServer;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmsPanel.Application;
using SmsPanel.Persistence;
using StackExchange.Redis;

namespace SmsPanel.Infrastructure;

public static class DependencyInjection
{
    public static void AddPanelInfrastructure(this IServiceCollection services,IConfiguration config,string sql,bool workers)
    {
        services.AddDbContextPool<PanelDb>(options => options.UseSqlServer(sql,
            server => server.MigrationsHistoryTable("ML_MigrationsHistory")));
        var dataProtection = services.AddDataProtection().SetApplicationName("SmsPanel");
        if (config["Auth:KeyPath"] is { Length: > 0 } keys) dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keys));
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(
            config.GetConnectionString("Redis") ?? "localhost:6379,abortConnect=false"));
        services.AddHttpClient<ProviderClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(12);
            client.MaxResponseContentBufferSize = 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(3),
            MaxConnectionsPerServer = 32
        }).RemoveAllLoggers();
        services.AddScoped<IPanelRepository,PanelRepository>();
        services.AddScoped<AudienceReader>();
        services.AddScoped<ILoginService,AuthService>();
        services.AddScoped<SpreadsheetService>();
        services.AddScoped<ISpreadsheetService>(s => s.GetRequiredService<SpreadsheetService>());
        services.AddScoped<IPlanValidation>(s => s.GetRequiredService<SpreadsheetService>());
        services.AddScoped<DispatchService>();
        services.AddScoped<PlanJobs>();
        services.AddSingleton<ActivityBuffer>();
        services.AddHostedService(s => s.GetRequiredService<ActivityBuffer>());
        services.AddMassTransit(x =>
        {
            if (workers)
            {
                x.AddConsumer<TransactionalConsumer>();
                x.AddConsumer<PromotionalConsumer>();
            }
            x.AddEntityFrameworkOutbox<PanelDb>(o =>
            {
                o.UseSqlServer();
                o.UseBusOutbox();
                o.QueryDelay = TimeSpan.FromMilliseconds(500);
            });
            x.UsingRabbitMq((context,bus) =>
            {
                bus.Host(config["Rabbit:Host"] ?? "localhost", "/", host =>
                {
                    host.Username(config["Rabbit:Username"] ?? "guest");
                    host.Password(config["Rabbit:Password"] ?? "guest");
                });
                if (!workers) return;
                bus.ReceiveEndpoint("ml-transactional",ep =>
                {
                    ep.ConcurrentMessageLimit = Math.Clamp(config.GetValue("Rabbit:TransactionalConcurrency",16),1,64);
                    ep.ConfigureConsumer<TransactionalConsumer>(context);
                });
                bus.ReceiveEndpoint("ml-promotional",ep =>
                {
                    ep.ConcurrentMessageLimit = Math.Clamp(config.GetValue("Rabbit:PromotionalConcurrency",4),1,64);
                    ep.ConfigureConsumer<PromotionalConsumer>(context);
                });
            });
        });
        services.AddHangfire(h => h.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer().UseRecommendedSerializerSettings()
            .UseSqlServerStorage(sql,new SqlServerStorageOptions
            {
                SchemaName = "ML_Jobs", TryAutoDetectSchemaDependentOptions = false
            }));
        if (workers)
        {
            services.AddHostedService<PollPlans>();
            services.AddHangfireServer(o => { o.Queues = ["scheduler"]; o.WorkerCount = 1; });
            services.AddHangfireServer(o => { o.Queues = ["plans"]; o.WorkerCount = 4; });
        }
    }

    public static void RegisterPanelJobs(this IServiceProvider services) =>
        services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<PlanJobs>("ml-run-plans",
            x => x.FindDue(CancellationToken.None),"* * * * *");
}
