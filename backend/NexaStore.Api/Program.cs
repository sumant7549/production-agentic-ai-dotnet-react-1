using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using NexaStore.Api.Configuration;
using NexaStore.Api.Infrastructure;
using NexaStore.Application;
using NexaStore.Application.Configuration;
using NexaStore.Infrastructure;
using NexaStore.Infrastructure.Persistence;
using NexaStore.Infrastructure.Persistence.Seeding;
using NexaStore.Infrastructure.AI;
using NexaStore.Infrastructure.Knowledge;
using NexaStore.Infrastructure.Mcp;
using Serilog;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using NexaStore.Api.Security;
using NexaStore.Infrastructure.Observability;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

var connectionString = builder.Configuration.GetConnectionString("NexaStore");
if (string.IsNullOrWhiteSpace(connectionString))
{
    connectionString = "Host=localhost;Port=5432;Database=nexastore";
}

var commerceOptions = builder.Configuration.GetSection(CommerceOptions.SectionName).Get<CommerceOptions>() ?? new();
builder.Services.AddApplication(commerceOptions);
builder.Services.AddInfrastructure(connectionString);
var securityOptions = builder.Configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>() ?? new();
securityOptions.Validate();
builder.Services.AddSingleton(securityOptions);
builder.Services.AddSingleton<DevelopmentTokenService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = securityOptions.Issuer,
        ValidateAudience = true, ValidAudience = securityOptions.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(securityOptions.SigningKey)),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "name", RoleClaimType = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role"
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(NexaStorePolicies.Customer, policy => policy.RequireRole(NexaStoreRoles.Customer));
    options.AddPolicy(NexaStorePolicies.OrderApprover, policy => policy.RequireRole(NexaStoreRoles.OrderApprover));
    options.AddPolicy(NexaStorePolicies.SecurityAdmin, policy => policy.RequireRole(NexaStoreRoles.SecurityAdmin));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("ai", context => RateLimitPartition.GetTokenBucketLimiter(
        context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new TokenBucketRateLimiterOptions { TokenLimit = 10, TokensPerPeriod = 5, ReplenishmentPeriod = TimeSpan.FromMinutes(1), QueueLimit = 1, AutoReplenishment = true }));
    options.AddFixedWindowLimiter("security-admin", settings => { settings.PermitLimit = 30; settings.Window = TimeSpan.FromMinutes(1); settings.QueueLimit = 0; });
});
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("NexaStore.Api"))
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddSource(NexaStoreTelemetry.SourceName)
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddMeter(NexaStoreTelemetry.SourceName)
        .AddOtlpExporter());
var aiOptions = builder.Configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();
var agentOptions = builder.Configuration.GetSection(SingleAgentOptions.SectionName).Get<SingleAgentOptions>() ?? new();
var harnessOptions = builder.Configuration.GetSection(AgentHarnessOptions.SectionName).Get<AgentHarnessOptions>() ?? new();
var runtimeOptions = builder.Configuration.GetSection(AgentRuntimeOptions.SectionName).Get<AgentRuntimeOptions>() ?? new();
var multiAgentOptions = builder.Configuration.GetSection(MultiAgentOptions.SectionName).Get<MultiAgentOptions>() ?? new();
var commerceAgentOptions = builder.Configuration.GetSection(CommerceAgentOptions.SectionName).Get<CommerceAgentOptions>() ?? new();
var jevOptions = builder.Configuration.GetSection(JevOptions.SectionName).Get<JevOptions>() ?? new();
var memoryOptions = builder.Configuration.GetSection(MemoryOptions.SectionName).Get<MemoryOptions>() ?? new();
builder.Services.AddAi(aiOptions, agentOptions, harnessOptions, runtimeOptions, multiAgentOptions, commerceAgentOptions, jevOptions, memoryOptions);
var knowledgeOptions = builder.Configuration.GetSection(KnowledgeOptions.SectionName).Get<KnowledgeOptions>() ?? new();
builder.Services.AddKnowledge(knowledgeOptions, aiOptions);
var mcpOptions = builder.Configuration.GetSection(McpOptions.SectionName).Get<McpOptions>() ?? new();
if (securityOptions.EnableDevelopmentTokens && string.IsNullOrWhiteSpace(mcpOptions.AccessToken))
{
    mcpOptions.AccessToken = new DevelopmentTokenService(securityOptions, TimeProvider.System)
        .Create("nexastore-agent-service", NexaStoreRoles.Customer, commerceAgentOptions.CustomerId);
}
builder.Services.AddMcpToolDiscovery(mcpOptions);
if (mcpOptions.Enabled)
{
    builder.Services.AddMcpServer()
        .WithHttpTransport()
        .WithTools<NexaStoreMcpTools>()
        .WithResources<NexaStoreMcpResources>();
}
builder.Services.Configure<FrontendOptions>(builder.Configuration.GetSection(FrontendOptions.SectionName));
var frontendOptions = builder.Configuration.GetSection(FrontendOptions.SectionName).Get<FrontendOptions>() ?? new();
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    if (frontendOptions.AllowedOrigins.Length > 0)
    {
        policy.WithOrigins(frontendOptions.AllowedOrigins).AllowAnyHeader().AllowAnyMethod();
    }
}));
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
});
builder.Services.AddScoped<ValidationFilter>();
builder.Services.AddControllers(options => options.Filters.AddService<ValidationFilter>());
builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "NexaStore API",
        Version = "v1",
        Description = "Conventional e-commerce API for developers, creators, and AI builders."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Description = "Paste only the JWT returned by /api/auth/development-token/{role}. Do not include the 'Bearer ' prefix."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
builder.Services.AddHealthChecks()
    .AddDbContextCheck<NexaStoreDbContext>("postgresql", tags: ["ready"]);

var app = builder.Build();

app.UseExceptionHandler();
app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate = "Handled {RequestMethod} {RequestPath} with {StatusCode} in {Elapsed:0.0000} ms";
});
app.UseCors("Frontend");
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.Append("Referrer-Policy", "no-referrer");
    context.Response.Headers.Append("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "NexaStore API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
if (mcpOptions.Enabled)
{
    app.MapMcp("/mcp").RequireAuthorization(NexaStorePolicies.Customer);
}
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapHealthChecks("/health");

if (builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<NexaStoreDbContext>();
    await dbContext.Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DevelopmentDataSeeder>().SeedAsync();
}

await app.RunAsync();

public partial class Program;
