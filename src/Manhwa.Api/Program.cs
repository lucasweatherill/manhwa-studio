using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Claims;
using Manhwa.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Manhwa.Core.Studio;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

var builder = WebApplication.CreateBuilder(args);

// Data (voice samples, settings, later projects) lives in <repo>/data unless DataDir is set.
var dataDir = Path.GetFullPath(builder.Configuration["DataDir"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "..", "..", "data"));

// Key from the OPENROUTER_API_KEY environment variable or user secrets (OpenRouter:ApiKey). Never from a file in the repo.
var apiKey = builder.Configuration["OPENROUTER_API_KEY"] ?? builder.Configuration["OpenRouter:ApiKey"];

builder.Services.AddSingleton(new AppSettingsStore(dataDir));
var users = new UserStore(dataDir);
builder.Services.AddSingleton(users);

// Who owns each story, cached: used on every story request and every paid call.
var owners = new ConcurrentDictionary<string, string?>();
builder.Services.AddSingleton(sp =>
{
    var store = sp.GetRequiredService<ProjectStore>();
    return new SpendLedger(dataDir)
    {
        OwnerOf = id => id is null ? null : owners.GetOrAdd(id, k => store.GetAsync(k).GetAwaiter().GetResult()?.OwnerId),
        DailyCap = owner => users.Get(owner)?.DailyCapUsd,
        ProjectBudget = id => store.GetAsync(id).GetAwaiter().GetResult() is { } p ? (p.BudgetUsd, p.SpentUsd) : (null, 0),
    };
});
if (!string.IsNullOrWhiteSpace(apiKey))
{
    builder.Services.AddSingleton(sp => new OpenRouterClient(apiKey, builder.Configuration["OpenRouter:BaseUrl"])
    {
        Ledger = sp.GetRequiredService<SpendLedger>(),
    });
    builder.Services.AddSingleton(sp => new VoiceLibrary(sp.GetRequiredService<OpenRouterClient>(), dataDir));
    builder.Services.AddSingleton(sp => new StudioService(
        sp.GetRequiredService<OpenRouterClient>(),
        sp.GetRequiredService<ProjectStore>(),
        sp.GetRequiredService<AppSettingsStore>(),
        sp.GetRequiredService<Ffmpeg>(),
        new StudioModels { VisionModel = builder.Configuration["Models:Vision"] ?? new StudioModels().VisionModel }));
}
builder.Services.AddSingleton(new ProjectStore(dataDir));
builder.Services.AddSingleton(new Ffmpeg());
builder.Services.AddProblemDetails();

// Sign-in with a cookie. Every API call needs a signed-in account except the few marked AllowAnonymous.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "manhwa.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    // A removed account's cookie stops working at once.
    o.Events.OnValidatePrincipal = ctx =>
    {
        if (users.Get(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)) is null)
        {
            ctx.RejectPrincipal();
        }
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddHostedService<QueueWatcher>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

// Stories are private to their owner: anyone else gets "not found". Paid calls made while handling
// /api/projects/{id}/... (and the jobs they start) count against that story.
app.Use(async (ctx, next) =>
{
    var parts = ctx.Request.Path.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries);
    if (parts is { Length: >= 3 } && parts[0] == "api" && parts[1] == "projects")
    {
        var store = ctx.RequestServices.GetRequiredService<ProjectStore>();
        var owner = owners.GetOrAdd(parts[2], k => store.GetAsync(k).GetAwaiter().GetResult()?.OwnerId);
        if (!CanSee(ctx.User, owner))
        {
            ctx.Response.StatusCode = 404;
            return;
        }
        SpendLedger.CurrentProject = parts[2];
    }
    await next();
});

var api = app.MapGroup("/api");

api.MapGet("/status", (AppSettingsStore store, HttpContext ctx) => new
{
    HasKey = !string.IsNullOrWhiteSpace(apiKey),
    DataDir = ctx.User.Identity?.IsAuthenticated == true ? dataDir : null,
    Settings = store.Load(),
}).AllowAnonymous();

// ---------- Accounts ----------

var auth = api.MapGroup("/auth").AllowAnonymous();

auth.MapGet("/me", (HttpContext ctx) =>
{
    var me = users.Get(Uid(ctx));
    return new
    {
        NeedsSetup = !users.Any(),
        User = me is null ? null : new { me.Id, me.Username, me.IsAdmin, me.ToursSeen },
    };
});

// The very first account: becomes the admin and takes over every story made before accounts existed.
auth.MapPost("/setup", async (Credentials req, HttpContext ctx, ProjectStore store, AppSettingsStore settings, CancellationToken ct) =>
{
    if (users.Any())
    {
        return Results.Problem("Setup is already done. Sign in instead.", statusCode: 400);
    }
    try
    {
        var old = settings.Load();
        var admin = await users.CreateAsync(req.Username ?? "", req.Password ?? "", isAdmin: true, ct);
        admin = await users.ChangeAsync(admin.Id, u => { u.DailyCapUsd = old.DailyCapUsd; u.ConfirmAboveUsd = old.ConfirmAboveUsd; }, ct);
        foreach (var p in await store.ListAsync(ct))
        {
            if (p.OwnerId is null)
            {
                await store.UpdateAsync(p.Id, x => x.OwnerId = admin.Id, ct);
                owners[p.Id] = admin.Id;
            }
        }
        await SignIn(ctx, admin);
        return Results.Ok(new { admin.Id, admin.Username, admin.IsAdmin, admin.ToursSeen });
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

auth.MapPost("/login", async (Credentials req, HttpContext ctx) =>
{
    // A short pause makes password guessing slow.
    await Task.Delay(300);
    if (users.Verify(req.Username ?? "", req.Password ?? "") is not { } user)
    {
        return Results.Problem("Wrong username or password.", statusCode: 401);
    }
    await SignIn(ctx, user);
    return Results.Ok(new { user.Id, user.Username, user.IsAdmin, user.ToursSeen });
});

auth.MapPost("/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok(new { });
});

var account = api.MapGroup("/account");

account.MapPut("/password", async (PasswordChange req, HttpContext ctx, CancellationToken ct) =>
{
    var me = users.Get(Uid(ctx))!;
    if (!UserStore.Check(req.Current ?? "", me.PasswordHash))
    {
        return Results.Problem("Your current password is wrong.", statusCode: 400);
    }
    try
    {
        await users.SetPasswordAsync(me.Id, req.New ?? "", ct);
        return Results.Ok(new { });
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

// Marks a guided tour as seen (finished or skipped), or clears them all to see the tours again.
account.MapPut("/tours", async (TourSeen req, HttpContext ctx, CancellationToken ct) =>
{
    var me = await users.ChangeAsync(Uid(ctx)!, u =>
    {
        if (req.Reset == true)
        {
            u.ToursSeen.Clear();
        }
        else if (req.Tour is { Length: > 0 } t && !u.ToursSeen.Contains(t))
        {
            u.ToursSeen.Add(t);
        }
    }, ct);
    return Results.Ok(new { me.Id, me.Username, me.IsAdmin, me.ToursSeen });
});

// Admins add and remove accounts. There is no open sign-up: the app spends the owner's OpenRouter credit.
account.MapGet("/users", (HttpContext ctx) =>
    IsAdmin(ctx) ? Results.Ok(users.All().Select(u => new { u.Id, u.Username, u.IsAdmin, u.CreatedAt })) : Results.StatusCode(403));

account.MapPost("/users", async (NewUser req, HttpContext ctx, CancellationToken ct) =>
{
    if (!IsAdmin(ctx))
    {
        return Results.StatusCode(403);
    }
    try
    {
        var u = await users.CreateAsync(req.Username ?? "", req.Password ?? "", req.IsAdmin == true, ct);
        return Results.Ok(new { u.Id, u.Username, u.IsAdmin, u.CreatedAt });
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

account.MapPut("/users/{uid}/password", async (string uid, NewPassword req, HttpContext ctx, CancellationToken ct) =>
{
    if (!IsAdmin(ctx))
    {
        return Results.StatusCode(403);
    }
    try
    {
        await users.SetPasswordAsync(uid, req.Password ?? "", ct);
        return Results.Ok(new { });
    }
    catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

account.MapDelete("/users/{uid}", async (string uid, HttpContext ctx, CancellationToken ct) =>
{
    if (!IsAdmin(ctx))
    {
        return Results.StatusCode(403);
    }
    if (uid == Uid(ctx))
    {
        return Results.Problem("You can't remove your own account.", statusCode: 400);
    }
    try
    {
        await users.RemoveAsync(uid, ct);
        return Results.Ok(new { });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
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

// ---------- Activity ----------

// Every job across all stories (running, or finished in the last day), for the header strip and "done" alerts.
api.MapGet("/activity", async (ProjectStore store, IServiceProvider sp, HttpContext ctx, CancellationToken ct) =>
{
    var since = DateTimeOffset.UtcNow.AddDays(-1);
    var jobs = new List<object>();
    var studio = sp.GetService<StudioService>();
    const string interrupted = "Interrupted because the app was restarted. Start it again.";
    foreach (var p in (await store.ListAsync(ct)).Where(p => CanSee(ctx.User, p.OwnerId)))
    {
        // A job marked as running whose task is gone was interrupted by a restart.
        var live = studio?.IsRunning(p.Id) ?? false;
        void Ep(Episode? e, int slot)
        {
            if (e is null || (!e.IsRunning && (e.FinishedAt ?? e.StartedAt) < since))
            {
                return;
            }
            var running = e.IsRunning && live;
            var what = slot > 0 ? $"Part {slot}" : e.Mode == "test" ? "Test episode" : "Full episode";
            jobs.Add(new
            {
                ProjectId = p.Id, p.Title, Key = $"ep-{slot}", Label = $"{what}{(e.AudioOnly ? " (voice only)" : "")}",
                Tab = slot > 0 ? $"episode?part={slot}" : "episode", Running = running,
                State = running ? e.Status : e.Status == "done" ? "done" : "failed",
                e.Progress, Error = e.IsRunning && !running ? interrupted : e.Error, e.StartedAt, e.FinishedAt, Panels = e.PanelCount, e.AudioOnly,
            });
            if (e.CheckStatus is "checking" or "redrawing" or "done" or "failed")
            {
                var marked = e.CheckStatus is "checking" or "redrawing";
                var checking = marked && live;
                jobs.Add(new
                {
                    ProjectId = p.Id, p.Title, Key = $"check-{slot}", Label = $"Character check, {what.ToLowerInvariant()}",
                    Tab = slot > 0 ? $"episode?part={slot}" : "episode", Running = checking,
                    State = checking ? e.CheckStatus : marked ? "failed" : e.CheckStatus, Progress = e.CheckProgress,
                    Error = marked && !checking ? interrupted : e.CheckStatus == "failed" ? e.CheckProgress : null,
                    StartedAt = (DateTimeOffset?)null, FinishedAt = (DateTimeOffset?)null, Panels = e.PanelCount, e.AudioOnly,
                });
            }
        }
        Ep(p.Episode, 0);
        foreach (var (slot, e) in p.PartEpisodes)
        {
            Ep(e, slot);
        }
        if (p.Final is { Status: "building" or "done" or "failed" } f && (f.IsRunning || (f.FinishedAt ?? f.StartedAt) >= since))
        {
            jobs.Add(new
            {
                ProjectId = p.Id, p.Title, Key = "final", Label = "Final video", Tab = "final", Running = f.IsRunning && live,
                State = f.IsRunning && !live ? "failed" : f.Status, f.Progress, Error = f.IsRunning && !live ? interrupted : f.Error, f.StartedAt, f.FinishedAt, Panels = 0, f.AudioOnly,
            });
        }
        if (p.Queue is { } q && (q.Status is "running" or "waiting" || (q.FinishedAt ?? q.StartedAt) >= since))
        {
            jobs.Add(new
            {
                ProjectId = p.Id, p.Title, Key = "queue", Label = "Make all parts", Tab = "plan",
                Running = q.Status is "running" or "waiting", State = q.Status, Progress = q.Message,
                Error = q.Status == "failed" ? q.Message : null, StartedAt = (DateTimeOffset?)q.StartedAt, q.FinishedAt,
                Panels = 0, q.AudioOnly,
            });
        }
    }
    return jobs;
});

// ---------- Spending ----------

// Your own spending: your stories only (an admin also sees calls made outside any story, like voice samples).
api.MapGet("/spending", async (SpendLedger ledger, ProjectStore store, HttpContext ctx, CancellationToken ct) =>
{
    var me = users.Get(Uid(ctx))!;
    var list = (await store.ListAsync(ct)).Where(p => CanSee(ctx.User, p.OwnerId)).ToList();
    var titles = list.ToDictionary(p => p.Id, p => p.Title);
    var entries = ledger.Entries()
        .Where(e => e.ProjectId is { } pid ? titles.ContainsKey(pid) : me.IsAdmin)
        .ToList();
    var settings = new { me.DailyCapUsd, me.ConfirmAboveUsd };
    var today = SpendLedger.Today;
    var weekAgo = DateTime.Now.Date.AddDays(-6).ToString("yyyy-MM-dd");
    return new
    {
        Today = entries.Where(e => e.Day == today).Sum(e => e.Cost),
        Week = entries.Where(e => string.CompareOrdinal(e.Day, weekAgo) >= 0).Sum(e => e.Cost),
        settings.DailyCapUsd,
        settings.ConfirmAboveUsd,
        Since = entries.Count > 0 ? entries.Min(e => e.Day) : today,
        Days = Enumerable.Range(0, 14)
            .Select(i => DateTime.Now.Date.AddDays(-13 + i).ToString("yyyy-MM-dd"))
            .Select(d => new { Day = d, Cost = entries.Where(e => e.Day == d).Sum(e => e.Cost) }),
        ByKind = entries.GroupBy(e => e.Kind)
            .Select(g => new { Name = g.Key, Cost = g.Sum(e => e.Cost), Today = g.Where(e => e.Day == today).Sum(e => e.Cost), Calls = g.Count() })
            .OrderByDescending(x => x.Cost),
        ByModel = entries.GroupBy(e => e.Model)
            .Select(g => new { Name = g.Key, Cost = g.Sum(e => e.Cost), Today = g.Where(e => e.Day == today).Sum(e => e.Cost), Calls = g.Count() })
            .OrderByDescending(x => x.Cost),
        Stories = list.Select(p => new
            {
                p.Id,
                p.Title,
                p.BudgetUsd,
                Spent = p.SpentUsd,
                Today = entries.Where(e => e.ProjectId == p.Id && e.Day == today).Sum(e => e.Cost),
                ByKind = entries.Where(e => e.ProjectId == p.Id).GroupBy(e => e.Kind)
                    .ToDictionary(g => g.Key, g => g.Sum(e => e.Cost)),
            })
            .OrderByDescending(x => x.Spent),
        Other = entries.Where(e => e.ProjectId is null || !titles.ContainsKey(e.ProjectId)).Sum(e => e.Cost),
    };
});

api.MapPut("/spending/settings", async (SpendSettings req, HttpContext ctx, CancellationToken ct) =>
{
    if (req.DailyCapUsd is < 0 || req.ConfirmAboveUsd is < 0)
    {
        return Results.Problem("Amounts can't be negative.", statusCode: 400);
    }
    var me = await users.ChangeAsync(Uid(ctx)!, u => { u.DailyCapUsd = req.DailyCapUsd; u.ConfirmAboveUsd = req.ConfirmAboveUsd; }, ct);
    return Results.Ok(new { me.DailyCapUsd, me.ConfirmAboveUsd });
});

// ---------- Projects ----------

var projects = api.MapGroup("/projects");

projects.MapGet("/", async (ProjectStore store, HttpContext ctx, CancellationToken ct) =>
    (await store.ListAsync(ct)).Where(p => CanSee(ctx.User, p.OwnerId)).Select(p => new { p.Id, p.Title, p.Genre, p.UpdatedAt, p.SpentUsd, Characters = p.Characters.Count }));

projects.MapPost("/", async (NewProject req, ProjectStore store, HttpContext ctx, CancellationToken ct) =>
    Results.Ok(await Own(store, await store.CreateAsync(req.Title, ct), ctx, ct)));

projects.MapPut("/{id}/budget", (string id, StoryBudget req, ProjectStore store, CancellationToken ct) =>
    req.BudgetUsd is < 0
        ? Task.FromResult(Results.Problem("A budget can't be negative.", statusCode: 400))
        : Handle(() => store.UpdateAsync(id, p => p.BudgetUsd = req.BudgetUsd, ct)));

// Deletes a story (moved to data/trash, so it can be restored by hand). Not while something is being made for it.
projects.MapDelete("/{id}", async (string id, ProjectStore store, IServiceProvider sp, CancellationToken ct) =>
{
    var studio = sp.GetService<StudioService>();
    if (studio is not null && (studio.IsRunning(id) || studio.QueueRunning(id)))
    {
        return Results.Problem("Something is being made for this story. Stop it or wait for it to finish, then delete.", statusCode: 400);
    }
    if (await store.GetAsync(id, ct) is { Queue.Status: "waiting" })
    {
        return Results.Problem("This story's part queue is waiting to carry on. Stop the queue on the Plan tab first.", statusCode: 400);
    }
    try
    {
        await store.DeleteAsync(id, ct);
        owners.TryRemove(id, out _);
        return Results.Ok(new { });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
});

projects.MapPost("/{id}/duplicate", (string id, ProjectStore store, HttpContext ctx, CancellationToken ct) =>
    Handle(async () => await Own(store, await store.DuplicateAsync(id, ct), ctx, ct)));

// Season 2: a new story continuing this one (settings, styles, cast in their latest look, and a recap). No model call.
projects.MapPost("/{id}/sequel", (string id, ProjectStore store, HttpContext ctx, CancellationToken ct) =>
    Handle(async () => await Own(store, await store.StartSequelAsync(id, ct), ctx, ct)));

// The sequel's "Previously" recap and facts, as edited by the creator.
projects.MapPut("/{id}/previously", (string id, PreviouslyEdit req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (p.Previously is not { } prev)
        {
            throw new InvalidOperationException("This story is not a sequel.");
        }
        prev.Recap = req.Recap?.Trim() ?? prev.Recap;
        prev.Facts = req.Facts?.Select(f => f.Trim()).Where(f => f.Length > 0).ToList() ?? prev.Facts;
    }, ct)));

projects.MapGet("/{id}", async (string id, ProjectStore store, IServiceProvider sp, CancellationToken ct) =>
{
    var p = await store.GetAsync(id, ct);
    if (p is null)
    {
        return Results.NotFound();
    }
    // An episode marked as running whose job is gone was interrupted by an app restart.
    var anyRunning = p.Episode is { IsRunning: true } || p.PartEpisodes.Values.Any(e => e.IsRunning || e.CheckStatus is "checking" or "redrawing") ||
                     p.Episode is { CheckStatus: "checking" or "redrawing" } || p.Final is { IsRunning: true };
    if (anyRunning && sp.GetService<StudioService>() is { } studio && !studio.IsRunning(id))
    {
        p = await store.UpdateAsync(id, x =>
        {
            foreach (var e in x.PartEpisodes.Values.Append(x.Episode).OfType<Episode>().Where(e => e.IsRunning))
            {
                e.Status = "failed";
                e.Error = "Interrupted because the app was restarted. Start it again.";
            }
            foreach (var e in x.PartEpisodes.Values.Append(x.Episode).OfType<Episode>().Where(e => e.CheckStatus is "checking" or "redrawing"))
            {
                e.CheckStatus = "failed";
                e.CheckProgress = "Interrupted because the app was restarted. Start the check again; finished panels are kept.";
            }
            if (x.Final is { IsRunning: true } f)
            {
                f.Status = "failed";
                f.Error = "Interrupted because the app was restarted. Build it again.";
            }
        }, ct);
    }
    return Results.Ok(p);
});

projects.MapPut("/{id}", (string id, StoryUpdate req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        p.Title = string.IsNullOrWhiteSpace(req.Title) ? p.Title : req.Title.Trim();
        p.Genre = req.Genre?.Trim() ?? p.Genre;
        if (req.Content is { } content)
        {
            content.Romance = content.Romance is "suggestive" or "explicit" ? content.Romance : "none";
            p.Content = content;
        }
        p.Premise = req.Premise?.Trim() ?? p.Premise;
        p.NarrationStyle = req.NarrationStyle?.Trim() ?? p.NarrationStyle;
        p.TargetMinutes = Math.Clamp(req.TargetMinutes ?? p.TargetMinutes, 1, 600);
        p.WordsPerPanel = Math.Clamp(req.WordsPerPanel ?? p.WordsPerPanel, 8, 60);
        // A fan fiction world gets art styles that suit it, with the closest to the source picked, until the creator
        // makes styles of their own.
        FandomStyles.ApplyDefaults(p);
    }, ct)));

// The fan fiction world's 4 ready-made styles, replacing the current ones (free, no model call). The first is picked.
projects.MapPost("/{id}/styles/presets", (string id, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        var world = FandomStyles.WorldOf(p.Genre) ?? throw new InvalidOperationException("Pick a fan fiction world on the Story tab first.");
        var presets = FandomStyles.PresetsFor(world);
        if (presets.Count == 0)
        {
            throw new InvalidOperationException($"There are no ready-made styles for {world} yet. Use \"Suggest 4 styles\" instead.");
        }
        p.Styles = presets;
        p.ChosenStyle = 0;
    }, ct)));

// Which fan fiction world the story is set in, and whether it has ready-made styles.
projects.MapGet("/{id}/styles/world", async (string id, ProjectStore store, CancellationToken ct) =>
    await store.GetAsync(id, ct) is { } p && FandomStyles.WorldOf(p.Genre) is { } w
        ? Results.Ok(new { World = w, HasPresets = FandomStyles.All.ContainsKey(w) })
        : Results.Ok(new { World = (string?)null, HasPresets = false }));

projects.MapPost("/{id}/styles/suggest", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.SuggestStylesAsync(id, ct)));

projects.MapPost("/{id}/styles/{index:int}/sample", (string id, int index, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DrawStyleSampleAsync(id, index, ct)));

projects.MapPut("/{id}/styles/{index:int}", (string id, int index, StyleEdit req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (index < 0 || index >= p.Styles.Count)
        {
            throw new ArgumentException("No such style.");
        }
        p.Styles[index].Name = req.Name?.Trim() ?? p.Styles[index].Name;
        p.Styles[index].Prompt = req.Prompt?.Trim() ?? p.Styles[index].Prompt;
    }, ct)));

projects.MapPost("/{id}/styles/custom", (string id, StyleEdit req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (string.IsNullOrWhiteSpace(req.Prompt))
        {
            throw new ArgumentException("Describe the style.");
        }
        p.Styles.Add(new StyleOption { Name = req.Name?.Trim() is { Length: > 0 } n ? n : "My style", Prompt = req.Prompt.Trim(), Pitch = "Your own style" });
    }, ct)));

projects.MapPut("/{id}/styles/choose", (string id, ChooseStyle req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (req.Index < 0 || req.Index >= p.Styles.Count)
        {
            throw new ArgumentException("No such style.");
        }
        p.ChosenStyle = req.Index;
    }, ct)));

projects.MapPut("/{id}/characters", (string id, List<Character> incoming, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (incoming.Count > StudioService.MaxCharacters)
        {
            throw new ArgumentException($"Up to {StudioService.MaxCharacters} main characters.");
        }
        // Portraits change only through their own endpoints; keep the stored ones.
        foreach (var c in incoming)
        {
            if (p.Characters.FirstOrDefault(x => x.Id == c.Id) is { } old)
            {
                c.PortraitFile = old.PortraitFile;
                c.PortraitApproved = old.PortraitApproved;
                c.Views = old.Views;
                c.TurnaroundFile = old.TurnaroundFile;
                c.ExpressionSheetFile = old.ExpressionSheetFile;
                c.PoseSheetFile = old.PoseSheetFile;
                c.OutfitSheetFile = old.OutfitSheetFile;
                c.Palette = old.Palette;
                foreach (var st in c.Stages)
                {
                    var before = old.Stages.FirstOrDefault(o => o.Id == st.Id);
                    // A stage keeps its picture only while its description is unchanged.
                    st.PortraitFile = before is not null && before.Changes == st.Changes ? before.PortraitFile : null;
                }
            }
            else
            {
                c.PortraitFile = null;
                c.PortraitApproved = false;
                c.ClearSheets();
                c.Stages.ForEach(st => st.PortraitFile = null);
            }
            c.HeightCm = Math.Clamp(c.HeightCm, 120, 230);
            c.Age = Math.Clamp(c.Age, 5, 120);
        }
        p.Characters = incoming;
    }, ct)));

projects.MapPost("/{id}/characters/suggest", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.SuggestCastAsync(id, ct)));

projects.MapPost("/{id}/characters/{cid}/portrait", (string id, string cid, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DrawPortraitAsync(id, cid, ct)));

projects.MapPost("/{id}/characters/{cid}/outfits/suggest", (string id, string cid, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.SuggestOutfitsAsync(id, cid, ct)));

projects.MapPost("/{id}/characters/{cid}/sheet/{page}", (string id, string cid, string page, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DrawSheetAsync(id, cid, page, ct)));

projects.MapPost("/{id}/characters/{cid}/turnaround", (string id, string cid, ViewRedraw? req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DrawTurnaroundAsync(id, cid, req?.View, req?.Note, ct)));

projects.MapPost("/{id}/characters/{cid}/stages/{sid}/portrait", (string id, string cid, string sid, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DrawStagePortraitAsync(id, cid, sid, ct)));

projects.MapPost("/{id}/arc/plan", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.PlanArcAsync(id, ct)));

projects.MapPost("/{id}/arc/revise", (string id, ArcNote req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.ReviseArcAsync(id, req.Note ?? "", ct)));

projects.MapPost("/{id}/arc/detail", (string id, ArcDetail req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DetailArcAsync(id, req.Parts, ct)));

projects.MapPut("/{id}/arc", (string id, StoryArc arc, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (p.Arc is { } old)
        {
            arc.CostUsd = old.CostUsd;
            arc.CreatedAt = old.CreatedAt;
        }
        arc.Parts.ForEach(x => x.Panels = Math.Clamp(x.Panels, 1, 500));
        p.Arc = arc;
    }, ct)));

projects.MapPost("/{id}/arc/restore", (string id, RestoreArc req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (req.Index < 0 || req.Index >= p.ArcHistory.Count)
        {
            throw new ArgumentException("No such version.");
        }
        var chosen = p.ArcHistory[req.Index];
        p.ArcHistory.RemoveAt(req.Index);
        StudioService.Snapshot(p, "Before restoring an earlier version");
        chosen.CreatedAt = DateTimeOffset.UtcNow; // so the page reloads it
        p.Arc = chosen;
    }, ct)));

projects.MapPost("/{id}/arc/parts/{index:int}/revise", (string id, int index, ArcNote req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.RevisePartAsync(id, index, req.Note ?? "", ct)));

projects.MapPost("/{id}/arc/moments", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.FindMomentsAsync(id, ct)));

projects.MapPost("/{id}/arc/review", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.ReviewArcAsync(id, ct)));

projects.MapPut("/{id}/arc/review/notes", (string id, NoteStates req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        foreach (var n in p.Review?.Notes ?? [])
        {
            if (req.States?.TryGetValue(n.Id, out var state) == true && state is "open" or "applied" or "dismissed")
            {
                n.State = state;
            }
        }
    }, ct)));

projects.MapPost("/{id}/arc/fit", (string id, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        if (p.Arc is { Parts.Count: > 0 } arc)
        {
            StudioService.Snapshot(p, "Before fitting panels to the target length");
            StudioService.FitPanels(arc.Parts, p.FullPanelCount, x => x.Locked);
            arc.CreatedAt = DateTimeOffset.UtcNow;
        }
    }, ct)));

projects.MapDelete("/{id}/arc", (string id, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p => p.Arc = null, ct)));

projects.MapPut("/{id}/characters/{cid}/approve", (string id, string cid, Approve req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        var c = p.Characters.FirstOrDefault(x => x.Id == cid) ?? throw new ArgumentException("No such character.");
        if (c.PortraitFile is null)
        {
            throw new ArgumentException("Draw a portrait first.");
        }
        c.PortraitApproved = req.Approved;
    }, ct)));

projects.MapPost("/{id}/episode", (string id, StartEpisode req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.StartEpisodeAsync(id, req.Mode ?? "test", req.AudioOnly ?? false, req.NewStory ?? false, req.Part ?? 0, ct)));

projects.MapPut("/{id}/episode/{part:int}/panels/{index:int}", (string id, int part, int index, PanelEdit req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.EditPanelAsync(id, part, index, req.Narration, req.ImagePrompt, ct)));

projects.MapPost("/{id}/episode/{part:int}/panels/{index:int}/redraw", (string id, int part, int index, PanelEdit req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.RedrawPanelAsync(id, part, index, req.ImagePrompt, ct)));

projects.MapPost("/{id}/episode/{part:int}/panels/{index:int}/voice", (string id, int part, int index, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.RevoicePanelAsync(id, part, index, ct)));

projects.MapPost("/{id}/episode/{slot:int}/fill", (string id, int slot, FillBeat req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.FillBeatAsync(id, slot, req.Part, req.Beat, ct)));

projects.MapPut("/{id}/bible/{part:int}", (string id, int part, BibleFacts req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        var facts = (req.Facts ?? []).Select(f => f.Trim()).Where(f => f.Length > 0).ToList();
        if (facts.Count == 0)
        {
            p.Bible.Remove(part);
        }
        else
        {
            p.Bible[part] = facts;
        }
    }, ct)));

projects.MapPost("/{id}/bible/{part:int}/collect", (string id, int part, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.CollectBibleAsync(id, part, ct)));

projects.MapPost("/{id}/queue", (string id, StartFinal req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.StartQueueAsync(id, req.AudioOnly ?? false, ct)));

projects.MapPost("/{id}/queue/resume", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.ResumeQueueAsync(id, ct)));

projects.MapPost("/{id}/queue/stop", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.StopQueueAsync(id, ct)));

projects.MapGet("/{id}/episode/{slot:int}/captions.srt", async (string id, int slot, IServiceProvider sp, CancellationToken ct) =>
{
    if (sp.GetService<StudioService>() is not { } studio)
    {
        return NoKey();
    }
    try
    {
        var srt = await studio.CaptionsAsync(id, slot, ct);
        var name = slot == 0 ? "episode.srt" : $"part-{slot:00}.srt";
        return Results.File(System.Text.Encoding.UTF8.GetBytes(srt), "application/x-subrip", name);
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

projects.MapGet("/{id}/final/captions.srt", async (string id, IServiceProvider sp, CancellationToken ct) =>
{
    if (sp.GetService<StudioService>() is not { } studio)
    {
        return NoKey();
    }
    try
    {
        return Results.File(System.Text.Encoding.UTF8.GetBytes(await studio.FinalCaptionsAsync(id, ct)), "application/x-subrip", "final.srt");
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

projects.MapPut("/{id}/character-voices", (string id, Toggle req, ProjectStore store, CancellationToken ct) =>
    Handle(() => store.UpdateAsync(id, p => p.CharacterVoices = req.Enabled, ct)));

projects.MapPut("/{id}/captions", (string id, CaptionSettings req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p => p.BurnCaptions = req.Burn, ct)));

projects.MapPost("/{id}/episode/{slot:int}/check", (string id, int slot, CheckRequest req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.StartCheckAsync(id, slot, req.All ?? false, ct)));

projects.MapPost("/{id}/episode/{slot:int}/check/redraw", (string id, int slot, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.StartRedrawFlaggedAsync(id, slot, ct)));

projects.MapPost("/{id}/episode/{slot:int}/panels/{index:int}/accept", (string id, int slot, int index, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.AcceptPanelAsync(id, slot, index, ct)));

projects.MapPost("/{id}/final", (string id, StartFinal req, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.StartFinalAsync(id, req.AudioOnly ?? false, ct)));

projects.MapPost("/{id}/final/kit", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DraftPublishKitAsync(id, ct)));

projects.MapPut("/{id}/final/kit", (string id, PublishKit req, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p =>
    {
        p.Final ??= new FinalCut();
        p.Final.YouTubeTitle = req.Title ?? p.Final.YouTubeTitle;
        p.Final.Description = req.Description ?? p.Final.Description;
        p.Final.Tags = req.Tags ?? p.Final.Tags;
        p.Final.ThumbnailIdea = req.ThumbnailIdea ?? p.Final.ThumbnailIdea;
        p.Final.ThumbnailText = req.ThumbnailText ?? p.Final.ThumbnailText;
    }, ct)));

projects.MapPost("/{id}/final/thumbnail", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.DrawThumbnailAsync(id, ct)));

// ---------- Pronunciation ----------

projects.MapPut("/{id}/pronunciations", (string id, List<Pronunciation> incoming, ProjectStore store, CancellationToken ct) => Handle(async () =>
    await store.UpdateAsync(id, p => p.Pronunciations = Pronouncer.Clean(incoming), ct)));

projects.MapPost("/{id}/pronunciations/suggest", (string id, IServiceProvider sp, CancellationToken ct) =>
    Studio(sp, s => s.SuggestPronunciationsAsync(id, ct)));

// Speaks a short respelling in the chosen voice and returns the MP3 (not stored).
projects.MapPost("/{id}/pronunciations/sample", async (string id, PronunciationSample req, IServiceProvider sp, CancellationToken ct) =>
{
    if (sp.GetService<StudioService>() is not { } studio)
    {
        return NoKey();
    }
    try
    {
        var speech = await studio.PronunciationSampleAsync(id, req.Text ?? "", ct);
        return Results.File(speech.Bytes, "audio/mpeg");
    }
    catch (KeyNotFoundException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound);
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
    }
    catch (OpenRouterException ex)
    {
        return Upstream(ex);
    }
});

projects.MapGet("/{id}/files/{name}", (string id, string name, ProjectStore store) =>
{
    try
    {
        var path = store.FilePath(id, name);
        if (!File.Exists(path))
        {
            return Results.NotFound();
        }
        var type = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".mp3" => "audio/mpeg",
            ".mp4" => "video/mp4",
            _ => "application/octet-stream",
        };
        return Results.File(path, type, enableRangeProcessing: true);
    }
    catch (ArgumentException)
    {
        return Results.BadRequest();
    }
});

app.MapFallbackToFile("index.html").AllowAnonymous();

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

// Gives a new story to the signed-in account.
async Task<Project> Own(ProjectStore store, Project p, HttpContext ctx, CancellationToken ct)
{
    var uid = Uid(ctx);
    owners[p.Id] = uid;
    return await store.UpdateAsync(p.Id, x => x.OwnerId = uid, ct);
}

static string? Uid(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);

static bool IsAdmin(HttpContext ctx) => ctx.User.HasClaim("admin", "true");

// Your own stories; an admin also sees stories from before accounts (no owner).
static bool CanSee(ClaimsPrincipal user, string? owner) =>
    user.FindFirstValue(ClaimTypes.NameIdentifier) is { } uid && (owner == uid || (owner is null && user.HasClaim("admin", "true")));

static Task SignIn(HttpContext ctx, AppUser user) =>
    ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim("admin", user.IsAdmin ? "true" : "false"),
        ], CookieAuthenticationDefaults.AuthenticationScheme)),
        new AuthenticationProperties { IsPersistent = true });

static async Task<IResult> Handle(Func<Task<Project>> action)
{
    try
    {
        return Results.Ok(await action());
    }
    catch (KeyNotFoundException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound);
    }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
    }
    catch (OpenRouterException ex)
    {
        return Upstream(ex);
    }
    catch (Exception ex) when (ex is System.Text.Json.JsonException or HttpRequestException or TaskCanceledException)
    {
        return Results.Problem($"OpenRouter could not be reached or sent an unexpected reply: {ex.Message}",
            statusCode: StatusCodes.Status502BadGateway);
    }
}

static Task<IResult> Studio(IServiceProvider sp, Func<StudioService, Task<Project>> action) =>
    sp.GetService<StudioService>() is { } studio ? Handle(() => action(studio)) : Task.FromResult(NoKey());

static IResult NoKey() => Results.Problem(
    "No OpenRouter key. Run: dotnet user-secrets set OpenRouter:ApiKey <key> --project src/Manhwa.Api, then restart.",
    statusCode: StatusCodes.Status503ServiceUnavailable);

static IResult Upstream(OpenRouterException ex) => Results.Problem(
    ex.Status switch
    {
        429 => "OpenRouter rate limit reached. Free models allow 20 requests a minute and 50 a day until $10 of credits has been bought.",
        402 => "OpenRouter says this key can't afford the request: either your credit balance is low, or the key's own spending " +
               "limit (set on the key at openrouter.ai/settings/keys) is nearly used up. Raise or remove the key's limit, or add credit. " +
               "Details: " + ex.Message,
        _ => ex.Message,
    },
    statusCode: ex.Status == 429 ? StatusCodes.Status429TooManyRequests : StatusCodes.Status502BadGateway);

internal sealed record SampleRequest(string? VoiceId);

internal sealed record VoiceChoice(string? VoiceId);

internal sealed record CustomVoiceRequest(string? IdOrLink, string? Name);

internal sealed record NewProject(string? Title);

internal sealed record Credentials(string? Username, string? Password);

internal sealed record PasswordChange(string? Current, string? New);

internal sealed record NewUser(string? Username, string? Password, bool? IsAdmin);

internal sealed record NewPassword(string? Password);

internal sealed record TourSeen(string? Tour, bool? Reset);

internal sealed record SpendSettings(decimal? DailyCapUsd, decimal? ConfirmAboveUsd);

internal sealed record StoryBudget(decimal? BudgetUsd);

internal sealed record ArcNote(string? Note);
internal sealed record CheckRequest(bool? All);
internal sealed record CaptionSettings(bool Burn);
internal sealed record Toggle(bool Enabled);
internal sealed record NoteStates(Dictionary<string, string>? States);
internal sealed record FillBeat(int Part, int Beat);
internal sealed record BibleFacts(List<string>? Facts);
internal sealed record PanelEdit(string? Narration, string? ImagePrompt);
internal sealed record StartFinal(bool? AudioOnly);
internal sealed record PublishKit(string? Title, string? Description, string? Tags, string? ThumbnailIdea, string? ThumbnailText);
internal sealed record RestoreArc(int Index);
internal sealed record ArcDetail(List<int>? Parts);
internal sealed record StoryUpdate(string? Title, string? Genre, ContentSettings? Content, string? Premise, string? NarrationStyle, int? TargetMinutes, int? WordsPerPanel);

internal sealed record StyleEdit(string? Name, string? Prompt);

internal sealed record ChooseStyle(int Index);

internal sealed record Approve(bool Approved);
internal sealed record ViewRedraw(string? View, string? Note);

internal sealed record StartEpisode(string? Mode, bool? AudioOnly, bool? NewStory, int? Part);

internal sealed record PronunciationSample(string? Text);

internal sealed record PreviouslyEdit(string? Recap, List<string>? Facts);
