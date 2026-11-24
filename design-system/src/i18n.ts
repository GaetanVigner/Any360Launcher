import { ref } from 'vue'

/**
 * The launcher's languages: one small engine shared by the core and every module (they all get the same @any360/ui),
 * so there is one current language for the whole page.
 *
 * Each part of the launcher registers its own messages under a namespace (`registerMessages('screenshots', {...})`)
 * and reads them with `t('screenshots.title')`. A message is a string with `{name}` placeholders, or plural forms
 * (`{ one: '{count} capture', other: '{count} captures' }`, chosen by Intl.PluralRules for `count`). A message missing
 * in the current language falls back to English, then to the key itself. Dates, relative times and numbers follow the
 * same language through Intl.
 *
 * The language is decided by the launcher's core (its "language" option, else the system's), not here: the client
 * sets `locale` from what the core says, so the server's messages and the page always agree.
 */

export const LOCALES = [
  { code: 'en', name: 'English' },
  { code: 'fr', name: 'Français' },
  { code: 'es', name: 'Español' },
  { code: 'de', name: 'Deutsch' },
  { code: 'pt', name: 'Português' },
  { code: 'zh-CN', name: '简体中文' },
  { code: 'zh-TW', name: '繁體中文' },
  { code: 'ja', name: '日本語' },
  { code: 'ko', name: '한국어' },
  { code: 'ru', name: 'Русский' },
] as const

export type Locale = (typeof LOCALES)[number]['code']
export const DEFAULT_LOCALE: Locale = 'en'

export type PluralMessage = Partial<Record<Intl.LDMLPluralRule, string>> & { other: string }
export type Message = string | PluralMessage
export interface Messages {
  [key: string]: Message | Messages
}
export type Catalogs = Partial<Record<Locale, Messages>>

/** The current language; templates using `t` render again when it changes. */
export const locale = ref<Locale>(DEFAULT_LOCALE)

const catalogs = new Map<string, Catalogs>()
/** Bumped on every registration, so a template reading `t` after a module's late registration renders again. */
const revision = ref(0)

/**
 * The supported language for a list of language tags (navigator.languages, a .NET culture name), in order: Chinese by
 * script or region (Traditional for Taiwan, Hong Kong and Macau), Portuguese of any region, then the base language;
 * English when none matches.
 */
export function matchLocale(tags: readonly (string | null | undefined)[]): Locale {
  for (const raw of tags) {
    if (!raw) continue
    const tag = raw.replace('_', '-').toLowerCase()
    if (tag.startsWith('zh')) {
      return /hant|-tw|-hk|-mo/.test(tag) ? 'zh-TW' : 'zh-CN'
    }
    const base = tag.split('-')[0]
    const found = LOCALES.find(l => l.code === base)
    if (found) return found.code
  }
  return DEFAULT_LOCALE
}

/** Adds (or replaces) a namespace's messages in every language it gives. */
export function registerMessages(namespace: string, messages: Catalogs) {
  catalogs.set(namespace, { ...catalogs.get(namespace), ...messages })
  revision.value++
}

/**
 * The catalogs of an `import.meta.glob('./locales/*.json', { eager: true, import: 'default' })`, by file name: each
 * part of the launcher registers every language file it has with `registerMessages(ns, catalogsFrom(glob))`.
 */
export function catalogsFrom(files: Record<string, Messages>): Catalogs {
  const out: Catalogs = {}
  for (const [path, messages] of Object.entries(files)) {
    const code = path.slice(path.lastIndexOf('/') + 1, -'.json'.length) as Locale
    if (LOCALES.some(l => l.code === code)) out[code] = messages
  }
  return out
}

/** The languages a namespace was given, for tests (every key of English in each of them). */
export function registeredMessages(namespace: string): Catalogs | undefined {
  return catalogs.get(namespace)
}

function isMessage(node: unknown): node is Message {
  return typeof node === 'string' || (!!node && typeof node === 'object' && typeof (node as PluralMessage).other === 'string')
}

function lookup(messages: Messages | undefined, path: string[]): Message | undefined {
  let node: unknown = messages
  for (const part of path) {
    if (!node || typeof node !== 'object' || isMessage(node)) return undefined
    node = (node as Messages)[part]
  }
  return isMessage(node) ? node : undefined
}

function find(key: string, language: Locale): Message | undefined {
  const [namespace, ...path] = key.split('.')
  const catalog = catalogs.get(namespace ?? '')
  return lookup(catalog?.[language], path) ?? lookup(catalog?.[DEFAULT_LOCALE], path)
}

/** The message `key` (`namespace.path.to.message`) in the current language, its `{placeholders}` filled. */
export function t(key: string, params: Record<string, string | number> = {}): string {
  void revision.value
  const language = locale.value
  const message = find(key, language)
  if (message === undefined) return key
  let text: string
  if (typeof message === 'string') {
    text = message
  } else {
    const count = Number(params.count ?? 0)
    const rule = new Intl.PluralRules(language).select(count)
    text = message[rule] ?? message.other
  }
  return text.replace(/\{(\w+)\}/g, (whole, name: string) =>
    name in params ? (typeof params[name] === 'number' ? formatNumber(params[name] as number) : String(params[name])) : whole)
}

/** A number in the current language (1 234,5 / 1,234.5). */
export function formatNumber(value: number, options?: Intl.NumberFormatOptions): string {
  return new Intl.NumberFormat(locale.value, options).format(value)
}

/** A date (and time with `time`) in the current language. */
export function formatDate(iso: string | Date, time = false): string {
  const date = typeof iso === 'string' ? new Date(iso) : iso
  return new Intl.DateTimeFormat(locale.value, time ? { dateStyle: 'medium', timeStyle: 'short' } : { dateStyle: 'medium' }).format(date)
}

/** "3 days ago", "yesterday"... from an ISO date, in the current language; undefined without one. */
export function relativeDate(iso?: string | null, now = Date.now()): string | undefined {
  if (!iso) return undefined
  const seconds = (Date.parse(iso) - now) / 1000
  const format = new Intl.RelativeTimeFormat(locale.value, { numeric: 'auto' })
  for (const [unit, size] of [['year', 31536000], ['month', 2592000], ['week', 604800], ['day', 86400], ['hour', 3600], ['minute', 60]] as const) {
    if (Math.abs(seconds) >= size) {
      return format.format(Math.round(seconds / size), unit)
    }
  }
  return t('ui.time.justNow')
}

/** Every key path of a catalog (`a.b.c`), for completeness tests. */
export function messageKeys(messages: Messages, prefix = ''): string[] {
  return Object.entries(messages).flatMap(([key, value]) => {
    const path = prefix ? `${prefix}.${key}` : key
    return isMessage(value) ? [path] : messageKeys(value as Messages, path)
  })
}

// The design system's own messages (namespace `ui`).
registerMessages('ui', catalogsFrom(import.meta.glob<Messages>('./locales/*.json', { eager: true, import: 'default' })))
