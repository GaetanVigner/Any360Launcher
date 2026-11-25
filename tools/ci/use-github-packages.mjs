#!/usr/bin/env node
/**
 * CI only: points every NetVue dependency at GitHub instead of this
 * developer machine's local sources.
 *
 * In development, NetVue's packages come from a local NuGet folder
 * (nuget.config: F:/NetVue/artifacts/nuget) and a local npm registry
 * (.npmrc: Verdaccio on 127.0.0.1:4873), so NetVue changes can be tried here
 * before they are released. In CI they come from GitHub Packages, where
 * NetVue's release job publishes them. This script rewrites, in the CI
 * checkout only:
 *
 *   - nuget.config: nuget.org + GitHub Packages (NetVue.* only), with the token;
 *   - .npmrc: @GaetanVigner on GitHub Packages, with the token;
 *   - package-lock.json: drops "resolved" and "integrity" of @GaetanVigner
 *     packages. The lock records the Verdaccio tarball; GitHub Packages holds
 *     a tarball built by NetVue's CI from the same source, whose hash differs.
 *     The version stays pinned by the lock; npm fetches it from the registry.
 *
 * Usage: NETVUE_TOKEN=… node tools/ci/use-github-packages.mjs [repoRoot]
 * The token needs to read packages: the workflow's GITHUB_TOKEN does, NetVue
 * being public.
 */
import { readFileSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'

export const OWNER = 'GaetanVigner'
export const NUGET_FEED = `https://nuget.pkg.github.com/${OWNER}/index.json`
export const NPM_REGISTRY = 'https://npm.pkg.github.com'

export function nugetConfig(user, token) {
  const escape = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')
  return `<?xml version="1.0" encoding="utf-8"?>
<!-- Written by tools/ci/use-github-packages.mjs for CI. Not committed. -->
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="github" value="${NUGET_FEED}" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="github"><package pattern="NetVue.*" /></packageSource>
  </packageSourceMapping>
  <packageSourceCredentials>
    <github>
      <add key="Username" value="${escape(user)}" />
      <add key="ClearTextPassword" value="${escape(token)}" />
    </github>
  </packageSourceCredentials>
</configuration>
`
}

export function npmrc(token) {
  return [
    `@${OWNER}:registry=${NPM_REGISTRY}`,
    `//npm.pkg.github.com/:_authToken=${token}`,
    // No replace-registry-host=always: it would also rewrite the tarball URLs
    // GitHub Packages returns to registry.npmjs.org (the default registry), which
    // has no @GaetanVigner packages (404). The lockfile's Verdaccio URLs are
    // removed by unpinNetVueTarballs instead.
    '',
  ].join('\n')
}

/** The lockfile without the local registry's tarball URL and hash for NetVue's packages. */
export function unpinNetVueTarballs(lock) {
  const copy = structuredClone(lock)
  let changed = 0
  for (const [path, entry] of Object.entries(copy.packages ?? {})) {
    if (path.includes(`node_modules/@${OWNER}/`) && (entry.resolved || entry.integrity)) {
      delete entry.resolved
      delete entry.integrity
      changed++
    }
  }
  return { lock: copy, changed }
}

export function apply(root, { token, user }) {
  if (!token) {
    throw new Error('NETVUE_TOKEN is empty: GitHub Packages needs a token even for public packages (the workflow passes GITHUB_TOKEN, or the NETVUE_PACKAGES_TOKEN secret).')
  }

  writeFileSync(join(root, 'nuget.config'), nugetConfig(user, token))
  writeFileSync(join(root, '.npmrc'), npmrc(token))

  const lockPath = join(root, 'package-lock.json')
  const { lock, changed } = unpinNetVueTarballs(JSON.parse(readFileSync(lockPath, 'utf8')))
  writeFileSync(lockPath, JSON.stringify(lock, null, 2) + '\n')
  return changed
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const root = resolve(process.argv[2] ?? '.')
  const changed = apply(root, { token: process.env.NETVUE_TOKEN ?? '', user: process.env.GITHUB_ACTOR || OWNER })
  console.log(`NetVue packages from GitHub Packages (${changed} lockfile entries unpinned).`)
}
