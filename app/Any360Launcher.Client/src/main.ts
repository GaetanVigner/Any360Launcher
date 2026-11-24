import { createNetVueClient } from '@GaetanVigner/client'
import * as Any360UI from '@any360/ui'
import * as Any360Launcher from './launcher'
import { applyLanguage } from './launcher'
import './main.css'

import App from './App.vue'
import router from './router'

// createNetVueClient shows the startup screen while the .NET side composes its
// modules, loads each module's bundle (which registers its screens into the
// core's extension points), then mounts the app.
//
// extraGlobals: the instances module bundles share through the import map
// (see vite.shims.ts) — one design system, one launcher state.
createNetVueClient({
  router,
  rootComponent: App,
  extraGlobals: { Any360UI, Any360Launcher },
  // The page opens in the launcher's language (the core decides it), English if the core cannot say.
  mount: (app) => {
    void applyLanguage().finally(() => {
      app.use(router)
      app.mount('#app')
    })
  },
})
