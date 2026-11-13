import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { connectShell } from '@any360/launcher'
import AddGameDialog from './AddGameDialog.vue'
import { addFolder, getFolders, removeFolder } from './folders'

/** A fake Library backend holding a folder list; records what was posted. */
function backend(initial: { path: string; exists: boolean; games: string[] }[] = []) {
  const folders = [...initial]
  const posted: { url: string; body: any }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const body = init?.body ? JSON.parse(init.body as string) : undefined
    if (body) posted.push({ url, body })
    const json = (value: unknown) => new Response(JSON.stringify(value))
    switch (url) {
      case '/api/Library/folders':
        if (!body) return json(folders)
        if (body.path.includes('empty')) return json({ ok: false, error: 'Aucun jeu Any360 trouvé', games: [] })
        folders.push({ path: body.path, exists: true, games: ['Crackdown'] })
        return json({ ok: true, games: ['Crackdown'] })
      case '/api/Library/folders/remove':
        folders.splice(folders.findIndex(f => f.path === body.path), 1)
        return json({ ok: true, games: [] })
      case '/api/launcher/games':
        return json([])
      default:
        throw new TypeError('Failed to fetch')
    }
  }))
  return posted
}

// jsdom has no <dialog> methods.
beforeEach(() => {
  HTMLDialogElement.prototype.showModal = vi.fn(function (this: HTMLDialogElement) { this.open = true })
  HTMLDialogElement.prototype.close = vi.fn(function (this: HTMLDialogElement) { this.open = false })
})
afterEach(() => vi.unstubAllGlobals())

describe('folders API', () => {
  it('posts the path and refreshes the game list on success only', async () => {
    const posted = backend()
    expect((await addFolder('D:\\Jeux\\Crackdown')).ok).toBe(true)
    expect(posted[0]).toEqual({ url: '/api/Library/folders', body: { path: 'D:\\Jeux\\Crackdown' } })
    expect(vi.mocked(fetch).mock.calls.at(-1)![0]).toBe('/api/launcher/games')

    vi.mocked(fetch).mockClear()
    expect((await addFolder('D:\\empty')).ok).toBe(false)
    expect(vi.mocked(fetch)).toHaveBeenCalledTimes(1)
  })

  it('lists and removes folders', async () => {
    backend([{ path: 'A', exists: true, games: ['Alpha'] }])
    expect((await getFolders()).map(f => f.path)).toEqual(['A'])
    expect((await removeFolder('A')).ok).toBe(true)
    expect(await getFolders()).toEqual([])
  })

  it('turns an unreachable launcher into an error result', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('offline') }))
    const result = await addFolder('X')
    expect(result.ok).toBe(false)
    expect(result.error).toMatch(/^Launcher injoignable/)
  })
})

describe('AddGameDialog', () => {
  async function opened(folders: Parameters<typeof backend>[0] = []) {
    const posted = backend(folders)
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    const wrapper = mount(AddGameDialog, { props: { open: false }, attachTo: document.body })
    await wrapper.setProps({ open: true })
    await flushPromises()
    return { wrapper, posted, notify }
  }

  it('lists the folders already added, flagging missing ones', async () => {
    const { wrapper } = await opened([
      { path: 'D:\\Jeux', exists: true, games: ['Crackdown', 'TDU'] },
      { path: 'E:\\Old', exists: false, games: [] },
    ])
    const rows = wrapper.findAll('.list-row')
    expect(rows).toHaveLength(2)
    expect(rows[0]!.text()).toContain('Crackdown, TDU')
    expect(rows[1]!.text()).toContain('Dossier introuvable')
    wrapper.unmount()
  })

  it('cannot submit an empty path', async () => {
    const { wrapper } = await opened()
    expect(wrapper.get('button[type="submit"]').attributes('disabled')).toBeDefined()
    wrapper.unmount()
  })

  it('adds a folder, says so and shows it in the list', async () => {
    const { wrapper, posted, notify } = await opened()
    await wrapper.get('#library-path').setValue('D:\\Jeux\\Crackdown')
    await wrapper.get('form:not([method])').trigger('submit')
    await flushPromises()

    expect(posted[0]!.body).toEqual({ path: 'D:\\Jeux\\Crackdown' })
    expect(notify).toHaveBeenCalledWith('Crackdown ajouté.', 'success')
    expect((wrapper.get('#library-path').element as HTMLInputElement).value).toBe('')
    expect(wrapper.findAll('.list-row')).toHaveLength(1)
    wrapper.unmount()
  })

  it('shows why a folder was refused', async () => {
    const { wrapper } = await opened()
    await wrapper.get('#library-path').setValue('D:\\empty')
    await wrapper.get('form:not([method])').trigger('submit')
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('Aucun jeu Any360 trouvé')
    expect(wrapper.get('#library-path').classes()).toContain('input-error')
    wrapper.unmount()
  })

  it('removes a folder', async () => {
    const { wrapper, posted } = await opened([{ path: 'D:\\Jeux', exists: true, games: ['Crackdown'] }])
    await wrapper.findAll('button').find(b => b.attributes('aria-label') === 'Retirer D:\\Jeux')!.trigger('click')
    await flushPromises()
    expect(posted[0]).toEqual({ url: '/api/Library/folders/remove', body: { path: 'D:\\Jeux' } })
    expect(wrapper.findAll('.list-row')).toHaveLength(0)
    wrapper.unmount()
  })
})
