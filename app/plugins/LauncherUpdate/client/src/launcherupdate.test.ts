import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { locale } from '@any360/ui'
import UpdateNotice from './UpdateNotice.vue'
import UpdateOptions from './UpdateOptions.vue'
import register from './index'
import { resetUpdate, update, type UpdateState } from './store'

const base: UpdateState = {
  current: '0.3.4', kind: 'installer', status: 'upToDate', latest: '0.3.4', releaseUrl: null, asset: null,
  command: null, progress: 0, error: null, checkedAt: null, autoCheck: true, canInstall: true,
}
const available: UpdateState = {
  ...base, status: 'available', latest: '0.3.5', asset: 'any360-launcher-0.3.5-windows-x64-setup.exe',
  releaseUrl: 'https://github.com/GaetanVigner/Any360Launcher/releases/tag/v0.3.5',
}

/** Answers the module's routes with `state` (or what `answer` returns), records every call. */
function serve(state: UpdateState, answer?: (path: string, body?: unknown) => UpdateState) {
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.replace('/api/LauncherUpdate/', '').replace('/api/launcher/', 'core:')
    const body = init?.body ? JSON.parse(init.body as string) : undefined
    return new Response(JSON.stringify(answer ? answer(path, body) : state))
  })
  vi.stubGlobal('fetch', fetch)
  return fetch
}

beforeEach(() => {
  resetUpdate()
  locale.value = 'fr'
})
afterEach(() => vi.unstubAllGlobals())

describe('LauncherUpdate module', () => {
  it('adds the notice and the Interface rows, and checks at start-up (auto)', async () => {
    const fetch = serve(base)
    const host = { registerExtension: vi.fn() }
    register(host as any)
    await flushPromises()
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.notices', UpdateNotice)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.options.interface', UpdateOptions)
    expect(fetch).toHaveBeenCalledWith('/api/LauncherUpdate/check', expect.objectContaining({ method: 'POST', body: '{"auto":true}' }))
    expect(update.state?.status).toBe('upToDate')
  })
})

describe('UpdateNotice', () => {
  it('stays hidden when the launcher is up to date', () => {
    update.state = base
    expect(mount(UpdateNotice).find('[data-update-notice]').exists()).toBe(false)
  })

  it('offers to install and restart, with controller-reachable buttons', async () => {
    const fetch = serve({ ...available, status: 'downloading', progress: 40 })
    update.state = available
    const wrapper = mount(UpdateNotice, { props: { tv: true } })
    expect(wrapper.text()).toContain('Any360 Launcher 0.3.5 est disponible.')
    const buttons = wrapper.findAll('button[data-nav]')
    expect(buttons.map(b => b.text())).toEqual(['Installer et redémarrer', 'Plus tard'])
    await buttons[0].trigger('click')
    await flushPromises()
    expect(fetch).toHaveBeenCalledWith('/api/LauncherUpdate/install', expect.objectContaining({ method: 'POST' }))
    expect(wrapper.text()).toContain('40')
    expect(wrapper.find('progress').attributes('value')).toBe('40')
  })

  it('"Later" hides it for the session', async () => {
    update.state = available
    const wrapper = mount(UpdateNotice)
    await wrapper.findAll('button')[1].trigger('click')
    expect(update.dismissed).toBe(true)
    expect(wrapper.find('[data-update-notice]').exists()).toBe(false)
  })

  it('opens the release page when the launcher cannot install it itself', async () => {
    const fetch = serve(available)
    update.state = { ...available, kind: 'flatpak', canInstall: false, command: 'flatpak install --user x.flatpak' }
    const wrapper = mount(UpdateNotice)
    const button = wrapper.find('button')
    expect(button.text()).toBe('Voir la version')
    await button.trigger('click')
    expect(fetch).toHaveBeenCalledWith('/api/LauncherUpdate/open', expect.objectContaining({ method: 'POST' }))
  })

  it('says why an install failed', () => {
    update.state = { ...available, error: 'hash' }
    expect(mount(UpdateNotice).text()).toContain('somme de contrôle signée')
  })
})

describe('UpdateOptions', () => {
  it('shows the version, the option, and checks on demand', async () => {
    const fetch = serve(base, path => (path === 'check' ? available : base))
    const wrapper = mount(UpdateOptions)
    await flushPromises()
    expect(wrapper.text()).toContain('Any360 Launcher 0.3.4')
    expect(wrapper.find('[data-update-status]').text()).toBe('À jour')
    expect((wrapper.find('input.toggle').element as HTMLInputElement).checked).toBe(true)

    await wrapper.findAll('button').find(b => b.text().includes('Rechercher maintenant'))!.trigger('click')
    await flushPromises()
    expect(fetch).toHaveBeenCalledWith('/api/LauncherUpdate/check', expect.objectContaining({ body: '{"auto":false}' }))
    expect(wrapper.find('[data-update-status]').text()).toBe('0.3.5 disponible')
    expect(wrapper.text()).toContain('Installer et redémarrer')
  })

  it('turns the start-up check off through the options store', async () => {
    const fetch = serve(base)
    const wrapper = mount(UpdateOptions)
    await flushPromises()
    await wrapper.find('input.toggle').setValue(false)
    await flushPromises()
    expect(fetch).toHaveBeenCalledWith('/api/launcher/options', expect.objectContaining({
      method: 'POST', body: JSON.stringify({ game: null, key: 'launcherUpdateCheck', value: 'false' }),
    }))
  })

  it('gives Flatpak and .deb installs the command to run', async () => {
    serve({ ...available, kind: 'deb', canInstall: false, command: 'sudo apt install ./any360-launcher_0.3.5_amd64.deb' })
    const wrapper = mount(UpdateOptions)
    await flushPromises()
    expect(wrapper.find('[data-update-command]').text()).toBe('sudo apt install ./any360-launcher_0.3.5_amd64.deb')
    expect(wrapper.text()).toContain('Paquet Debian')
  })

  it('speaks English when the launcher does', async () => {
    locale.value = 'en'
    serve({ ...base, status: 'offline' })
    const wrapper = mount(UpdateOptions)
    await flushPromises()
    expect(wrapper.text()).toContain('No network: not checked')
    expect(wrapper.text()).toContain('Check for launcher updates')
  })
})
