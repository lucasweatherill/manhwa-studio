using System.Diagnostics;
using Manhwa.Core;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

var builder = WebApplication.CreateBuilder(args);

// Data (voice samples, settings, later projects) lives in <repo>/data unless DataDir is set.
var dataDir = Path.GetFullPath(builder.Configuration["DataDir"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "..", "..", "data"));

// Key from the OPENROUTER_API_KEY environment variable or user secrets (OpenRouter:ApiKey). Never from a file in the repo.
var apiKey = builder.Configuration["OPENROUTER_API_KEY"] ?? builder.Configuration["OpenRouter:ApiKey"];

builder.Services.AddSingleton(new AppSettingsStore(dataDir));
if (!string.IsNullOrWhiteSpace(apiKey))
{
    builder.Services.AddSingleton(new OpenRouterClient(apiKey, builder.Configuration["OpenRouter:BaseUrl"]));
    builder.Services.AddSingleton(sp => new VoiceLibrary(sp.GetRequiredService<OpenRouterClient>(), dataDir));
}
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");

api.MapGet("/status", (AppSettingsStore store) => new
{
    HasKey = !string.IsNullOrWhiteSpace(apiKey),
    DataDir = dataDir,
    Settings = store.Load(),
});

api.MapGet("/voices", async (bool? refresh, AppSettingsStore store, IServiceProvider sp, CancellationToken ct) =>
{
    if (sp.GetService<VoiceLibrary>() is not { } library)
    {
        return NoKey();
    }
    var settings = store.Load();
    try
    {
        var voices = await library.GetVoicesAsync(settings.VoiceModel, refresh ?? false, ct);
        return Results.Ok(new
        {
            Model = settings.VoiceModel,
            SampleText = VoiceLibrary.SampleText,
            Selected = settings.Voice,
            Voices = voices.Select(v => new
            {
                v.Id,
                v.Name,
                v.Details,
                HasSample = library.HasSample(settings.VoiceModel, v.Id),
            }),
        });
    }
    catch (OpenRouterException ex)
    {
        return Upstream(ex);
    }
});

// Records the sample only if it is not stored yet, then returns it.
api.MapPost("/voices/sample", async (SampleRequest req, AppSettingsStore store, IServiceProvider sp, CancellationToken ct) =>
{
    if (sp.GetService<VoiceLibrary>() is not { } library)
    {
        return NoKey();
    }
    try
    {
        var (_, recorded) = await library.EnsureSampleAsync(store.Load().VoiceModel, req.VoiceId ?? "", ct);
        return Results.Ok(new { Recorded = recorded });
    }
    catch (OpenRouterException ex)
    {
        return Upstream(ex);
    }
});

// Streams a stored sample; never records one.
api.MapGet("/voices/sample", (string? voiceId, AppSettingsStore store, IServiceProvider sp) =>
{
    if (sp.GetService<VoiceLibrary>() is not { } library)
    {
        return NoKey();
    }
    var path = library.SamplePath(store.Load().VoiceModel, voiceId ?? "");
    return File.Exists(path) ? Results.File(path, "audio/mpeg", enableRangeProcessing: true) : Results.NotFound();
});

// Adds a voice by id or fish.audio link (Fish voices are not listed by OpenRouter).
api.MapPost("/voices/custom", async (CustomVoiceRequest req, AppSettingsStore store, IServiceProvider sp, CancellationToken ct) =>
{
    if (sp.GetService<VoiceLibrary>() is not { } library)
    {
        return NoKey();
    }
    try
    {
        var voice = await library.AddCustomVoiceAsync(store.Load().VoiceModel, req.IdOrLink ?? "", req.Name, ct);
        return Results.Ok(voice);
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
    }
});

api.MapPut("/settings/voice", async (VoiceChoice choice, AppSettingsStore store, CancellationToken ct) =>
    Results.Ok(await store.UpdateAsync(s => s with { Voice = string.IsNullOrEmpty(choice.VoiceId) ? null : choice.VoiceId }, ct)));

app.MapFallbackToFile("index.html");

if (app.Configuration.GetValue("OpenBrowser", false))
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
        if (address is null)
        {
            return;
        }
        Console.WriteLine($"Manhwa Studio is running at {address}");
        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch
        {
            // No desktop browser available (e.g. a server); the address above is enough.
        }
    });
}

app.Run();

static IResult NoKey() => Results.Problem(
    "No OpenRouter key. Run: dotnet user-secrets set OpenRouter:ApiKey <key> --project src/Manhwa.Api, then restart.",
    statusCode: StatusCodes.Status503ServiceUnavailable);

static IResult Upstream(OpenRouterException ex) => Results.Problem(
    ex.Status == 429
        ? "OpenRouter rate limit reached. Free models allow 20 requests a minute and 50 a day until $10 of credits has been bought."
        : ex.Message,
    statusCode: ex.Status == 429 ? StatusCodes.Status429TooManyRequests : StatusCodes.Status502BadGateway);

internal sealed record SampleRequest(string? VoiceId);

internal sealed record VoiceChoice(string? VoiceId);

internal sealed record CustomVoiceRequest(string? IdOrLink, string? Name);
