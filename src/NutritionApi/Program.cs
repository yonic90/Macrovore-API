using System.Text;
using FluentValidation;
using FluentValidation.AspNetCore;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using NutritionApi.Auth;
using NutritionApi.Configuration;
using NutritionApi.Data;
using NutritionApi.Data.Seed;
using NutritionApi.Jobs;
using NutritionApi.Middleware;
using NutritionApi.Services;
using NutritionApi.Validators;
using Polly;
using Polly.Extensions.Http;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---- Serilog ----
builder.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration));

// ---- Options ----
builder.Services.Configure<AppOptions>(builder.Configuration);

// ---- EF Core / Postgres ----
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseNpgsql(builder.Configuration.GetConnectionString("Default"),
        npg => npg.MigrationsAssembly("NutritionApi.Data")));

// ---- Cache (Redis w/ in-memory fallback) ----
builder.Services.AddSingleton<ICacheService, RedisCacheService>();

// ---- Crypto / S3 / audit ----
builder.Services.AddSingleton<IAesGcmCrypto, AesGcmCrypto>();
builder.Services.AddSingleton<IS3StorageService>(sp =>
{
    var opt = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AppOptions>>().Value.S3;
    return opt.UseFake ? new FakeS3StorageService(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AppOptions>>()) : new S3StorageService(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AppOptions>>());
});
builder.Services.AddScoped<IAuditService, AuditService>();

// ---- Auth ----
var appOptions = builder.Configuration.GetSection("").Get<AppOptions>() ?? new AppOptions();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<IOidcTokenValidator, OidcTokenValidator>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<IMessageSender, LoggingMessageSender>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = appOptions.Jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = appOptions.Jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(appOptions.Jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization();

// ---- External HTTP clients with Polly (retry + circuit breaker) ----
var ext = appOptions.ExternalApis;
builder.Services.AddHttpClient<OpenFoodFactsClient>()
    .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(ext.TimeoutSeconds))
    .AddPolicyHandler(HttpPolicyExtensions
        .HandleTransientHttpError()
        .WaitAndRetryAsync(ext.RetryCount, i => TimeSpan.FromMilliseconds(200 * Math.Pow(2, i))))
    .AddPolicyHandler(HttpPolicyExtensions
        .HandleTransientHttpError()
        .CircuitBreakerAsync(5, TimeSpan.FromSeconds(30)));
builder.Services.AddHttpClient<UsdaFdcClient>()
    .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(ext.TimeoutSeconds))
    .AddPolicyHandler(HttpPolicyExtensions
        .HandleTransientHttpError()
        .WaitAndRetryAsync(ext.RetryCount, i => TimeSpan.FromMilliseconds(200 * Math.Pow(2, i))))
    .AddPolicyHandler(HttpPolicyExtensions
        .HandleTransientHttpError()
        .CircuitBreakerAsync(5, TimeSpan.FromSeconds(30)));
builder.Services.AddHttpClient("oidc");

builder.Services.AddScoped<IFoodLookupService, FoodLookupService>();

// ---- AI behind interfaces (mock in dev) ----
builder.Services.AddSingleton<ILlmService, MockLlmService>();
builder.Services.AddSingleton<IVisionOcrService, MockVisionOcrService>();
builder.Services.AddScoped<IExportBuilder, FhirExportBuilder>();
builder.Services.AddScoped<IHealthSyncService, HealthSyncService>();

// ---- Hangfire on Postgres ----
var hf = appOptions.Hangfire;
builder.Services.AddHangfire(cfg => cfg
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(opt => opt.UseNpgsqlConnection(builder.Configuration.GetConnectionString("Default"))));
// Hangfire server embedded in the web host only in dev (RunServerInWeb=true); prod uses NutritionApi.Worker
if (hf.RunServerInWeb)
{
    builder.Services.AddHangfireServer(opt =>
    {
        opt.Queues = hf.Queues;
        opt.WorkerCount = Environment.ProcessorCount;
    });
}
builder.Services.AddScoped<AiJobRunner>();
builder.Services.AddScoped<HealthJobRunner>();

// ---- Controllers + FluentValidation + Swagger ----
builder.Services.AddControllers();
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssemblyContaining<CreateDiaryEntryValidator>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "NutritionApi",
        Version = "v1",
        Description = """
            Calories & macro tracker API. Web / Telegram / WhatsApp bots / mobile clients.
            Contains data from Open Food Facts (ODbL) and USDA FoodData Central.
            """,
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT access token (15 min). Obtain via /v1/auth/*.",
    });
});

// ---- Rate limiting ----
builder.Services.AddRateLimiter(opt =>
{
    opt.RejectionStatusCode = 429;
    opt.AddFixedWindowLimiter("auth", o =>
    {
        o.Window = TimeSpan.FromMinutes(1);
        o.PermitLimit = 10;
        o.QueueLimit = 0;
    });
    opt.AddFixedWindowLimiter("parse", o =>
    {
        o.Window = TimeSpan.FromMinutes(1);
        o.PermitLimit = 10;
        o.QueueLimit = 0;
    });
    opt.AddFixedWindowLimiter("default", o =>
    {
        o.Window = TimeSpan.FromMinutes(1);
        o.PermitLimit = 300;
        o.QueueLimit = 0;
    });
});

var app = builder.Build();

// ---- Middleware pipeline ----
app.UseSerilogRequestLogging();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<IdempotencyMiddleware>();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "NutritionApi v1"));
    app.UseHangfireDashboard("/hangfire", new DashboardOptions { Authorization = Array.Empty<Hangfire.Dashboard.IDashboardAuthorizationFilter>() });
}
else
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers().RequireRateLimiting("default");

// ---- DB migrate + seed ----
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    var seedOpt = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AppOptions>>().Value.Seed;
    if (seedOpt.Enabled) await DbSeeder.SeedAsync(db);
}

// ---- Recurring health sync (every 30 min) for active ServerOAuth integrations ----
RecurringJob.AddOrUpdate<HealthJobRunner>(
    "health-sync-all",
    x => x.SyncAllActiveAsync(CancellationToken.None),
    "*/30 * * * *",
#pragma warning disable CS0618 // RecurringJobOptions.QueueName is the supported option in Hangfire 1.8
    new RecurringJobOptions { QueueName = JobQueues.HealthSync });
#pragma warning restore CS0618

app.Run();

// needed for WebApplicationFactory<Program>
public partial class Program { }
