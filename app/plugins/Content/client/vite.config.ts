import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { netVuePlugin } from '@GaetanVigner/plugin-sdk/vite-plugin'

// A module bundle: vue, vue-router, the design system and the launcher API are
// the host's (import map shims), never bundled here.
export default defineConfig({
  plugins: [vue(), netVuePlugin({ extraExternal: ['@any360/ui', '@any360/launcher'] })],
})
