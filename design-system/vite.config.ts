import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'

// The showcase app. The design system itself is src/ (theme + components);
// the launcher consumes it the same way the showcase does: import the CSS once,
// then the components.
export default defineConfig({
  root: 'showcase',
  plugins: [vue(), tailwindcss()],
  resolve: {
    alias: { '@any360/ui': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  build: { outDir: '../dist-showcase', emptyOutDir: true },
  server: { port: 5180, strictPort: true },
})
