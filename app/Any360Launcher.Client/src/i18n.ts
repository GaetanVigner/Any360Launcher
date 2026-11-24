import { catalogsFrom, registerMessages, t, type Messages } from '@any360/ui'

// The core client's messages (namespace `launcher`), every language file of ./locales.
registerMessages('launcher', catalogsFrom(import.meta.glob<Messages>('./locales/*.json', { eager: true, import: 'default' })))

export { t }
