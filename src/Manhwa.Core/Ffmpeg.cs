using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Manhwa.Core;

/// <summary>Runs ffmpeg and ffprobe, which must be on PATH (or set FFMPEG_DIR).</summary>
public sealed class Ffmpeg
{
    private const int Fps = 30;
    private readonly string _ffmpeg;
    private readonly string _ffprobe;

    public Ffmpeg()
    {
        var dir = Environment.GetEnvironmentVariable("FFMPEG_DIR");
        var ext = OperatingSystem.IsWindows() ? ".exe" : "";
        _ffmpeg = string.IsNullOrWhiteSpace(dir) ? "ffmpeg" : Path.Combine(dir, "ffmpeg" + ext);
        _ffprobe = string.IsNullOrWhiteSpace(dir) ? "ffprobe" : Path.Combine(dir, "ffprobe" + ext);
    }

    public async Task EnsureAvailableAsync()
    {
        try
        {
            await RunAsync(_ffmpeg, ["-hide_banner", "-version"]);
            await RunAsync(_ffprobe, ["-hide_banner", "-version"]);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "ffmpeg/ffprobe not found. Install ffmpeg (winget install Gyan.FFmpeg) or set FFMPEG_DIR.", ex);
        }
    }

    public async Task<double> GetDurationSecondsAsync(string file)
    {
        var output = await RunAsync(_ffprobe,
            ["-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", file]);
        return double.Parse(output.Trim(), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// One still image to a 1080p clip with a slow centred zoom (Ken Burns). The image is first upscaled
    /// with lanczos so zoompan has enough pixels to move smoothly.
    /// </summary>
    public async Task StillToClipAsync(string image, double seconds, string outFile, double maxZoom = 1.08)
    {
        var frames = Math.Max(1, (int)Math.Round(seconds * Fps));
        var step = (maxZoom - 1.0) / frames;
        var zoom = string.Create(CultureInfo.InvariantCulture, $"min(zoom+{step:0.000000},{maxZoom:0.00})");
        var filter = "scale=3840:2160:force_original_aspect_ratio=increase:flags=lanczos,crop=3840:2160," +
                     $"zoompan=z='{zoom}':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)'" +
                     $":d={frames}:s=1920x1080:fps={Fps},format=yuv420p";
        await RunAsync(_ffmpeg,
        [
            "-y", "-hide_banner", "-loglevel", "error",
            "-i", image,
            "-vf", filter,
            "-frames:v", frames.ToString(CultureInfo.InvariantCulture),
            "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-r", Fps.ToString(CultureInfo.InvariantCulture),
            outFile,
        ]);
    }

    /// <summary>Pads or trims an audio file to an exact length as 48 kHz stereo WAV.</summary>
    public Task PadAudioAsync(string audio, double seconds, string outWav) =>
        RunAsync(_ffmpeg,
        [
            "-y", "-hide_banner", "-loglevel", "error",
            "-i", audio,
            "-af", string.Create(CultureInfo.InvariantCulture, $"apad=whole_dur={seconds:0.000}"),
            "-t", seconds.ToString("0.000", CultureInfo.InvariantCulture),
            "-ar", "48000", "-ac", "2",
            outWav,
        ]);

    public Task SilenceAsync(double seconds, string outWav) =>
        RunAsync(_ffmpeg,
        [
            "-y", "-hide_banner", "-loglevel", "error",
            "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo",
            "-t", seconds.ToString("0.000", CultureInfo.InvariantCulture),
            outWav,
        ]);

    /// <summary>Joins files with the concat demuxer (inputs must share codec settings).</summary>
    public async Task ConcatAsync(IReadOnlyList<string> inputs, string outFile, bool copy = true)
    {
        var list = Path.ChangeExtension(outFile, ".concat.txt");
        var sb = new StringBuilder();
        foreach (var input in inputs)
        {
            sb.Append("file '").Append(Path.GetFullPath(input).Replace("\\", "/").Replace("'", "'\\''")).Append("'\n");
        }
        await File.WriteAllTextAsync(list, sb.ToString());
        var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", list };
        if (copy)
        {
            args.AddRange(["-c", "copy"]);
        }
        args.Add(outFile);
        await RunAsync(_ffmpeg, args);
    }

    /// <summary>Muxes video and narration into a YouTube-ready MP4, loudness-normalised to -14 LUFS.</summary>
    public Task MuxAsync(string video, string audio, string outFile) =>
        RunAsync(_ffmpeg,
        [
            "-y", "-hide_banner", "-loglevel", "error",
            "-i", video, "-i", audio,
            "-map", "0:v:0", "-map", "1:a:0",
            "-c:v", "copy",
            "-af", "loudnorm=I=-14:TP=-1.5:LRA=11",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000",
            "-movflags", "+faststart", "-shortest",
            outFile,
        ]);

    /// <summary>
    /// Burns SRT captions into a video: bold white text with a dark outline near the bottom, the usual recap look.
    /// Runs in the captions' folder so the file name needs no escaping inside the filter (Windows paths break it).
    /// </summary>
    public Task BurnCaptionsAsync(string video, string srtInWorkDir, string outFile, string workDir) =>
        RunAsync(_ffmpeg,
        [
            "-y", "-hide_banner", "-loglevel", "error",
            "-i", Path.GetFullPath(video),
            "-vf", $"subtitles={Path.GetFileName(srtInWorkDir)}:force_style='FontName=Arial,Fontsize=20,Bold=1,PrimaryColour=&H00FFFFFF,OutlineColour=&H00000000,BorderStyle=1,Outline=2,Shadow=1,MarginV=28'",
            "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p",
            "-an",
            Path.GetFullPath(outFile),
        ], workDir);

    /// <summary>Joins short voice clips (narrator and characters) into one MP3, with a short breath between them.</summary>
    public async Task JoinClipsToMp3Async(IReadOnlyList<string> clips, string outFile, string workDir)
    {
        Directory.CreateDirectory(workDir);
        var stamp = Guid.NewGuid().ToString("n")[..8];
        var wavs = new List<string>();
        var gap = Path.Combine(workDir, $"gap-{stamp}.wav");
        await SilenceAsync(0.15, gap);
        for (var i = 0; i < clips.Count; i++)
        {
            var wav = Path.Combine(workDir, $"clip-{stamp}-{i:00}.wav");
            await ToWavAsync(clips[i], wav);
            if (i > 0)
            {
                wavs.Add(gap);
            }
            wavs.Add(wav);
        }
        var joined = Path.Combine(workDir, $"joined-{stamp}.wav");
        await ConcatAsync(wavs, joined);
        await RunAsync(_ffmpeg, ["-y", "-hide_banner", "-loglevel", "error", "-i", joined, "-c:a", "libmp3lame", "-b:a", "192k", outFile]);
        foreach (var f in wavs.Distinct().Append(joined).Append(Path.ChangeExtension(joined, ".concat.txt")))
        {
            try { File.Delete(f); } catch (IOException) { }
        }
    }

    /// <summary>The audio of any file (MP3 or MP4) as 48 kHz stereo WAV, for joining.</summary>
    public Task ToWavAsync(string input, string outWav) =>
        RunAsync(_ffmpeg, ["-y", "-hide_banner", "-loglevel", "error", "-i", input, "-vn", "-ar", "48000", "-ac", "2", outWav]);

    /// <summary>Encodes narration to an MP3 for listening, loudness-normalised to -14 LUFS.</summary>
    public Task EncodeMp3Async(string audio, string outFile) =>
        RunAsync(_ffmpeg,
        [
            "-y", "-hide_banner", "-loglevel", "error",
            "-i", audio, "-vn",
            "-af", "loudnorm=I=-14:TP=-1.5:LRA=11",
            "-c:a", "libmp3lame", "-b:a", "192k", "-ar", "44100",
            outFile,
        ]);

    /// <summary>
    /// Puts character views side by side at the same height on a light grey page, with a row of colour swatches
    /// (hex like "#1A1A1A") underneath. Used for the turnaround sheet.
    /// </summary>
    public async Task StitchSheetAsync(IReadOnlyList<string> images, IReadOnlyList<string> hexColours, string outFile)
    {
        if (images.Count == 0)
        {
            throw new ArgumentException("No images to put together.");
        }
        const int h = 1024, swatch = 120, gap = 20;
        var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error" };
        foreach (var img in images)
        {
            args.AddRange(["-i", img]);
        }
        var f = new StringBuilder();
        for (var i = 0; i < images.Count; i++)
        {
            f.Append(CultureInfo.InvariantCulture, $"[{i}:v]scale=-2:{h},format=rgb24[v{i}];");
        }
        if (images.Count > 1)
        {
            for (var i = 0; i < images.Count; i++)
            {
                f.Append(CultureInfo.InvariantCulture, $"[v{i}]");
            }
            f.Append(CultureInfo.InvariantCulture, $"hstack=inputs={images.Count}[row];");
        }
        else
        {
            f.Append("[v0]null[row];");
        }
        var colours = hexColours
            .Select(c => c.Trim().TrimStart('#'))
            .Where(c => c.Length == 6 && c.All(Uri.IsHexDigit))
            .ToList();
        var band = colours.Count == 0 ? 0 : swatch + 2 * gap;
        f.Append(CultureInfo.InvariantCulture, $"[row]pad=iw:ih+{band}:0:0:color=0xD9D9D9");
        for (var k = 0; k < colours.Count; k++)
        {
            f.Append(CultureInfo.InvariantCulture,
                $",drawbox=x={gap + k * (swatch + gap)}:y={h + gap}:w={swatch}:h={swatch}:color=0x{colours[k]}:t=fill");
        }
        f.Append("[out]");
        args.AddRange(["-filter_complex", f.ToString(), "-map", "[out]", "-frames:v", "1", outFile]);
        await RunAsync(_ffmpeg, args);
    }

    private static async Task<string> RunAsync(string exe, IEnumerable<string> args, string? workDir = null)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = workDir ?? "",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {exe}.");
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"{Path.GetFileName(exe)} failed ({proc.ExitCode}): {await stderr}");
        }
        return await stdout;
    }
}
