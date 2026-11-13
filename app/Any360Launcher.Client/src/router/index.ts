import { createRouter, createWebHashHistory } from 'vue-router'
import { resolveComponent } from '@GaetanVigner/client'
import HomeView from '../views/HomeView.vue'
import GamePage from '../views/GamePage.vue'

// Hash history: the app is served as static files (Kestrel or netvue://)
// with no SPA fallback, so only "#/…" URLs always resolve to index.html.
//
// "/" is an extension point: the core's home lists the games (or opens the
// only one); a module may replace it (Library: the grid). Resolved lazily,
// after modules have registered.
const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'home', component: () => Promise.resolve(resolveComponent('LauncherHome', HomeView)) },
    { path: '/game/:id', name: 'game', component: GamePage, props: true },
  ],
})

export default router
