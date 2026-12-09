using NATS.Net;
using AlertWorker;
using CaseApi.Data;
using Microsoft.EntityFrameworkCore;


var builder = Host.CreateApplicationBuilder(args);
string connectionString = builder.Configuration
    .GetConnectionString("CaseDatabase") 
    ?? throw new InvalidOperationException(
        "Connection string 'CaseDatabase' is missing."
    );

builder.Services.AddDbContextFactory<CaseDbContext>(options =>
{
    options.UseNpgsql(connectionString);
});
builder.Services.AddSingleton<NatsClient>(_ => new NatsClient());
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
