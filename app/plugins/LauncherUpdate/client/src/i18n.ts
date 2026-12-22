import { catalogsFrom, registerMessages, t, type Messages } from '@any360/ui'

// The module's messages (namespace `launcherupdate`), every language file of ./locales.
registerMessages('launcherupdate', catalogsFrom(import.meta.glob<Messages>('./locales/*.json', { eager: true, import: 'default' })))

export { t }
