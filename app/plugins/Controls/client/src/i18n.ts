import { catalogsFrom, registerMessages, t, type Messages } from '@any360/ui'

// The module's messages (namespace `controls`), every language file of ./locales. The module's own files call it `tr`:
// they already use `t` for tabs and entries.
registerMessages('controls', catalogsFrom(import.meta.glob<Messages>('./locales/*.json', { eager: true, import: 'default' })))

export { t, t as tr }
