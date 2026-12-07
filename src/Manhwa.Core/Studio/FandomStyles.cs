namespace Manhwa.Core.Studio;

/// <summary>
/// Ready-made art styles for each fan fiction world, so a story set in that world looks like it belongs there.
/// Described in plain visual terms (line work, palette, lighting, rendering), never by franchise, studio or artist
/// name: image models often refuse those, and a look is not the same as copying the original's art.
/// </summary>
public static class FandomStyles
{
    public sealed record Fandom(string Look, StyleOption[] Styles);

    private static StyleOption S(string name, string pitch, string prompt) => new() { Name = name, Pitch = pitch, Prompt = prompt };

    /// <summary>The fan fiction world from a genre list such as "Fan fiction: Naruto, Action", or null.</summary>
    public static string? WorldOf(string genre)
    {
        foreach (var g in genre.Split([',', ';', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var i = g.IndexOf("Fan fiction:", StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                var name = g[(i + "Fan fiction:".Length)..].Trim().TrimEnd('.').Trim();
                var key = All.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
                return key ?? (name.Length > 0 ? name : null);
            }
        }
        return null;
    }

    /// <summary>
    /// For a story set in a known fan fiction world: fills in that world's preset styles and picks the first (the one
    /// closest to the source's look), unless the creator already has styles of their own or has drawn samples.
    /// Swaps them when the world changes and the presets are untouched. Returns true if anything changed.
    /// </summary>
    public static bool ApplyDefaults(Project p)
    {
        if (WorldOf(p.Genre) is not { } world || !All.ContainsKey(world))
        {
            return false;
        }
        var presets = PresetsFor(world);
        if (p.Styles.Select(s => s.Prompt).SequenceEqual(presets.Select(s => s.Prompt)))
        {
            return false; // already this world's presets
        }
        var untouched = p.Styles.All(s => s.SampleFile is null && All.Values.Any(f => f.Styles.Any(x => x.Prompt == s.Prompt)));
        if (!untouched)
        {
            return false;
        }
        p.Styles = presets;
        p.ChosenStyle = 0;
        return true;
    }

    /// <summary>Fresh copies of the world's preset styles (no samples drawn yet), or empty for an unknown world.</summary>
    public static List<StyleOption> PresetsFor(string world) =>
        All.TryGetValue(world, out var f)
            ? f.Styles.Select(s => new StyleOption { Name = s.Name, Pitch = s.Pitch, Prompt = s.Prompt }).ToList()
            : [];

    public static readonly IReadOnlyDictionary<string, Fandom> All = new Dictionary<string, Fandom>(StringComparer.OrdinalIgnoreCase)
    {
        ["Harry Potter"] = new(
            "warm candlelit British gothic fantasy: muted jewel tones, old stone and wood textures, soft storybook painting with cosy shadows",
            [
                S("Candlelit storybook", "Warm, cosy and magical, like an illustrated school-year novel.",
                    "Painterly storybook illustration, soft brush textures, warm candlelight glow, muted jewel tones of burgundy, emerald, gold and navy, gentle ink outlines, cosy deep shadows, slightly whimsical proportions, rich detail, nostalgic British gothic fantasy mood"),
                S("Dark academia", "Moodier and older, for darker years and mysteries.",
                    "Cinematic dark academia manhwa, desaturated teal and amber grade, heavy chiaroscuro, fine ink line work, foggy atmospheric depth, rain-dark textures, realistic proportions, brooding gothic mood, painted lighting with soft bloom"),
                S("Ink and watercolour", "Light and charming, like a sketchbook.",
                    "Loose ink line art with transparent watercolour washes, paper texture showing through, sepia and soft green palette with gold accents, hand-drawn crosshatching in shadows, airy whimsical feel, vintage fantasy book illustration"),
                S("Bright school manhwa", "Clean full-colour webtoon look, easy to read on phones.",
                    "Clean modern school-life manhwa, crisp thin line art, soft cel shading, warm saturated colours with burgundy and gold accents, glowing rim light, expressive faces, polished digital colouring, magical sparkle highlights"),
            ]),
        ["Star Wars"] = new(
            "cinematic used-future space opera: weathered surfaces, dusty desert golds against cold blues, dramatic glowing light sources and lens flares",
            [
                S("Cinematic space opera", "Big-screen sci-fi epic with dramatic light.",
                    "Cinematic space opera concept art, painterly realism, weathered used-future textures, dramatic rim lighting from glowing sources, warm dusty gold against cold steel blue, anamorphic lens flare, wide film grain, epic heroic mood"),
                S("Retro poster", "Bold 70s sci-fi poster painting.",
                    "Retro 1970s sci-fi poster painting, airbrushed gradients, bold heroic composition, saturated orange, teal and deep purple, glowing highlights, slightly grainy print texture, painted realism with soft edges, nostalgic adventure mood"),
                S("Dark rebellion", "Grim and gritty, for war stories.",
                    "Gritty war-film manhwa, heavy ink shadows, desaturated grey-green and rust palette with sharp red accents, smoke and haze, harsh side lighting, scratchy textured line work, tense realistic proportions, bleak cinematic mood"),
                S("Animated adventure", "Bright, stylised cartoon-series look.",
                    "Stylised animated-series look, angular simplified shapes, flat painted colour blocks with soft gradients, bold silhouettes, strong rim light, saturated blues and oranges, clean graphic line work, energetic adventure mood"),
            ]),
        ["Marvel"] = new(
            "bright modern superhero comics: bold inks, saturated primary colours, dynamic foreshortening and glossy highlights",
            [
                S("Modern superhero comic", "Glossy, punchy, big-two comic book look.",
                    "Modern American superhero comic art, bold confident inks, saturated primary colours, glossy digital rendering, dynamic foreshortening, strong rim light, crisp highlights on armour and fabric, energetic heroic mood"),
                S("Cinematic blockbuster", "Like a still from a superhero film.",
                    "Cinematic superhero film still, photoreal painted rendering, teal and orange grade, dramatic backlight and lens flare, shallow depth of field, polished heroic lighting, epic blockbuster mood"),
                S("Silver-age pop", "Retro halftone comics with flat colour.",
                    "Retro 1960s comic book style, thick black outlines, flat bright primary colours, halftone dot shading, slightly off-register print texture, bold graphic shapes, optimistic pop-art mood"),
                S("Action manhwa", "Webtoon action look for a fresh take.",
                    "Sleek action manhwa, sharp thin line art, cel shading with glowing effects lighting, saturated colour accents on dark backgrounds, speed-line energy, dramatic angles, polished digital webtoon finish"),
            ]),
        ["DC"] = new(
            "moody, iconic superhero comics: deep shadows, high contrast, gothic city nights mixed with bright heroic primaries",
            [
                S("Gothic noir comic", "Dark, rain-soaked and dramatic.",
                    "Gothic noir comic art, heavy black ink shadows, high contrast, rain-soaked night palette of deep blue and charcoal with sodium-orange highlights, dramatic low angles, gritty textured inking, brooding detective mood"),
                S("Iconic heroic", "Bright, classic and larger than life.",
                    "Classic heroic comic art, clean bold inks, bright primary reds, blues and golds, idealised proportions, sunlit sky lighting, crisp cel rendering, inspiring larger-than-life mood"),
                S("Painted graphic novel", "Prestige painted comic look.",
                    "Fully painted graphic novel illustration, gouache and oil textures, realistic lighting, rich muted colours, dramatic composition, visible brush strokes, solemn mythic mood"),
                S("Animated series", "Bold, simple shapes and strong silhouettes.",
                    "Stylised animated-series look, simplified angular shapes, flat colours with hard-edged shadows, bold black silhouettes, art-deco influenced design sensibility, limited muted palette with strong accent colours, dramatic noir mood"),
            ]),
        ["Lord of the Rings"] = new(
            "epic high fantasy: painterly landscapes, natural earthy palettes, golden light and misty mountains, old-world grandeur",
            [
                S("Epic fantasy painting", "Grand, painterly and timeless.",
                    "Epic high-fantasy oil painting, rich earthy palette of moss green, stone grey and warm gold, soft golden-hour light, misty atmospheric depth, detailed natural textures, sweeping scale, timeless heroic mood"),
                S("Old book illustration", "Like engravings in an old edition.",
                    "Vintage book illustration, pen and ink with fine crosshatching, limited sepia and muted watercolour tints, parchment texture, delicate line work, classic storybook composition, old-world legend mood"),
                S("Dark journey", "Grim, cold and dramatic for war and peril.",
                    "Dark fantasy manhwa, cold desaturated blues and ash greys with ember-orange highlights, heavy shadows, smoky haze, rough textured inks, dramatic storm lighting, ominous perilous mood"),
                S("Luminous elven", "Ethereal and soft, glowing light.",
                    "Ethereal fantasy illustration, soft luminous rendering, pale silver, sage and gold palette, gentle glow and light rays, flowing graceful line work, dreamy atmospheric haze, serene ancient mood"),
            ]),
        ["Game of Thrones"] = new(
            "grim, grounded medieval drama: cold steel and stone, firelight, muted naturalistic colours and cinematic realism",
            [
                S("Grim medieval drama", "Gritty, cinematic and grounded.",
                    "Grounded medieval drama, cinematic painterly realism, cold desaturated palette of steel grey, slate blue and mud brown, warm firelight accents, heavy shadows, rough textures, tense brutal mood"),
                S("Frozen north", "Icy, stark and haunting.",
                    "Stark winter illustration, pale icy blues and white with charcoal shadows, harsh flat light, snow haze, fine detailed inks, minimal colour accents of blood red, cold haunting mood"),
                S("Courtly intrigue", "Rich, candlelit and scheming.",
                    "Renaissance-inspired painting, rich crimson, gold and deep green palette, candlelight chiaroscuro, ornate textures, elegant realistic figures, soft glazing brushwork, scheming courtly mood"),
                S("Dark fantasy manhwa", "Webtoon take with sharp action.",
                    "Dark fantasy manhwa, sharp precise line art, high-contrast cel shading, muted palette with ember and blood-red accents, dramatic lighting, cinematic angles, polished digital finish, ruthless mood"),
            ]),
        ["The Witcher"] = new(
            "dark Slavic folk fantasy: misty forests, muted earth tones, gritty realism with eerie supernatural glows",
            [
                S("Dark folk fantasy", "Misty, gritty and eerie.",
                    "Dark Slavic folk fantasy, painterly realism, muted moss, rust and ash palette, misty forest light, eerie pale supernatural glow, gritty detailed textures, grim weary mood"),
                S("Folk-tale woodcut", "Like a carved old legend.",
                    "Woodcut-inspired illustration, bold carved black lines, limited palette of bone white, rust red and charcoal, rough paper texture, folk-art patterns in shading, ominous fairy-tale mood"),
                S("Monster hunt manhwa", "Sharp action webtoon look.",
                    "Gritty action manhwa, sharp inks with scratchy texture, desaturated cel shading, glowing amber and violet effect light, dramatic low angles, motion blur, tense monster-hunt mood"),
                S("Moody oil painting", "Romantic, dramatic and painterly.",
                    "Romantic-era oil painting style, dramatic skies, deep greens and stormy greys, golden rim light, visible brushwork, atmospheric depth, melancholic heroic mood"),
            ]),
        ["Percy Jackson"] = new(
            "bright modern mythology adventure: sunny saturated colours, Mediterranean blues and golds, energetic youthful action",
            [
                S("Sunny myth adventure", "Bright, fun and heroic.",
                    "Bright modern adventure illustration, clean line art, sunny saturated colours, Mediterranean blues, sea greens and gold, soft cel shading, energetic poses, glowing divine highlights, fun heroic mood"),
                S("Greek vase graphic", "Bold, ancient-pottery inspired.",
                    "Ancient Greek pottery inspired graphic style, bold silhouettes, terracotta orange and black with cream accents, decorative meander patterns in borders, flat shapes, crisp clean lines, mythic storytelling mood"),
                S("Teen webtoon", "Clean, expressive modern webtoon.",
                    "Modern teen webtoon, crisp thin lines, expressive faces, soft gradient shading, bright teal and gold palette, glossy water and lightning effects, polished digital finish, witty adventurous mood"),
                S("Epic painted myth", "Grand painted mythology.",
                    "Epic painted mythology, classical oil painting look, marble whites, deep sea blues and gold, dramatic god-rays, heroic proportions, visible brushwork, awe-inspiring mood"),
            ]),
        ["Hunger Games"] = new(
            "dystopian contrast: drab grey-green districts versus garish colourful capital, harsh natural light and survival grit",
            [
                S("Dystopian survival", "Gritty, grounded and tense.",
                    "Dystopian survival illustration, cinematic realism, drab grey-green and brown palette, harsh natural light, dust and grit textures, tight framing, desaturated film grade, tense desperate mood"),
                S("Capitol spectacle", "Garish, glossy and theatrical.",
                    "Glossy theatrical fashion illustration, hyper-saturated pinks, golds and turquoise, glitter highlights, glamorous stage lighting, sleek digital rendering, unsettling decadent mood"),
                S("Propaganda poster", "Bold graphic rebellion.",
                    "Propaganda poster style, bold flat shapes, limited palette of red, black and cream, strong diagonal composition, screen-print texture, heroic silhouettes, defiant revolutionary mood"),
                S("Arena manhwa", "Sharp action webtoon.",
                    "Action manhwa, sharp line art, muted forest greens with fiery orange accents, dramatic cel shading, motion lines, harsh sunlight and smoke, polished digital finish, survival thriller mood"),
            ]),
        ["Twilight"] = new(
            "moody romantic small-town fantasy: overcast blue-green Pacific Northwest light, pale skin tones, soft glamour",
            [
                S("Overcast romance", "Moody, misty and romantic.",
                    "Moody romantic illustration, overcast blue-green filmic grade, soft diffused light, misty forest haze, pale porcelain skin tones, delicate painterly rendering, gentle glow, longing melancholic mood"),
                S("Romance manhwa", "Glossy, pretty webtoon romance.",
                    "Romance manhwa, delicate thin line art, soft airbrushed shading, glossy eyes and hair highlights, cool pastel blues with warm blush accents, sparkling light particles, dreamy intimate mood"),
                S("Gothic glamour", "Dark, elegant and dramatic.",
                    "Gothic glamour painting, deep crimson, black and ivory palette, dramatic candle and moon light, velvety shadows, elegant figures, smooth digital oil rendering, seductive dangerous mood"),
                S("Sketchy indie", "Quiet, hand-drawn diary feel.",
                    "Indie graphic novel style, soft pencil lines, limited muted teal and grey palette with one warm accent, gentle watercolour wash, quiet negative space, introspective intimate mood"),
            ]),
        ["Star Trek"] = new(
            "optimistic sleek sci-fi: clean bright interiors, primary uniform colours, starfields and glowing consoles",
            [
                S("Bright starship", "Clean, hopeful sci-fi.",
                    "Clean optimistic sci-fi illustration, bright even lighting, sleek smooth surfaces, primary red, gold and blue accents on cool greys, soft glow from screens, crisp digital rendering, hopeful exploratory mood"),
                S("Retro TV pulp", "60s pulp sci-fi colours.",
                    "Retro 1960s sci-fi pulp illustration, saturated gel lighting in magenta, green and amber, painted gouache texture, bold simple shapes, slight grain, adventurous campy mood"),
                S("Cinematic deep space", "Moody and filmic with lens flare.",
                    "Cinematic deep-space concept art, dark blue-black palette with glowing cyan and warm accents, volumetric light beams, lens flare, polished painterly realism, wondrous tense mood"),
                S("Clean sci-fi manhwa", "Sharp, modern webtoon.",
                    "Clean sci-fi manhwa, precise thin line art, soft gradient cel shading, cool white and blue palette with bright uniform-colour accents, glowing interface light, polished digital finish, curious mood"),
            ]),
        ["Doctor Who"] = new(
            "quirky British time-travel adventure: blue time-glow, contrasting eras, playful wonder mixed with eerie menace",
            [
                S("Time-travel whimsy", "Playful, colourful and wondrous.",
                    "Whimsical adventure illustration, lively line art, rich blues and warm oranges, swirling time-glow light, painterly textures, expressive faces, playful wondrous mood"),
                S("Eerie British sci-fi", "Creepy, foggy and tense.",
                    "Eerie British sci-fi, desaturated grey and teal palette, fog and streetlamp glow, deep shadows, fine scratchy inks, unsettling low angles, quietly creepy mood"),
                S("Vortex pop art", "Bold, trippy colour swirls.",
                    "Psychedelic pop-art style, bold outlines, swirling vortex patterns in deep blue, violet and gold, flat graphic colour with halftone texture, dynamic retro energy, mind-bending mood"),
                S("Cosy webtoon", "Bright, friendly modern webtoon.",
                    "Friendly modern webtoon, clean line art, soft cel shading, cosy warm palette with signature deep blue accents, gentle glow effects, expressive comedic faces, warm adventurous mood"),
            ]),
        ["Pokemon"] = new(
            "bright cheerful creature-adventure anime: clean outlines, flat vivid colours, sunny skies and cute rounded designs",
            [
                S("Bright adventure anime", "Cheerful, clean anime look.",
                    "Bright adventure anime style, clean bold outlines, flat vivid colours with simple cel shadows, sunny blue skies, rounded cute shapes, sparkly highlights, cheerful energetic mood"),
                S("Soft watercolour", "Gentle, cosy creature storybook.",
                    "Soft watercolour storybook illustration, gentle pastel greens, yellows and sky blues, light pencil outlines, airy white space, round cute creature-friendly shapes, cosy heartwarming mood"),
                S("Battle shonen", "Intense, energetic battle look.",
                    "Dynamic battle anime style, thick energetic lines, saturated elemental colour effects, speed lines and impact frames, strong cel shading, dramatic angles, high-energy competitive mood"),
                S("Pixel-perfect retro", "Nostalgic handheld-game colours.",
                    "Retro handheld game inspired illustration, clean chunky outlines, limited bright palette, flat colour blocks, subtle dithering texture, simple charming shapes, nostalgic playful mood"),
            ]),
        ["Naruto"] = new(
            "shonen ninja anime: bold clean lines, warm earthy village tones with bright orange accents, dramatic chakra-glow action",
            [
                S("Shonen ninja anime", "Classic energetic ninja anime.",
                    "Classic shonen anime style, bold clean outlines, two-tone cel shading, warm earthy palette with bright orange and blue accents, dramatic speed lines, glowing energy effects, spirited determined mood"),
                S("Ink brush action", "Sumi-e brush strokes and motion.",
                    "Japanese ink-brush action art, sweeping sumi-e strokes, black ink with limited red and orange washes, splatter texture, strong motion, rice-paper texture, fierce dynamic mood"),
                S("Dark shinobi", "Serious, shadowy and tense.",
                    "Dark shinobi manhwa, sharp detailed line art, deep shadow cel shading, muted indigo and charcoal palette with crimson accents, moonlit lighting, dramatic angles, tense serious mood"),
                S("Village slice of life", "Warm, soft and nostalgic.",
                    "Warm slice-of-life anime illustration, soft clean lines, golden afternoon light, muted greens, tans and sky blue, gentle cel shading, cosy nostalgic mood"),
            ]),
        ["One Piece"] = new(
            "exuberant pirate adventure manga: rubbery exaggerated shapes, sunny tropical saturated colours, ocean blues and bold outlines",
            [
                S("Pirate adventure manga", "Bold, bright and wildly fun.",
                    "Exuberant adventure manga style, bold thick outlines, exaggerated expressive proportions, sunny saturated tropical colours, ocean blue and straw gold, simple cel shading, comedic energetic mood"),
                S("Painted high seas", "Sweeping painted ocean epic.",
                    "Painterly high-seas adventure art, rich ocean blues and teal, golden sunlight, foamy textured waves, dramatic skies, visible brush strokes, grand free-spirited mood"),
                S("Wanted-poster retro", "Old paper and ink, nostalgic.",
                    "Vintage parchment illustration, sepia ink lines, aged paper texture, limited brown and faded red palette, hand-drawn crosshatching, playful old-map charm, nostalgic treasure-hunt mood"),
                S("Clean action webtoon", "Modern full-colour action.",
                    "Modern action webtoon, crisp lines, vibrant cel shading, bright tropical palette, strong impact effects and speed lines, glossy highlights, polished digital finish, rousing mood"),
            ]),
        ["Dragon Ball"] = new(
            "classic 80s-90s martial arts anime: clean angular inks, bright primaries, glowing auras and huge energy blasts",
            [
                S("Retro martial arts anime", "Classic angular 90s anime look.",
                    "Classic 1990s martial arts anime style, clean angular inks, bright saturated primaries, hard two-tone cel shading, glowing auras, film-cel colour feel, intense powerful mood"),
                S("Modern power-up", "Glossy, high-impact modern anime.",
                    "Modern high-impact anime, sharp lines, glossy gradient shading, intense glowing energy in gold and blue, lightning sparks, dramatic camera angles, explosive mood"),
                S("Manga ink", "Black and white screentone with spot colour.",
                    "Black and white manga ink art, screentone shading, bold speed lines, one spot colour of orange, crisp panels of motion, gritty impact, retro shonen mood"),
                S("Painted epic battle", "Painterly, cinematic clashes.",
                    "Painterly cinematic battle art, rich colour, glowing energy light sources, dust and debris, dramatic skies, visible brushwork, epic climactic mood"),
            ]),
        ["Attack on Titan"] = new(
            "grim dark-fantasy war anime: heavy detailed hatching, muted military browns and greys, enormous scale and dread",
            [
                S("Grim war anime", "Dark, detailed and dreadful.",
                    "Grim war anime style, heavy detailed line work with hatching, muted military browns, olive and grey, harsh overcast light, dramatic scale, smoke and blood-red accents, dread-filled mood"),
                S("Old-world engraving", "European 1800s engraving feel.",
                    "Nineteenth-century engraving style, fine black linework and crosshatching, sepia and stone palette, aged paper texture, old-world European architecture mood, ominous historical feel"),
                S("Cinematic dread", "Filmic, desaturated and huge.",
                    "Cinematic dark fantasy, desaturated teal and ash grade, volumetric dust and light shafts, extreme scale contrast, painterly realism, low hopeless mood"),
                S("Kinetic action manhwa", "Fast, sharp aerial action.",
                    "Kinetic action manhwa, sharp lines, motion blur and speed lines, cel shading with muted palette and bright steel highlights, aerial angles, intense desperate mood"),
            ]),
        ["Demon Slayer"] = new(
            "Taisho-era Japanese dark fantasy anime: ukiyo-e style flowing elemental effects, rich patterned fabrics, moonlit nights",
            [
                S("Ukiyo-e elemental anime", "Flowing water and flame effects.",
                    "Japanese dark fantasy anime style, clean lines, rich cel shading, flowing ukiyo-e inspired water and flame effects, bold patterned fabrics, deep indigo night with vivid accent colours, elegant fierce mood"),
                S("Woodblock print", "Traditional Japanese print look.",
                    "Traditional woodblock print style, flat colour areas, bold outlines, limited indigo, vermilion and cream palette, textured paper grain, stylised waves and clouds, timeless folklore mood"),
                S("Moonlit horror", "Dark, eerie demon nights.",
                    "Moonlit horror manhwa, deep blue-black palette with eerie crimson accents, heavy shadows, fine sharp inks, cold moon rim light, unsettling atmospheric haze, frightening mood"),
                S("Soft Taisho romance", "Warm, gentle period piece.",
                    "Soft period illustration, gentle line art, warm muted pastels, lantern light, delicate patterned kimono textures, painterly backgrounds, tender nostalgic mood"),
            ]),
        ["Jujutsu Kaisen"] = new(
            "modern urban dark-fantasy anime: gritty city nights, heavy black shadows, cursed purple-blue energy and sharp action",
            [
                S("Urban curse anime", "Dark, gritty modern action anime.",
                    "Modern urban dark-fantasy anime, sharp energetic lines, heavy black shadows, gritty city-night palette with violet and electric blue cursed-energy glows, dynamic angles, intense ominous mood"),
                S("Rough ink manga", "Scratchy, raw black and white.",
                    "Raw manga ink style, scratchy expressive lines, heavy spot blacks, screentone grit, splatter texture, one accent colour of purple, chaotic visceral mood"),
                S("Neon horror", "Neon-lit and unsettling.",
                    "Neon horror illustration, deep black backgrounds, saturated magenta and cyan light, glow and chromatic aberration, sharp cel shading, eerie unsettling mood"),
                S("Clean school action", "Bright daytime webtoon action.",
                    "Clean action webtoon, crisp lines, bright daytime palette with navy uniform tones, glossy cel shading, impact effects, polished digital finish, confident cool mood"),
            ]),
        ["My Hero Academia"] = new(
            "bright superhero-school anime: bold comic-influenced inks, vivid primary colours, explosive quirk effects and hopeful energy",
            [
                S("Hero school anime", "Bright, bold, hopeful anime.",
                    "Bright superhero-school anime, bold comic-influenced inks, vivid primary colours, cel shading with crisp highlights, explosive effects and speed lines, hopeful determined mood"),
                S("American comic crossover", "Western comic inks, halftone.",
                    "Western comic book style, heavy inks, halftone dot shading, bold primary palette, dramatic heroic poses, retro print texture, punchy action mood"),
                S("Villain noir", "Dark, edgy and dramatic.",
                    "Dark villain-noir anime, desaturated palette with toxic green and red accents, deep shadows, sharp inks, grimy textures, unsettling low angles, menacing mood"),
                S("Slice-of-life school", "Soft, warm everyday look.",
                    "Soft school slice-of-life anime, gentle lines, warm afternoon light, pastel classroom palette, simple cel shading, light bloom, cheerful everyday mood"),
            ]),
        ["Solo Leveling"] = new(
            "sleek dark hunter manhwa: high-contrast blacks, glowing blue and violet system light, sharp polished digital action",
            [
                S("Shadow hunter manhwa", "Sleek, dark, glowing blue power.",
                    "Sleek dark-fantasy hunter manhwa, sharp precise line art, high-contrast cel shading, deep blacks with glowing electric blue and violet light, cinematic angles, polished digital finish, cold powerful mood"),
                S("Dungeon painting", "Painterly, epic dungeon depths.",
                    "Painterly dark fantasy, cavernous depth, cold blues and purple with torch-orange accents, volumetric glow, detailed textures, visible brushwork, ominous epic mood"),
                S("Clean modern city", "Daylight Seoul webtoon look.",
                    "Clean modern city webtoon, crisp lines, bright daylight palette, soft cel shading, glossy highlights, realistic proportions, polished digital finish, grounded everyday mood"),
                S("Monochrome glow", "Black and white with blue glow.",
                    "Near-monochrome manhwa, black, white and grey inks with a single glowing cobalt blue accent, sharp contrast, light particles, dramatic silhouettes, stark intimidating mood"),
            ]),
        ["Avatar: The Last Airbender"] = new(
            "East-Asian-inspired animated fantasy: soft painted backgrounds, clean character lines, elemental colour coding of water, earth, fire and air",
            [
                S("Elemental animated fantasy", "Warm, painterly animated series.",
                    "Animated fantasy series style, clean expressive character lines, soft painted backgrounds, elemental colour accents of ocean blue, earth green, fire red and air orange, gentle cel shading, warm adventurous mood"),
                S("Ink scroll painting", "Traditional brush and scroll.",
                    "Traditional East Asian scroll painting style, flowing ink brush lines, soft washes, misty mountains mood, limited muted palette with vermilion accents, rice-paper texture, serene ancient mood"),
                S("Fiery dramatic", "Intense, red-lit conflict scenes.",
                    "Dramatic animated action, deep crimson, black and gold palette, flickering firelight, bold silhouettes, sharp cel shadows, intense conflicted mood"),
                S("Soft spirit world", "Dreamy, glowing and gentle.",
                    "Dreamy spirit-world illustration, soft pastel glows, teal, lavender and pale gold, luminous light particles, delicate lines, misty depth, mystical serene mood"),
            ]),
        ["Minecraft"] = new(
            "blocky voxel world: chunky cubes, pixel textures, bright natural greens, blues and earth browns, playful adventure",
            [
                S("Voxel adventure", "Blocky world, bright and fun.",
                    "Blocky voxel art, chunky cube shapes, crisp pixel textures, bright grass greens, sky blues and earth browns, soft daylight with simple shadows, clean 3D render look, playful adventurous mood"),
                S("Cinematic blocky", "Blocky but moody and filmic.",
                    "Cinematic voxel render, cubic forms, volumetric light shafts, warm sunset and cool shadow contrast, depth-of-field blur, rich pixel textures, epic adventurous mood"),
                S("Pixel-art comic", "Flat 2D pixel illustration.",
                    "2D pixel-art illustration, visible square pixels, limited bright palette, clean outlines, flat shading with simple highlights, retro game charm, cheerful mood"),
                S("Cave glow", "Dark caves lit by torches and ore.",
                    "Dark voxel cave scene look, deep shadows, warm torchlight and glowing blue and green ore accents, blocky geometry, soft ambient occlusion, tense exploring mood"),
            ]),
        ["Sherlock Holmes"] = new(
            "Victorian London mystery: fog, gaslight, sepia and soot, fine engraved detail and noir shadows",
            [
                S("Gaslight Victorian", "Foggy, sepia and atmospheric.",
                    "Victorian mystery illustration, fine ink detail, sepia and soot palette with warm gaslight amber, thick fog haze, deep shadows, painterly realism, brooding investigative mood"),
                S("Magazine engraving", "Like an 1890s magazine print.",
                    "1890s magazine engraving style, black and white fine linework and crosshatching, aged paper tone, classic composition, crisp detail, period detective mood"),
                S("Modern noir", "Sleek, cool and cinematic.",
                    "Modern cinematic noir, cool steel blue and charcoal grade, sharp window light, shallow depth of field, crisp digital painting, clever tense mood"),
                S("Mystery manhwa", "Clean webtoon mystery.",
                    "Mystery manhwa, sharp clean lines, muted autumn palette with deep shadows, dramatic close-up lighting, subtle screentone texture, polished digital finish, suspenseful mood"),
            ]),
        ["Greek mythology"] = new(
            "classical myth: marble whites, Aegean blues and gold, heroic proportions, divine light and ancient pottery motifs",
            [
                S("Classical painted myth", "Grand, divine and heroic.",
                    "Classical mythology painting, marble whites, Aegean blues and gold leaf accents, heroic idealised proportions, divine god-rays, soft oil glazing, awe-inspiring mood"),
                S("Black-figure pottery", "Ancient vase graphics.",
                    "Black-figure pottery style, terracotta orange and black, flat silhouettes with incised details, decorative borders, crisp graphic shapes, ancient storytelling mood"),
                S("Modern gods webtoon", "Glossy, glamorous modern take.",
                    "Glamorous modern webtoon, sleek line art, glossy gradients, night-sky purples, pinks and gold, glowing divine particles, fashionable figures, dramatic romantic mood"),
                S("Dark underworld", "Shadowy, eerie and solemn.",
                    "Dark underworld illustration, deep black and violet palette with ghostly teal and ember accents, heavy shadows, smoky haze, fine inks, solemn eerie mood"),
            ]),
    };
}
