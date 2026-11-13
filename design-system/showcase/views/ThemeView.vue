<script setup lang="ts">
import { Play } from 'lucide-vue-next'

/**
 * The theme on daisyUI's own primitives: what every screen is built from.
 * If something here looks wrong, the fix goes in styles/any360.css, not in a
 * component.
 */
const colors = ['base-100', 'base-200', 'base-300', 'base-content', 'primary', 'secondary', 'accent', 'neutral', 'info', 'success', 'warning', 'error'] as const
const swatch: Record<(typeof colors)[number], string> = {
  'base-100': 'bg-base-100', 'base-200': 'bg-base-200', 'base-300': 'bg-base-300', 'base-content': 'bg-base-content',
  primary: 'bg-primary', secondary: 'bg-secondary', accent: 'bg-accent', neutral: 'bg-neutral',
  info: 'bg-info', success: 'bg-success', warning: 'bg-warning', error: 'bg-error',
}
</script>

<template>
  <main class="h-full overflow-y-auto p-8">
    <div class="flex max-w-4xl flex-col gap-8">
      <section class="flex flex-col gap-3">
        <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Couleurs (thème any360)</h2>
        <div class="grid grid-cols-6 gap-3">
          <div v-for="c in colors" :key="c" class="flex flex-col gap-1">
            <div class="h-12 rounded-box border border-base-content/10" :class="swatch[c]" />
            <span class="text-xs text-base-content/70">{{ c }}</span>
          </div>
        </div>
      </section>

      <section class="flex flex-col gap-3">
        <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Boutons</h2>
        <div class="flex flex-wrap items-center gap-2">
          <button class="btn btn-primary gap-2"><Play class="size-4" /> Jouer</button>
          <button class="btn btn-accent">Accent</button>
          <button class="btn btn-secondary">Secondaire</button>
          <button class="btn">Neutre</button>
          <button class="btn btn-ghost">Fantôme</button>
          <button class="btn btn-outline btn-primary">Contour</button>
          <button class="btn btn-link">Lien</button>
          <button class="btn" disabled>Désactivé</button>
          <button class="btn btn-primary"><span class="loading loading-spinner loading-sm" /> Chargement</button>
        </div>
      </section>

      <section class="flex flex-col gap-3">
        <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Badges et statuts</h2>
        <div class="flex flex-wrap gap-2">
          <span class="badge badge-primary">Mise à jour</span>
          <span class="badge badge-success">En cours</span>
          <span class="badge badge-neutral">Non installé</span>
          <span class="badge badge-success badge-soft">Synchronisé</span>
          <span class="badge badge-warning badge-soft">Conflit</span>
          <span class="badge badge-error badge-soft">Échec</span>
        </div>
      </section>

      <section class="flex flex-col gap-3">
        <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Formulaires</h2>
        <div class="flex flex-wrap items-center gap-4">
          <input class="input input-sm" placeholder="Texte" />
          <select class="select select-sm w-40"><option>Option</option></select>
          <input type="checkbox" class="toggle toggle-primary" checked />
          <input type="checkbox" class="checkbox checkbox-primary" checked />
          <input type="range" class="range range-primary range-sm w-40" />
          <progress class="progress progress-primary w-40" value="60" max="100" />
          <div class="radial-progress text-primary" style="--value: 62; --size: 3rem" role="progressbar" aria-valuenow="62">62%</div>
        </div>
      </section>

      <section class="flex flex-col gap-3">
        <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Retours</h2>
        <div role="alert" class="alert alert-info alert-soft">Nouvelle version de Crackdown disponible.</div>
        <div role="alert" class="alert alert-warning alert-soft">Conflit de sauvegarde : deux versions plus récentes que la dernière synchro.</div>
      </section>
    </div>
  </main>
</template>
