// Page help shown in the Help pull-out. Each section points at a [data-help] (or [data-tour]) element on the page,
// which is numbered and highlighted while the pull-out is open.

export type HelpSection = { target?: string; title: string; body: string }
export type PageHelp = { title: string; intro: string; sections: HelpSection[]; tips?: string[] }

export const pageHelp: Record<string, PageHelp> = {
  home: {
    title: 'Stories',
    intro: 'Your stories. Each one is a series you make step by step, from idea to a finished YouTube video.',
    sections: [
      { target: 'new-story', title: 'New story', body: 'Type a working title and click New story. You can rename it later on its Story tab.' },
      { target: 'story-list', title: 'Your stories', body: 'Each card shows the genre, progress and what the story has cost. Start season 2 continues a story with the same cast; Duplicate copies its settings and characters to try a variation; Delete moves it to the trash folder on this computer.' },
    ],
    tips: ['Only you can see your stories.', 'Start with a short test: a 10-minute story and a test episode cost cents.'],
  },
  'project:story': {
    title: '1. Story',
    intro: 'Everything else is built from this page: the art style, the characters, the plan and the narration. It saves as you type.',
    sections: [
      { target: 'story-title', title: 'Title', body: 'The working title. It shows in your list and is used when drafting the YouTube title.' },
      { target: 'story-genre', title: 'Genre and theme', body: 'Pick any genres and themes; the first genre leads. Picking a fan fiction world fills in fitting genres, themes, a narration style and 4 art styles for it. Add your own words in the box underneath.' },
      { target: 'story-content', title: 'Content settings', body: 'YouTube-safe is on by default and keeps stories advertiser-friendly. Mature options (romance, revealing outfits, graphic violence, strong language) apply only when YouTube-safe is off. Picture models may still refuse some content.' },
      { target: 'story-premise', title: 'Premise', body: 'One paragraph: who the hero is, where it happens, what goes wrong and what is at stake. This is the most important box on the page.' },
      { target: 'story-narration', title: 'Narration style', body: 'How the narrator tells the story, from Hype recap to Documentary. The example line under it shows the tone.' },
      { target: 'story-length', title: 'Length and words per panel', body: 'Spoken minutes for the whole story (up to 600) and narration words per picture. 20 to 25 words per panel suits recap videos.' },
      { target: 'story-summary', title: 'This episode', body: 'What the length works out to: words, panels, seconds per panel and a rough picture cost.' },
    ],
    tips: ['Names that copy famous characters can make the picture model refuse portraits. The app keeps names out of picture requests, but original names are safest.'],
  },
  'project:style': {
    title: '2. Art style',
    intro: 'Choose the look of every picture. Samples all draw the same scene, so they differ only in style.',
    sections: [
      { target: 'style-world', title: 'Fan fiction styles', body: 'For a fan fiction world: 4 ready-made styles that suit it, free. The first is closest to the source look and is picked by default.' },
      { target: 'style-suggest', title: 'Suggest and draw', body: 'Suggest 4 styles asks Opus for looks that fit your premise. Draw samples to see them (about a cent each).' },
      { target: 'style-cards', title: 'Style cards', body: 'Each card has a sample, a short pitch and the style description sent to the picture model. Edit the description and redraw, then click Choose this style.' },
      { target: 'style-own', title: 'Presets and your own', body: 'Add a common look (webtoon, manga, anime, 3D and more) or describe your own style in words.' },
    ],
    tips: ['Changing the style after portraits are drawn means redrawing them so they match.'],
  },
  'project:characters': {
    title: '3. Characters',
    intro: 'Up to 6 main characters. Approved portraits are the reference for every panel, so faces stay the same.',
    sections: [
      { target: 'chars-toolbar', title: 'Add characters', body: 'Suggest a cast from your story, or add characters one by one. The count shows how many portraits are accepted.' },
      { target: 'chars-cards', title: 'Character cards', body: 'Describe each character (age, looks, traits, outfit), draw the portrait and accept it when it looks right. Add outfits for different scenes, character sheets, and later looks for changes over the story.' },
      { target: 'chars-turnaround', title: 'Turnaround', body: 'After you accept a full-body portrait, draw three-quarter, side and back views. Check each against the key details (which side an earring or scar is on) and redraw a wrong view on its own, with a note on what to fix. Colour swatches are read from the portrait. The turnaround goes with the character to every panel.' },
      { target: 'chars-voices', title: 'Character voices', body: 'Optional: main characters say short quoted lines in their own voices while the narrator reads the rest. Each voiced line is an extra recording.' },
      { target: 'chars-pronunciation', title: 'Pronunciation', body: 'Tell the narrator how to say names and made-up words. Only the voice hears the respelling; captions keep the real spelling.' },
    ],
    tips: ['Describe looks in words rather than naming a famous person or character.'],
  },
  'project:voice': {
    title: '4. Voice',
    intro: 'Choose the narrator. The same voice list is on the Voices page in the top bar.',
    sections: [
      { target: 'voices-list', title: 'Voices', body: 'Every voice for the current voice model. Play a sample; it is recorded once and then replays free.' },
      { target: 'voices-tools', title: 'Search and samples', body: 'Filter voices by name or style, record several samples in a row, and add a custom voice by id or link.' },
    ],
    tips: ['The free voice model allows about 50 recordings a day.'],
  },
  'project:plan': {
    title: '5. Plan',
    intro: 'Opus plans the whole story as parts. Shape it here, then make the parts.',
    sections: [
      { target: 'plan-arc', title: 'Story arc', body: 'Draft an outline with Opus, or a new draft from scratch. History lets you undo any change.' },
      { target: 'plan-logline', title: 'Logline, ending and pacing', body: 'The one-line pitch, how it ends and where the big beats land. Edit them freely; the writer follows them.' },
      { target: 'plan-timeline', title: 'Timeline', body: 'The parts to scale with key moments (hook, twist, fight, climax), character look changes and quiet stretches with nothing happening.' },
      { target: 'plan-outline', title: 'Outline', body: 'Each part: title, panels, pace, summary and beats. Add detail, revise a part with a note, lock parts you like, and make each part from here.' },
      { target: 'plan-editor', title: 'Ask the editor', body: 'Opus reads the plan and gives notes. Apply, combine or dismiss each one.' },
      { target: 'plan-makeall', title: 'Make all parts', body: 'Makes every unfinished part in a row. It pauses at the free voice limit and carries on by itself.' },
    ],
    tips: ['Lock parts before revising so they are not changed.', 'The story bible under the outline keeps facts consistent across parts.'],
  },
  'project:episode': {
    title: '6. Episode',
    intro: 'Make a test episode first, then check and fix it before making full parts.',
    sections: [
      { target: 'ep-ready', title: 'Ready to make an episode?', body: 'What is still missing (premise, style, portraits, voice) before an episode can be made.' },
      { target: 'ep-make', title: 'Make it', body: 'Test (6 panels, a few cents) or full episode, as video or voice only. Burn captions in if you want them on screen.' },
      { target: 'ep-show', title: 'Show', body: 'Switch between the test, the full episode and each part you have made.' },
      { target: 'ep-view', title: 'The episode', body: 'The video or MP3, captions, the beat check and character check, Read as a webtoon, and every panel. Fix one panel (narration, picture, redraw, re-record), then rebuild.' },
    ],
    tips: ['Rebuilding only remakes what you changed.'],
  },
  'project:final': {
    title: '7. Final video',
    intro: 'Turn the finished parts into one upload with everything YouTube needs.',
    sections: [
      { target: 'final-join', title: '1. Join the parts', body: 'Joins every finished part into one video or MP3 with chapters and captions.' },
      { target: 'final-kit', title: '2. Title, description and tags', body: 'Opus drafts them from your story; edit before uploading. The chapters go in the description.' },
      { target: 'final-thumb', title: '3. Thumbnail', body: 'Describe the thumbnail and optional title text, then draw it.' },
      { target: 'final-next', title: "4. What's next", body: 'Start season 2 with the same cast, looks and story facts.' },
    ],
  },
  spending: {
    title: 'Spending',
    intro: 'What you have spent and the limits that keep it in check. Only your own stories are counted.',
    sections: [
      { target: 'spend-stats', title: 'Totals', body: 'Today, the last 7 days and all your stories.' },
      { target: 'spend-limits', title: 'Limits', body: 'A daily cap stops paid calls for the rest of the day; ask-first makes the app confirm anything estimated above that amount. Free models are never blocked.' },
      { target: 'spend-chart', title: 'Last 14 days', body: 'Spend per day.' },
      { target: 'spend-breakdown', title: 'Breakdowns', body: 'Where the money went: writing, pictures, voice and checks, and which models.' },
      { target: 'spend-stories', title: 'By story', body: 'Each story’s total and today’s spend, and a budget that stops paid calls for that story once reached.' },
    ],
  },
  voices: {
    title: 'Voices',
    intro: 'Choose the narrator voice used for every story.',
    sections: [
      { target: 'voices-list', title: 'Voices', body: 'Play a sample, then choose a voice. Samples are recorded once and replay free.' },
      { target: 'voices-tools', title: 'Search and samples', body: 'Filter voices, record samples in a row, or add a custom voice.' },
    ],
  },
  account: {
    title: 'Account',
    intro: 'Your password, the guided tours and, for admins, everyone’s accounts.',
    sections: [],
  },
}
