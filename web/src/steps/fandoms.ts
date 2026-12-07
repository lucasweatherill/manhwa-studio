// Sensible starting choices for each fan fiction world, applied when it is picked. Everything stays editable.
// Theme names must match the theme chips in GenrePicker; genres must match its genre chips.

export type FandomDefaults = { narration: string; genres: string[]; themes: string[] }

export const fandomDefaults: Record<string, FandomDefaults> = {
  'Harry Potter': { narration: 'Epic storyteller', genres: ['Fantasy adventure', 'School life'], themes: ['Academy', 'Found family', 'Hidden identity'] },
  'Star Wars': { narration: 'Epic storyteller', genres: ['Space opera'], themes: ['Underdog', 'Redemption', 'Found family'] },
  Marvel: { narration: 'Hype recap', genres: ['Superpowers / heroes', 'Action'], themes: ['Hidden identity', 'Found family', 'Rivalry'] },
  DC: { narration: 'Dark and dramatic', genres: ['Superpowers / heroes', 'Action'], themes: ['Hidden identity', 'Redemption', 'Rivalry'] },
  'Lord of the Rings': { narration: 'Epic storyteller', genres: ['Fantasy adventure'], themes: ['Underdog', 'Found family', 'Survival'] },
  'Game of Thrones': { narration: 'Dark and dramatic', genres: ['Dark fantasy', 'Military / war'], themes: ['Court intrigue', 'Betrayal', 'Revenge'] },
  'The Witcher': { narration: 'Dark and dramatic', genres: ['Dark fantasy', 'Supernatural'], themes: ['Sword master', 'Found family', 'Redemption'] },
  'Percy Jackson': { narration: 'Light and funny', genres: ['Mythology / gods and demons', 'Fantasy adventure'], themes: ['Academy', 'Hidden identity', 'Found family'] },
  'Hunger Games': { narration: 'Dark and dramatic', genres: ['Death game', 'Post-apocalyptic'], themes: ['Survival', 'Underdog', 'Betrayal'] },
  Twilight: { narration: 'Romantic and emotional', genres: ['Romance', 'Supernatural'], themes: ['Love triangle', 'Hidden identity', 'Enemies to lovers'] },
  'Star Trek': { narration: 'Explainer', genres: ['Space opera', 'Sci-fi action'], themes: ['Found family', 'Rivalry', 'Survival'] },
  'Doctor Who': { narration: 'Light and funny', genres: ['Sci-fi action', 'Mystery / detective'], themes: ['Time loop', 'Found family', 'Hidden identity'] },
  Pokemon: { narration: 'Hype recap', genres: ['Fantasy adventure', 'Comedy'], themes: ['Monster taming', 'Rivalry', 'Underdog'] },
  Naruto: { narration: 'Hype recap', genres: ['Action', 'Murim / martial arts'], themes: ['Underdog', 'Weakest to strongest', 'Rivalry'] },
  'One Piece': { narration: 'Hype recap', genres: ['Fantasy adventure', 'Comedy'], themes: ['Found family', 'Underdog', 'Rivalry'] },
  'Dragon Ball': { narration: 'Hype recap', genres: ['Action', 'Murim / martial arts'], themes: ['Weakest to strongest', 'Rivalry', 'Overpowered protagonist'] },
  'Attack on Titan': { narration: 'Dark and dramatic', genres: ['Dark fantasy', 'Military / war'], themes: ['Survival', 'Betrayal', 'End of the world countdown'] },
  'Demon Slayer': { narration: 'Epic storyteller', genres: ['Dark fantasy', 'Supernatural'], themes: ['Sword master', 'Revenge', 'Found family'] },
  'Jujutsu Kaisen': { narration: 'Hype recap', genres: ['Supernatural', 'Action'], themes: ['Academy', 'Rivalry', 'Weakest to strongest'] },
  'My Hero Academia': { narration: 'Hype recap', genres: ['Superpowers / heroes', 'School life'], themes: ['Academy', 'Underdog', 'Rivalry'] },
  'Solo Leveling': { narration: 'Hype recap', genres: ['Hunter / dungeon gates'], themes: ['System / status window', 'Weakest to strongest', 'Necromancer'] },
  'Avatar: The Last Airbender': { narration: 'Epic storyteller', genres: ['Fantasy adventure', 'Murim / martial arts'], themes: ['Found family', 'Redemption', 'Hidden identity'] },
  Minecraft: { narration: 'Light and funny', genres: ['Game world / VRMMO', 'Fantasy adventure'], themes: ['Survival', 'Underdog', 'Found family'] },
  'Sherlock Holmes': { narration: 'Mystery and suspense', genres: ['Mystery / detective', 'Crime / gangster'], themes: ['Rivalry', 'Hidden identity', 'Heist'] },
  'Greek mythology': { narration: 'Epic storyteller', genres: ['Mythology / gods and demons'], themes: ['Betrayal', 'Revenge', 'Redemption'] },
}
