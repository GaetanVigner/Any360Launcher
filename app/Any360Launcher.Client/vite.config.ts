import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { netVue } from '@GaetanVigner/client/vite-plugin'
import { any360Shims } from './vite.shims'

const src = (path: string) => fileURLToPath(new URL(path, import.meta.url))

export default defineConfig({
  plugins: [
    vue(),
    tailwindcss(),
    // Module bundles import these two packages; the import map sends them to
    // shims re-exporting the app's own instances (see vite.shims.ts).
    netVue({
      extraImports: {
        '@any360/ui': '/shims/any360-ui.js',
        '@any360/launcher': '/shims/any360-launcher.js',
      },
    }),
    any360Shims({
      'any360-ui.js': { global: 'Any360UI', entry: src('../../design-system/src/index.ts') },
      'any360-launcher.js': { global: 'Any360Launcher', entry: src('./src/launcher.ts') },
    }),
  ],
  resolve: {
    alias: {
      '@': src('./src'),
      '@any360/launcher': src('./src/launcher.ts'),
    },
    // @any360/ui is consumed as source from the workspace: one Vue for both.
    dedupe: ['vue'],
  },
  server: {
    // Lets the Tauri shell relay this dev server (NETVUE_DEV_SERVER) while
    // the hot-reload socket still connects here directly. Harmless otherwise.
    hmr: { protocol: 'ws', host: 'localhost', port: 5173, clientPort: 5173 },
  },
  build: {
    // Build straight into the .NET host's static file root
    outDir: src('../Any360Launcher.App/wwwroot'),
    emptyOutDir: true,
  },
})
