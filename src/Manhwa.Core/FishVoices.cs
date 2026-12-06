namespace Manhwa.Core;

/// <summary>
/// OpenRouter publishes no voice list for Fish Audio models; Fish voices are ids from the Fish Audio voice library
/// (https://fish.audio, the id in a voice's URL: fish.audio/m/{id}). These are Fish's featured English voices,
/// from the Creative Claw catalog (https://creativeclaw.co/voices/fish.md). More can be added by id in the app.
/// </summary>
public static class FishVoices
{
    public static bool Applies(string model) => model.StartsWith("fish-audio/", StringComparison.OrdinalIgnoreCase);

    public static readonly IReadOnlyList<VoiceInfo> Featured =
    [
        new("bf322df2096a46f18c579d0baa36f41d", "Adrian", "male, English, steady and reliable narrator"),
        new("536d3a5e000945adb7038665781a4aca", "Ethan", "male, English, clear and calm explainer"),
        new("79d0bd3e4e5444b18f7b6d89b5927bf1", "Jordan", "male, English, measured and confident speaker"),
        new("e3cd384158934cc9a01029cd7d278634", "Laura", "female, English, warm and confident narrator"),
        new("c70cfb98867a4bfb9ae20d2401257b92", "Delia", "female, English (US), confident narration and dialogue"),
        new("9a9cf47702da476aa4629e2506d4a857", "Hannah", "female, English, friendly and confident"),
        new("933563129e564b19a115bedd57b7406a", "Sarah", "female, English, gentle and conversational"),
        new("f3a2b90078d54a65af4b95f63bc7798e", "Sheila", "female, English (US), young, for characters and dialogue"),
        new("b347db033a6549378b48d00acb0d06cd", "Selene", "female, English, soft and meditative"),
    ];
}
