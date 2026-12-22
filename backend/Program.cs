using System.Text.Json;
using System.Text.Json.Serialization;
using BatamSg.Api.Data;
using BatamSg.Api.Options;
using BatamSg.Api.Services;
using BatamSg.Api.Services.Chain;
using BatamSg.Api.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
    });

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Batam–Singapore Batch Traceability API",
        Version = "v1",
        Description = "Off-chain batch metadata + on-chain integrity checkpoints."
    });
});

var connectionString = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:Default is required. Set ConnectionStrings__Default in the environment.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql =>
        npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

builder.Services.Configure<BlockchainOptions>(builder.Configuration.GetSection("Blockchain"));
builder.Services.Configure<OutboxOptions>(builder.Configuration.GetSection("Outbox"));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));

builder.Services.AddSingleton<CanonicalJsonService>();
builder.Services.AddSingleton<MerkleService>();
builder.Services.AddSingleton<Eip712Verifier>();
builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();
builder.Services.AddScoped<BatchService>();
builder.Services.AddHostedService<OutboxWorker>();

builder.Services.AddSingleton<IBatchRegistryClient>(provider =>
{
    var options = provider.GetRequiredService<IOptions<BlockchainOptions>>().Value;

    if (options.Mode.Equals("Fake", StringComparison.OrdinalIgnoreCase))
    {
        return new FakeBatchRegistryClient();
    }

    return new NethereumBatchRegistryClient(
        provider.GetRequiredService<IOptions<BlockchainOptions>>(),
        provider.GetRequiredService<ILogger<NethereumBatchRegistryClient>>());
});

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()
    ?? new[] { "http://localhost:3000" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("frontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Batam–Singapore Traceability API v1");
});

app.UseCors("frontend");
app.MapControllers();

app.MapGet("/health", async (AppDbContext db, CancellationToken cancellationToken) =>
{
    try
    {
        var canConnect = await db.Database.CanConnectAsync(cancellationToken);
        return canConnect
            ? Results.Ok(new { status = "ok", db = "up", service = "BatamSg.Api" })
            : Results.Json(new { status = "error", db = "down" }, statusCode: 503);
    }
    catch
    {
        return Results.Json(new { status = "error", db = "down" }, statusCode: 503);
    }
});

app.Run();
