using SmsPanel.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
var sql = builder.Configuration.GetConnectionString("Panel")
    ?? throw new InvalidOperationException("ConnectionStrings:Panel is required.");
builder.Services.AddPanelInfrastructure(builder.Configuration,sql,workers:true);
using var worker = builder.Build();
worker.Services.RegisterPanelJobs();
await worker.RunAsync();
