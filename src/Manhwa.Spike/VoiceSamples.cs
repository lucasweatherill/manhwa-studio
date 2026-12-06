using Manhwa.Core;

namespace Manhwa.Spike;

/// <summary>
/// Records a short sample for each voice into the shared data/voices store (skipping ones already recorded).
/// Listen to them in the web app's Voices page.
/// </summary>
public static class VoiceSamples
{
    public static async Task<int> RunAsync(OpenRouterClient client, string model, string dataDir, int maxVoices)
    {
        var library = new VoiceLibrary(client, dataDir);
        var voices = await library.GetVoicesAsync(model);
        Console.WriteLine($"{voices.Count} voices for {model}; recording up to {maxVoices} into {dataDir}");

        var recorded = 0;
        foreach (var voice in voices.Take(maxVoices))
        {
            var label = voice.Name ?? voice.Id;
            try
            {
                var (_, isNew) = await library.EnsureSampleAsync(model, voice.Id);
                recorded += isNew ? 1 : 0;
                Console.WriteLine($"  {label}: {(isNew ? "recorded" : "already stored")}");
            }
            catch (OpenRouterException ex) when (ex.Status == 429)
            {
                Console.WriteLine("  Rate limit reached (free models: 20 a minute, 50 a day under $10 of credits). Stopping.");
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  {label}: failed, {ex.Message}");
            }
        }
        Console.WriteLine($"{recorded} new samples. Open the web app's Voices page to listen and choose.");
        return 0;
    }
}
