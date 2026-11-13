import type { Achievement, Game, KeyBinding, Release, SaveProvider } from '@any360/ui'

/** Sample data for the showcase only. No real artwork: covers are generated. */
export const games: Game[] = [
  { id: 'crackdown', title: 'Crackdown', state: 'installed', playtimeMinutes: 1460, lastPlayed: 'hier', achievements: { unlocked: 31, total: 50 }, repo: 'GaetanVigner/CrackdownRewrite', version: '0.4.2', favorite: true },
  { id: 'simpsons', title: 'The Simpsons Game', state: 'update-available', playtimeMinutes: 312, lastPlayed: 'il y a 3 jours', achievements: { unlocked: 9, total: 47 }, version: '0.0.6.5', favorite: true },
  { id: 'tdu', title: 'Test Drive Unlimited', state: 'running', playtimeMinutes: 95, lastPlayed: 'en cours', achievements: { unlocked: 4, total: 40 }, version: '0.2.0' },
  { id: 'codbo', title: 'Call of Duty: Black Ops', state: 'installed', playtimeMinutes: 48, lastPlayed: 'la semaine dernière', achievements: { unlocked: 2, total: 50 }, version: '0.1.1' },
  { id: 'neon-drift', title: 'Neon Drift', state: 'installed', playtimeMinutes: 0, achievements: { unlocked: 0, total: 30 } },
  { id: 'starfall', title: 'Starfall Tactics', state: 'not-installed', playtimeMinutes: 0, achievements: { unlocked: 0, total: 25 } },
  { id: 'iron-valley', title: 'Iron Valley', state: 'installed', playtimeMinutes: 720, lastPlayed: 'le mois dernier', achievements: { unlocked: 18, total: 22 } },
  { id: 'lumen', title: 'Lumen Quest', state: 'not-installed', playtimeMinutes: 0, achievements: { unlocked: 0, total: 40 } },
  { id: 'harbor', title: 'Harbor Heist', state: 'installed', playtimeMinutes: 33, lastPlayed: 'il y a 2 mois', achievements: { unlocked: 1, total: 35 } },
  { id: 'skyline', title: 'Skyline Racer', state: 'installed', playtimeMinutes: 260, lastPlayed: 'il y a 5 jours', achievements: { unlocked: 12, total: 30 } },
]

export const achievements: Achievement[] = [
  { id: 'a1', name: 'Premier saut', description: 'Atteindre le toit d’un immeuble.', unlockedAt: '12 nov. 2026' },
  { id: 'a2', name: 'Agilité 5', description: 'Atteindre le niveau d’agilité maximal.', unlockedAt: '10 nov. 2026' },
  { id: 'a3', name: 'Collectionneur', description: 'Ramasser 500 orbes.', progress: 0.64 },
  { id: 'a4', name: 'Pilote', description: 'Remporter toutes les courses sur route.', progress: 0.2 },
  { id: 'a5', name: 'Fin de partie', description: 'Terminer l’histoire.', hidden: true },
]

export const releases: Release[] = [
  { version: 'v0.4.2', date: '11 nov. 2026', title: 'Rendu natif des ombres', notes: ['Ombres portées 40 % plus rapides', 'Corrige un plantage au chargement de la carte'], url: '#', current: true },
  { version: 'v0.4.1', date: '2 nov. 2026', title: 'Manette et Steam Deck', notes: ['Stick droit reconnu au-delà de 60 FPS', 'Profil Steam Deck par défaut'], url: '#' },
  { version: 'v0.4.0', date: '20 oct. 2026', title: 'Sauvegardes', notes: ['Instantané avant chaque lancement'], url: '#' },
]

export const bindings: KeyBinding[] = [
  { action: 'Sauter', gamepad: 'A', keyboard: ['Espace'] },
  { action: 'Tirer', gamepad: 'RT', keyboard: ['Clic G'] },
  { action: 'Viser', gamepad: 'LT', keyboard: ['Clic D'] },
  { action: 'Interagir', gamepad: 'X', keyboard: ['E'] },
  { action: 'Carte', gamepad: 'Back', keyboard: ['M'] },
  { action: 'Pause', gamepad: 'Start', keyboard: ['Échap'] },
]

export const providers: SaveProvider[] = [
  { id: 'local', name: 'Local', description: 'Sur ce disque, un dossier par jeu. Par défaut.', available: true },
  { id: 'steam', name: 'Steam Cloud', description: 'Une sauvegarde unique du launcher, qui contient celles de tous vos jeux.', available: true, lastSync: 'il y a 2 min' },
  { id: 'play-games', name: 'Google Play Jeux', description: 'Sur Android, via les sauvegardes Play Jeux.', available: false },
  { id: 'game-center', name: 'Game Center', description: 'Sur iPhone, iPad et Mac, via iCloud.', available: false },
]
