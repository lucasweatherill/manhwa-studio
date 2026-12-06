namespace Manhwa.Core;

/// <summary>Prompt fragments shared by every generation step.</summary>
public static class Prompts
{
    /// <summary>Added to every image prompt.</summary>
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
}
