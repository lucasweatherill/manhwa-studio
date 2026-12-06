# Manhwa Studio

Turns a story idea into a narrated, manhwa-style YouTube video using your own OpenRouter key:
GLM 5.3 for the story, FLUX 3.1 Image for art, Fish Audio S3 Pro or Qwen TTS for voice, and ffmpeg to assemble the video.

The full plan (features, architecture, pipeline, data model, costs, roadmap) lives in the project's plan doc.

## Web app (voice picker so far)

```powershell
dotnet user-secrets set OpenRouter:ApiKey sk-or-... --project src/Manhwa.Api   # once; stored outside the repo
dotnet run --project src/Manhwa.Api
```

It opens http://localhost:5180 in your browser. The first build also builds the React + Tailwind front end, so it needs [Node.js](https://nodejs.org) (`winget install OpenJS.NodeJS.LTS`). After changing the front end, run `npm run build` in `web/`, or `npm run dev` for hot reload on http://localhost:5173.

**Voices page:** lists the Fish Audio S3 Pro voices, records an 8-second sample of a voice the first time you play it, and stores it in `data/voices/`. Stored samples replay for free and are never recorded again. "Use this voice" saves your choice to `data/settings.json`, which the spike also uses.

## Phase 0 spike

`src/Manhwa.Spike` is a console app that checks every model and the video pipeline end to end before the main build, and logs what each call really costs.

It makes:

| File | What it is |
| --- | --- |
| `story.json` | GLM 5.3's 5-panel scene: style, hero description, image prompts, 20 to 25 words of narration per panel |
| `anchor-1k-quality.png` | Character reference portrait, passed to every panel as a reference image |
| `compare-panel1-*.png` | Panel 1 at 1K fast, 1K quality, 2K fast and 2K quality |
| `panel1..5-1k-low.png` | All 5 panels at 1K fast, using the anchor as a reference |
| `voice-panel1..5.mp3` | Narration from Fish Audio S3 Pro (free) |
| `voice-compare-alt-panel1.mp3` | Panel 1 narration from Qwen TTS Flash, for comparison |
| `voices-*.json` | The voice lists OpenRouter returns for each speech model |
| `episode-1080p.mp4` | The 5 panels with slow zoom and narration, 1080p, H.264 + AAC, -14 LUFS |
| `compare-1k-fast_1k-quality_2k-fast_2k-quality.mp4` | The 4 versions of panel 1, 4 seconds each, to judge quality on a real screen |
| `costs.csv` | Cost and time of every call |

Expected spend is about $0.35 to $0.45.

### Run it (Windows, PowerShell)

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and ffmpeg (`winget install Gyan.FFmpeg`), then open a new terminal.
2. Set your key for this terminal only:
   ```powershell
   $env:OPENROUTER_API_KEY = "sk-or-..."
   ```
3. From the repo folder:
   ```powershell
   dotnet run --project src/Manhwa.Spike
   ```
   Output goes to `out/<date-time>/`. To pass your own folder and premise:
   ```powershell
   dotnet run --project src/Manhwa.Spike -- out/test1 "A street fighter in 1990s Seoul discovers she can see 3 seconds into the future"
   ```

### Pick a voice

```powershell
dotnet run --project src/Manhwa.Spike -- voices
```

This records the same 8-second line in up to 12 voices (pass a number after `voices` to change that) into the shared `data/voices/` store, skipping any already recorded. Listen and choose in the web app's Voices page; the spike then uses that voice. `$env:VOICE = "<voice id>"` overrides it.

Free models allow 20 requests a minute and 50 a day until your account has bought $10 of credits, so keep the sample count modest.

### Settings

Every setting can be overridden with an environment variable:

| Variable | Default |
| --- | --- |
| `STORY_MODEL` | `z-ai/glm-5.3` |
| `STORY_REASONING_EFFORT` | `low` (`low`, `high` or `max`) |
| `IMAGE_MODEL` | `black-forest-labs/flux-3-1-image` |
| `VOICE_MODEL` | `fish-audio/s3-pro:free` |
| `VOICE` | first voice from OpenRouter's voice list, else the model default |
| `ALT_VOICE_MODEL` | `qwen/qwen-audio-3.1-tts-flash` |
| `ALT_VOICE` | first voice from the list, else the model default |
| `PANEL_PADDING_SECONDS` | `0.4` |
| `PREMISE` | a disgraced starship pilot's last mission |
| `FFMPEG_DIR` | ffmpeg on PATH |

Never commit your key. `.env` files are git-ignored.

### What to check after a run

- Does `compare-...mp4` show a visible difference between 1K fast and the others on your TV or monitor?
- Does the character in panels 2 to 5 match the anchor portrait?
- Fish vs Qwen voice: which suits the channel?
- `costs.csv`: real per-image prices at each tier, and whether speech costs are reported.
