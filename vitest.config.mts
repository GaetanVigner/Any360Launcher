import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'

const path = (p: string) => fileURLToPath(new URL(p, import.meta.url))

// One test run for the whole workspace: design system, the launcher's core
// client and every module's client. `npm test` at the repository root.
export default defineConfig({
  plugins: [vue()],
  resolve: {
    alias: {
      // What module bundles import as externals, resolved to source here.
      '@any360/launcher': path('./app/Any360Launcher.Client/src/launcher.ts'),
    },
    dedupe: ['vue'],
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['tools/vitest.setup.ts'],
    include: ['tools/**/*.test.ts', 'design-system/src/**/*.test.ts', 'app/Any360Launcher.Client/**/*.test.ts', 'app/plugins/*/client/src/**/*.test.ts'],
    restoreMocks: true,
  },
})
