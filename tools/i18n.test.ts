import { describe, expect, it } from 'vitest'
import { LOCALES, messageKeys, type Messages } from '@any360/ui'

/**
 * Every message catalog of the launcher's client (design system, core, modules: `src/locales/<language>.json`) in
 * every language the launcher offers: the same keys as English, the same {placeholders}, and plural messages with an
 * `other` form. The .NET catalogs are checked by LocalizationTests.
 */
const files = import.meta.glob<Messages>(
  ['../design-system/src/locales/*.json', '../app/Any360Launcher.Client/src/locales/*.json', '../app/plugins/*/client/src/locales/*.json'],
  { eager: true, import: 'default' },
)

const folders = new Map<string, Map<string, Messages>>()
for (const [path, messages] of Object.entries(files)) {
  const folder = path.slice(0, path.lastIndexOf('/'))
  const language = path.slice(path.lastIndexOf('/') + 1, -'.json'.length)
  if (!folders.has(folder)) folders.set(folder, new Map())
  folders.get(folder)!.set(language, messages)
}

function at(messages: Messages, key: string): unknown {
  return key.split('.').reduce<unknown>((node, part) => (node as Record<string, unknown> | undefined)?.[part], messages)
}

const placeholders = (text: unknown) =>
  (typeof text === 'string' ? [text] : Object.values(text as Record<string, string>)).flatMap(t => t.match(/\{\w+\}/g) ?? []).filter((v, i, all) => all.indexOf(v) === i).sort()

describe('message catalogs', () => {
  it('are found', () => {
    expect(folders.size).toBeGreaterThan(5)
  })

  for (const [folder, languages] of folders) {
    it(`${folder.replace('../', '')}: every language has English's messages`, () => {
      const english = languages.get('en')
      expect(english, 'en.json').toBeDefined()
      for (const { code } of LOCALES) {
        const catalog = languages.get(code)
        expect(catalog, `${code}.json`).toBeDefined()
        for (const key of messageKeys(english!)) {
          const source = at(english!, key)
          const translated = at(catalog!, key)
          expect(translated, `${code}: ${key}`).toBeDefined()
          expect(placeholders(translated), `${code}: ${key}`).toEqual(placeholders(source))
          if (typeof source !== 'string') {
            expect(typeof (translated as { other?: unknown }).other, `${code}: ${key} plural`).toBe('string')
          }
        }
      }
    })
  }
})
