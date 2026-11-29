using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutritionApi.Configuration;
using NutritionApi.Data;
using NutritionApi.Jobs;
using NutritionApi.Services;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((ctx, lc) => lc.ReadFrom.Configuration(builder.Configuration));
builder.Logging.ClearProviders();
builder.Logging.AddSerilog();

builder.Services.Configure<AppOptions>(builder.Configuration);

builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseNpgsql(builder.Configuration.GetConnectionString("Default"),
        npg => npg.MigrationsAssembly("NutritionApi.Data")));

builder.Services.AddSingleton<ICacheService, RedisCacheService>();
builder.Services.AddSingleton<IAesGcmCrypto, AesGcmCrypto>();
builder.Services.AddSingleton<IS3StorageService>(sp =>
{
    var opt = sp.GetRequiredService<IOptions<AppOptions>>().Value.S3;
    return opt.UseFake ? new FakeS3StorageService(sp.GetRequiredService<IOptions<AppOptions>>()) : new S3StorageService(sp.GetRequiredService<IOptions<AppOptions>>());
});
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddSingleton<ILlmService, MockLlmService>();
builder.Services.AddSingleton<IVisionOcrService, MockVisionOcrService>();
builder.Services.AddScoped<IExportBuilder, FhirExportBuilder>();
builder.Services.AddScoped<IHealthSyncService, HealthSyncService>();

var queues = builder.Configuration.GetSection("Hangfire:Queues").Get<string[]>()
             ?? new[] { JobQueues.AiJobs, JobQueues.HealthSync, JobQueues.HealthExport, "default" };

builder.Services.AddHangfire(cfg => cfg
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(opt => opt.UseNpgsqlConnection(builder.Configuration.GetConnectionString("Default"))));
builder.Services.AddHangfireServer(opt =>
{
    opt.Queues = queues;
    opt.WorkerCount = Environment.ProcessorCount;
    opt.ServerName = "nutritionapi-worker";
});
builder.Services.AddScoped<AiJobRunner>();
builder.Services.AddScoped<HealthJobRunner>();

// recurring health sync for active ServerOAuth integrations
RecurringJob.AddOrUpdate<HealthJobRunner>(
    "health-sync-all",
    x => x.SyncAllActiveAsync(CancellationToken.None),
    "*/30 * * * *",
#pragma warning disable CS0618 // RecurringJobOptions.QueueName is the supported option in Hangfire 1.8
    new RecurringJobOptions { QueueName = JobQueues.HealthSync });
#pragma warning restore CS0618

var host = builder.Build();
await host.RunAsync();
