namespace Manhwa.Core;

/// <summary>Prompt fragments shared by every generation step.</summary>
public static class Prompts
{
    /// <summary>Added to every image prompt.</summary>
    /// <summary>Stops the writer leaking later story events into panels (text and image prompts).</summary>
    public const string NoFutureKnowledge =
        "NO FUTURE KNOWLEDGE: write every panel strictly from what exists and has happened up to that exact moment. " +
        "image_prompt must describe only what is physically present at that instant: no objects, screens, interfaces, " +
        "powers, auras, weapons, creatures, injuries, outfits, places or characters that have not yet appeared in the story " +
        "so far. Narration must not reveal, hint at or foreshadow later events (no \"little did he know\", no \"this would " +
        "change everything\" unless it just did). Something new enters the story only in the panel where it happens. ";

    /// <summary>Tells the image model what the reference images are for, so their content doesn't leak into panels.</summary>
    public const string ReferenceUse =
        "Use the reference images only for art style and for each character's face, hair and body; do not copy their " +
        "backgrounds, objects, screens or effects. Draw only what this prompt describes. ";

    public const string ImageGuard =
        "No text, no speech bubbles, no captions, no watermark. Characters fully clothed, neutral camera angle, " +
        "no blood or gore.";

    /// <summary>
    /// Keeps stories inside YouTube's advertiser-friendly guidelines, which judge animation like live action:
    /// https://support.google.com/youtube/answer/6162278
    /// </summary>
    public const string ContentRules =
        "CONTENT RULES: the video must earn full ads under YouTube's advertiser-friendly guidelines, " +
        "which treat animated content like live action. " +
        "Death: implied or off-panel only (a fall, a fading light, a dropped weapon, a reaction shot); never a graphic " +
        "body or lingering on suffering. " +
        "Violence: show action and impact, not injury; no blood pools, gore, dismemberment, exposed wounds or torture; " +
        "never violence against children; never glorify real-world violence. " +
        "Romance: attraction, romance and kissing are fine; no sex acts, not even implied or described in narration " +
        "(cut to the next morning); no nudity; no sexualised framing, poses or outfits; nobody under 18 in any romantic " +
        "or sexual framing. Describe attractive characters tastefully and fully clothed. " +
        "Self-harm and suicide: only indirect references, never shown or described. " +
        "Language: at most occasional mild profanity, never slurs. Drugs: never glamorised. " +
        "The first panel is the hook: build tension or mystery, with no violence or injury.";

    /// <summary>Narration styles offered in the app, with the instruction given to the story model.</summary>
    public static readonly IReadOnlyDictionary<string, string> NarrationStyles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hype recap"] = "fast, punchy YouTube recap voice, short sentences, a hook or cliffhanger at the end of most lines",
        ["Epic storyteller"] = "grand and cinematic, like a movie trailer or a legend being told",
        ["Dark and dramatic"] = "slow, heavy and tense, suited to revenge, horror and tragedy",
        ["Clear and faithful"] = "calm, plain retelling that follows events closely, no hype",
        ["First person (the hero tells it)"] = "the main character narrates as \"I\", personal and immersive",
        ["Inner monologue"] = "third person narration mixed with the hero's own thoughts in short asides",
        ["Light and funny"] = "playful and sarcastic, pokes fun at the tropes while following the plot",
        ["Romantic and emotional"] = "warm, soft and heartfelt, lingers on glances and feelings",
        ["Mystery and suspense"] = "withholds and teases, plants questions the viewer wants answered",
        ["Explainer"] = "explains the world, power system, ranks and rules as the story goes",
        ["Documentary"] = "detached and factual, like a historian or nature documentary narrator",
    };

    public static string Narration(string style) =>
        NarrationStyles.TryGetValue(style.Trim(), out var guide) ? $"{style} ({guide})." : $"{style}.";
}
