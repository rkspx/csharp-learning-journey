using NATS.Net;
using AlertWorker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<NatsClient>(_ => new NatsClient());
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
