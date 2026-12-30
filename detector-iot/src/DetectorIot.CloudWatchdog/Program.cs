#if !WATCHDOG_LIB
using DetectorIot.CloudWatchdog;
using DetectorIot.CloudWatchdog.Configuration;

EnvFileLoader.Load();

var builder = WebApplication.CreateBuilder(args);

HostedCloudWatchdog.Register(builder);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCors();

HostedCloudWatchdog.Map(app);
app.MapGet("/", () => Results.Redirect("/iot"));

app.Run();
#endif
