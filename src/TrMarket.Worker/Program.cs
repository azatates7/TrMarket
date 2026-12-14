using Quartz;
using Quartz.Impl.Matchers;
using TrMarket.Data;
using TrMarket.Logger.Extensions;
using TrMarket.Worker.Enrichment;
using TrMarket.Worker.Jobs;
using TrMarket.Worker.Sources;

var builder = Host.CreateApplicationBuilder(args);
var config = builder.Configuration;

// NLog (TrMarket.Logger/nlog.config) and admin error e-mails; JobRunListener notifies when a job throws.
builder.Logging.AddTrMarketNLog();
builder.Services.AddErrorEmails(config);

builder.Services.AddMarketDb(config.GetConnectionString("Market"));
builder.Services.AddSingleton(TimeProvider.System);

builder.Services
    .AddHttpClient<IKapClient, KapClient>(c => c.BaseAddress = new Uri(config["Sources:Kap:BaseUrl"]!))
    .AddStandardResilienceHandler();

builder.Services
    .AddHttpClient<ITefasClient, TefasClient>(c => c.BaseAddress = new Uri(config["Sources:Tefas:BaseUrl"]!))
    .AddStandardResilienceHandler();

var qwen = config.GetSection(QwenOptions.SectionName).Get<QwenOptions>() ?? new QwenOptions();
builder.Services.Configure<QwenOptions>(config.GetSection(QwenOptions.SectionName));
builder.Services
    .AddHttpClient<IEnricher, QwenEnricher>(c =>
    {
        c.BaseAddress = new Uri(qwen.BaseUrl);
        c.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", qwen.ApiKey);
    })
    .AddStandardResilienceHandler(o =>
    {
        // LLM calls are slow; the default 10 s attempt timeout would cut them off.
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(60);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(3);
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(2);
    });

// Webhook calls go to customer servers: short timeout, no automatic retries (the job retries with backoff).
builder.Services.AddHttpClient(WebhookDispatchJob.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));

var istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
var kapEnabled = config.GetValue<bool>("Sources:Kap:Enabled");
var tefasEnabled = config.GetValue<bool>("Sources:Tefas:Enabled");

builder.Services.AddQuartz(q =>
{
    // Job history (JobRuns table) and failure e-mails for every job.
    q.AddJobListener<JobRunListener>(GroupMatcher<JobKey>.AnyGroup());

    q.ScheduleJob<JobRunRetentionJob>(t => t
        .WithIdentity("job-run-retention")
        .WithCronSchedule("0 15 3 * * ?", c => c.InTimeZone(istanbul)));

    if (kapEnabled)
    {
        q.ScheduleJob<KapIngestJob>(t => t
            .WithIdentity("kap-ingest")
            .StartNow()
            .WithSimpleSchedule(s => s.WithIntervalInSeconds(60).RepeatForever()));

        q.ScheduleJob<KapCompanySyncJob>(t => t
            .WithIdentity("kap-company-sync")
            .WithCronSchedule("0 0 7 * * ?", c => c.InTimeZone(istanbul)));
    }

    if (tefasEnabled)
    {
        // TEFAS publishes the day's prices in the evening; 21:30 on weekdays leaves a margin.
        q.ScheduleJob<TefasDailyJob>(t => t
            .WithIdentity("tefas-daily")
            .WithCronSchedule("0 30 21 ? * MON-FRI", c => c.InTimeZone(istanbul)));
    }

    q.ScheduleJob<EnrichmentJob>(t => t
        .WithIdentity("enrichment")
        .StartNow()
        .WithSimpleSchedule(s => s.WithIntervalInSeconds(30).RepeatForever()));

    q.ScheduleJob<WebhookDispatchJob>(t => t
        .WithIdentity("webhook-dispatch")
        .StartNow()
        .WithSimpleSchedule(s => s.WithIntervalInSeconds(15).RepeatForever()));
});

builder.Services.AddQuartzHostedService(o => o.WaitForJobsToComplete = true);

var host = builder.Build();

// The API owns the schema; jobs start only after it has applied the migrations this build expects.
var startupLogger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
await MarketDbMigrations.WaitUntilAppliedAsync(host.Services, startupLogger);

await host.RunAsync();
