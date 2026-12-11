import { afterEach, beforeEach, describe, expect, it, type MockInstance, vi } from 'vitest'
import { flushPromises, mount, VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import vuetify from '@/../tests/plugins/vuetify-test-plugin'
import { createMemoryHistory, createRouter, type Router } from 'vue-router'
import Component from '@/pages/admin/[[tab]].vue'
import {
  approveRequest,
  declineRequest,
  deleteRequest,
  getAllRequests,
  getUsers,
  removeUser,
  resendInvitation,
  setUserRole,
} from '@/services/modules/adminService'
import type { AccessRequest } from '@/services/models/accessRequest'
import type { AppUser } from '@/services/models/appUser'
import { useAuthStore } from '@/stores/auth'

vi.mock('@/services/modules/adminService')

globalThis.ResizeObserver = require('resize-observer-polyfill')

const mockApprovedRequest: AccessRequest = {
  accessRequestId: 'req-2',
  displayName: 'Jane Smith',
  email: 'jane@example.com',
  status: 'approved',
  requestedAt: '2024-01-10T00:00:00Z',
  inviteRedeemUrl: 'https://ms.example/invite/abc',
}

const mockRequest: AccessRequest = {
  accessRequestId: 'req-1',
  displayName: 'John Doe',
  email: 'john@example.com',
  status: 'pending',
  requestedAt: '2024-01-15T00:00:00Z',
}

describe('admin/[[tab]].vue', () => {
  let wrapper: VueWrapper
  let router: Router

  const admin: AppUser = { userId: 'u-admin', displayName: 'Ada Admin', email: 'ada@example.com', role: 'diary-admin', entraObjectId: 'oid-admin' }

  const makeRouter = () => createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/admin/:tab?', component: Component },
    ],
  })

  const mountPage = (options: { attachTo?: HTMLElement } = {}) =>
    mount(Component, { ...options, global: { plugins: [vuetify, router] } })
  let clipboardSpy: MockInstance

  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    useAuthStore().appUser = admin
    router = makeRouter()
    clipboardSpy = vi.fn()
    Object.defineProperty(navigator, 'clipboard', {
      value: { writeText: clipboardSpy },
      configurable: true,
    })
    vi.mocked(getAllRequests).mockResolvedValue([mockRequest])
    vi.mocked(approveRequest).mockResolvedValue({ ok: true, redeemUrl: null })
    vi.mocked(declineRequest).mockResolvedValue(true)
    vi.mocked(deleteRequest).mockResolvedValue(true)
    vi.mocked(resendInvitation).mockResolvedValue({ ok: true, redeemUrl: null })
    vi.mocked(getUsers).mockResolvedValue([])
    vi.mocked(setUserRole).mockResolvedValue({ ok: true, message: null })
    vi.mocked(removeUser).mockResolvedValue({ ok: true, message: null, entraAccount: 'removed' })
    wrapper = mountPage()
  })

  afterEach(() => {
    wrapper.unmount()
  })

  it.each([
    ['the admin heading', 'Admin'],
    ['the request display name', 'John Doe'],
    ['the request email', 'john@example.com'],
  ])('renders %s', async (_what, text) => {
    await flushPromises()
    expect(wrapper.text()).toContain(text)
  })

  it('calls getAllRequests on mount', async () => {
    await flushPromises()
    expect(getAllRequests).toHaveBeenCalled()
  })

  it('shows no data text when no requests are returned', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    expect(wrapper.text()).toContain('No pending access requests')
  })

  it('calls approveRequest when approve button is clicked', async () => {
    await flushPromises()
    const approveBtn = wrapper.find('#req-1_approve')
    expect(approveBtn.exists()).toBe(true)
    await approveBtn.trigger('click')
    await flushPromises()
    expect(approveRequest).toHaveBeenCalledWith('req-1')
  })

  it('shows success feedback and reloads after approve', async () => {
    await flushPromises()
    await wrapper.find('#req-1_approve').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('John Doe')
    expect(wrapper.text()).toContain('approved')
  })

  it('shows redeem URL in feedback when approve returns one', async () => {
    vi.mocked(approveRequest).mockResolvedValue({ ok: true, redeemUrl: 'https://ms.example/invite/xyz' })
    await flushPromises()
    await wrapper.find('#req-1_approve').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('https://ms.example/invite/xyz')
  })

  it('shows error feedback when approve fails', async () => {
    vi.mocked(approveRequest).mockResolvedValue({ ok: false, redeemUrl: null })
    await flushPromises()
    await wrapper.find('#req-1_approve').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('Failed to approve')
  })

  it('calls declineRequest when decline button is clicked', async () => {
    await flushPromises()
    const declineBtn = wrapper.find('#req-1_decline')
    expect(declineBtn.exists()).toBe(true)
    await declineBtn.trigger('click')
    await flushPromises()
    expect(declineRequest).toHaveBeenCalledWith('req-1')
  })

  it('shows success feedback and reloads after decline', async () => {
    await flushPromises()
    await wrapper.find('#req-1_decline').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('declined')
  })

  it('shows error feedback when decline fails', async () => {
    vi.mocked(declineRequest).mockResolvedValue(false)
    await flushPromises()
    await wrapper.find('#req-1_decline').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('Failed to decline')
  })

  it('clears feedback when close is clicked on the alert', async () => {
    await flushPromises()
    await wrapper.find('#req-1_approve').trigger('click')
    await flushPromises()
    expect((wrapper.vm as any).feedbackMessage).toBeTruthy()
    ;(wrapper.vm as any).clearFeedback()
    await flushPromises()
    expect((wrapper.vm as any).feedbackMessage).toBe('')
    expect((wrapper.vm as any).redeemUrl).toBeNull()
  })

  it('clears feedback when the tab changes', async () => {
    await flushPromises()
    await wrapper.find('#req-1_approve').trigger('click')
    await flushPromises()
    expect((wrapper.vm as any).feedbackMessage).toBeTruthy()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    expect((wrapper.vm as any).feedbackMessage).toBe('')
    expect((wrapper.vm as any).redeemUrl).toBeNull()
  })

  it('shows copy button for approved requests', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    expect(wrapper.find('#req-2_copy').exists()).toBe(true)
  })

  it('calls deleteRequest when delete button is clicked on an approved entry', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_delete').trigger('click')
    await flushPromises()
    expect(deleteRequest).toHaveBeenCalledWith('req-2')
  })

  it('shows success feedback after deleting an approved entry', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_delete').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('deleted')
  })

  it('shows error feedback when delete fails', async () => {
    vi.mocked(deleteRequest).mockResolvedValue(false)
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_delete').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('Failed to delete')
  })

  it('copies the invite link to the clipboard when the copy button is clicked', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_copy').trigger('click')
    expect(clipboardSpy).toHaveBeenCalledWith('https://ms.example/invite/abc')
  })

  it('calls resendInvitation when resend button is clicked on an approved entry', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_resend').trigger('click')
    await flushPromises()
    expect(resendInvitation).toHaveBeenCalledWith('req-2')
  })

  it('shows success feedback after resend', async () => {
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_resend').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('resent')
  })

  it('shows redeem URL in feedback when resend returns one', async () => {
    vi.mocked(resendInvitation).mockResolvedValue({ ok: true, redeemUrl: 'https://ms.example/invite/xyz' })
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_resend').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('https://ms.example/invite/xyz')
  })

  it('shows error feedback when resend fails', async () => {
    vi.mocked(resendInvitation).mockResolvedValue({ ok: false, redeemUrl: null })
    vi.mocked(getAllRequests).mockResolvedValue([mockApprovedRequest])
    wrapper.unmount()
    wrapper = mountPage()
    await flushPromises()
    ;(wrapper.vm as any).tab = 'approved'
    await flushPromises()
    await wrapper.find('#req-2_resend').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('Failed to resend')
  })

  describe('dates, search and bulk actions', () => {
    const pending = (id: string, displayName: string, email: string, requestedAt = '2024-03-05T14:30:00Z'): AccessRequest =>
      ({ accessRequestId: id, displayName, email, status: 'pending', requestedAt })

    const many = [
      pending('a', 'Alice Archer', 'alice@example.com'),
      pending('b', 'Bob Baker', 'bob@sample.org'),
      pending('c', 'Carol Clark', 'carol@example.com'),
      { ...mockApprovedRequest, displayName: 'Dave Approved', email: 'dave@sample.org' },
    ]

    const remount = async (items: AccessRequest[]) => {
      wrapper.unmount()
      document.body.innerHTML = ''
      vi.mocked(getAllRequests).mockResolvedValue(items)
      wrapper = mountPage({ attachTo: document.body })
      await flushPromises()
    }

    const rowCheckbox = (name: string) => {
      const row = wrapper.findAll('tbody tr').find(r => r.text().includes(name))
      expect(row, `row for ${name}`).toBeDefined()
      return row!.find('input[type="checkbox"]')
    }

    const tick = async (...names: string[]) => {
      for (const name of names) {
        await rowCheckbox(name).trigger('click')
      }
      await flushPromises()
    }

    const dialogButton = (id: string) => document.querySelector<HTMLElement>(`#${id}`)

    afterEach(() => {
      document.body.innerHTML = ''
    })

    it('shows when a request was made as a local date and time', async () => {
      await remount([pending('a', 'Alice Archer', 'alice@example.com')])
      const expected = new Date('2024-03-05T14:30:00Z').toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
      expect(wrapper.text()).toContain(expected)
    })

    it('shows the time an approved request was processed, and a dash when it is unknown', async () => {
      await remount([
        { ...mockApprovedRequest, processedAt: '2024-03-06T09:15:00Z' },
        { ...mockApprovedRequest, accessRequestId: 'req-3', displayName: 'No Date', processedAt: null },
      ])
      wrapper.findAll('.v-tab')[1]!.trigger('click')
      await flushPromises()
      const expected = new Date('2024-03-06T09:15:00Z').toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
      expect(wrapper.text()).toContain(expected)
      expect(wrapper.text()).toContain('—')
    })

    it('filters by name or email, ignoring case', async () => {
      await remount(many)
      await wrapper.find('#request-search').setValue('SAMPLE.ORG')
      await flushPromises()
      expect(wrapper.text()).toContain('Bob Baker')
      expect(wrapper.text()).not.toContain('Alice Archer')

      await wrapper.find('#request-search').setValue('carol')
      await flushPromises()
      expect(wrapper.text()).toContain('Carol Clark')
      expect(wrapper.text()).not.toContain('Bob Baker')
    })

    it('says when nothing matches the search', async () => {
      await remount(many)
      await wrapper.find('#request-search').setValue('nobody')
      await flushPromises()
      expect(wrapper.text()).toContain('No pending requests match your search')
    })

    const openTab = async (index: number) => {
      await wrapper.findAll('.v-tab')[index]!.trigger('click')
      await flushPromises()
    }

    const searchField = () => wrapper.find<HTMLInputElement>('#request-search')

    it('keeps a separate search on each tab, labelled for that tab', async () => {
      await remount([...many, { ...mockApprovedRequest, accessRequestId: 'd2', displayName: 'Erin Declined', email: 'erin@example.com', status: 'declined' }])
      expect(wrapper.text()).toContain('Search pending requests by name or email')
      await searchField().setValue('nomatch')
      await flushPromises()

      await openTab(1)
      expect(searchField().element.value).toBe('')
      expect(wrapper.text()).toContain('Search approved requests by name or email')
      expect(wrapper.text()).toContain('Dave Approved')
      await searchField().setValue('nomatch')
      await flushPromises()
      expect(wrapper.text()).toContain('No approved requests match your search')

      await openTab(2)
      expect(wrapper.text()).toContain('Erin Declined')
      await searchField().setValue('nomatch')
      await flushPromises()
      expect(wrapper.text()).toContain('No declined requests match your search')

      await openTab(3)
      expect(wrapper.text()).toContain('Search users by name or email')

      await openTab(0)
      expect(searchField().element.value).toBe('nomatch')
    })

    it('sorts a table when a column heading is clicked', async () => {
      await remount([
        pending('z', 'Zoe Last', 'zoe@example.com', '2024-01-01T00:00:00Z'),
        pending('m', 'Mia Middle', 'mia@example.com', '2024-02-01T00:00:00Z'),
        pending('a', 'Amy First', 'amy@example.com', '2024-03-01T00:00:00Z'),
      ])
      const names = () => wrapper.findAll('tbody tr').map(r => r.text()).map(t => t.split('@')[0])
      // Oldest request first by default.
      expect(names()[0]).toContain('Zoe Last')

      const nameHeader = wrapper.findAll('thead th').find(th => th.text().includes('Name'))!
      await nameHeader.trigger('click')
      await flushPromises()
      expect(names()[0]).toContain('Amy First')
    })

    describe('deleting approved and declined requests in bulk', () => {
      const approved = (id: string, displayName: string): AccessRequest =>
        ({ ...mockApprovedRequest, accessRequestId: id, displayName, email: `${id}@example.com`, processedAt: '2024-04-01T00:00:00Z' })
      const declined = (id: string, displayName: string): AccessRequest =>
        ({ ...approved(id, displayName), status: 'declined' })

      it('says what deleting does on both tabs', async () => {
        await remount([approved('p1', 'Pat One'), declined('q1', 'Quinn One')])
        await openTab(1)
        expect(wrapper.find('#approved-delete-hint').text()).toContain('Someone who has not signed in yet will no longer be let in automatically')
        await openTab(2)
        expect(wrapper.find('#declined-delete-hint').text()).toContain('Declined people can already ask again')
      })

      it('deletes the ticked approved requests after a count-only confirmation', async () => {
        await remount([approved('p1', 'Pat One'), approved('p2', 'Pat Two'), approved('p3', 'Pat Three')])
        await openTab(1)
        expect(wrapper.find('#bulk-delete-approved').attributes('disabled')).toBeDefined()

        await tick('Pat One', 'Pat Three')
        expect(wrapper.find('#approved-selection-count').text()).toBe('2 selected')
        await wrapper.find('#bulk-delete-approved').trigger('click')
        await flushPromises()

        const dialog = document.querySelector('#confirm-dialog')?.textContent ?? ''
        expect(dialog).toContain('Delete 2 approved requests?')
        expect(dialog).toContain('removes only the record')
        expect(dialog).not.toContain('Pat One')

        dialogButton('confirm-ok')!.click()
        await flushPromises()

        expect(deleteRequest).toHaveBeenCalledTimes(2)
        expect(deleteRequest).toHaveBeenCalledWith('p1')
        expect(deleteRequest).toHaveBeenCalledWith('p3')
        expect(wrapper.text()).toContain('2 requests deleted.')
        expect(wrapper.find('#approved-selection-count').text()).toBe('0 selected')
      })

      it('names the declined requests it could not delete', async () => {
        vi.mocked(deleteRequest).mockImplementation(async id => id !== 'q2')
        await remount([declined('q1', 'Quinn One'), declined('q2', 'Quinn Two')])
        await openTab(2)

        await tick('Quinn One', 'Quinn Two')
        await wrapper.find('#bulk-delete-declined').trigger('click')
        await flushPromises()
        expect(document.querySelector('#confirm-dialog')?.textContent).toContain('Delete 2 declined requests?')
        dialogButton('confirm-ok')!.click()
        await flushPromises()

        expect(wrapper.text()).toContain('1 request deleted. Could not delete: Quinn Two. Please try again.')
      })

      it('drops a ticked row from the selection once it is gone', async () => {
        await remount([approved('p1', 'Pat One'), approved('p2', 'Pat Two')])
        await openTab(1)
        await tick('Pat One')
        expect(wrapper.find('#approved-selection-count').text()).toBe('1 selected')

        vi.mocked(getAllRequests).mockResolvedValue([approved('p2', 'Pat Two')])
        await wrapper.find('#p2_delete').trigger('click')
        await flushPromises()

        expect(wrapper.find('#approved-selection-count').text()).toBe('0 selected')
      })
    })

    it('keeps the bulk buttons disabled until something is ticked', async () => {
      await remount(many)
      expect(wrapper.find('#selection-count').text()).toBe('0 selected')
      expect(wrapper.find('#bulk-approve').attributes('disabled')).toBeDefined()
      expect(wrapper.find('#bulk-decline').attributes('disabled')).toBeDefined()

      await tick('Alice Archer', 'Carol Clark')

      expect(wrapper.find('#selection-count').text()).toBe('2 selected')
      expect(wrapper.find('#bulk-approve').attributes('disabled')).toBeUndefined()
    })

    it('hides the bulk bar when there is nothing pending', async () => {
      await remount([mockApprovedRequest])
      expect(wrapper.find('#bulk-approve').exists()).toBe(false)
    })

    it('asks before approving, saying how many, and does nothing on cancel', async () => {
      await remount(many)
      await tick('Alice Archer', 'Carol Clark')
      await wrapper.find('#bulk-approve').trigger('click')
      await flushPromises()

      const dialog = document.querySelector('#confirm-dialog')
      expect(dialog?.textContent).toContain('Approve 2 requests?')
      expect(dialog?.textContent).toContain('An invitation to join will be emailed to each of them.')
      // A count, not a list: nobody's name or address is repeated in the prompt.
      expect(dialog?.textContent).not.toContain('Alice Archer')
      expect(dialog?.textContent).not.toContain('carol@example.com')

      dialogButton('confirm-cancel')!.click()
      await flushPromises()
      expect(approveRequest).not.toHaveBeenCalled()
    })

    it('approves each selected request once confirmed', async () => {
      vi.mocked(approveRequest).mockResolvedValue({ ok: true, redeemUrl: 'https://redeem' })
      await remount(many)
      await tick('Alice Archer', 'Carol Clark')
      await wrapper.find('#bulk-approve').trigger('click')
      await flushPromises()
      dialogButton('confirm-ok')!.click()
      await flushPromises()

      expect(vi.mocked(approveRequest).mock.calls.map(c => c[0])).toEqual(['a', 'c'])
      expect(wrapper.text()).toContain('2 requests approved. Invitation emails have been sent.')
      expect(wrapper.find('#selection-count').text()).toBe('0 selected')
    })

    it('does not claim emails were sent when no invitation came back', async () => {
      await remount(many)
      await tick('Alice Archer')
      await wrapper.find('#bulk-approve').trigger('click')
      await flushPromises()
      dialogButton('confirm-ok')!.click()
      await flushPromises()

      expect(wrapper.text()).toContain('1 request approved.')
      expect(wrapper.text()).not.toContain('Invitation emails')
    })

    it('declines each selected request once confirmed', async () => {
      await remount(many)
      await tick('Bob Baker')
      await wrapper.find('#bulk-decline').trigger('click')
      await flushPromises()
      expect(document.querySelector('#confirm-dialog')?.textContent).toContain('Decline 1 request?')
      expect(document.querySelector('#confirm-dialog')?.textContent).toContain('They will move to Declined. No email is sent.')
      dialogButton('confirm-ok')!.click()
      await flushPromises()

      expect(declineRequest).toHaveBeenCalledWith('b')
      expect(declineRequest).toHaveBeenCalledTimes(1)
      expect(wrapper.text()).toContain('1 request declined.')
    })

    it('names anyone it could not process', async () => {
      vi.mocked(declineRequest).mockImplementation(async id => id !== 'c')
      await remount(many)
      await tick('Alice Archer', 'Carol Clark')
      await wrapper.find('#bulk-decline').trigger('click')
      await flushPromises()
      dialogButton('confirm-ok')!.click()
      await flushPromises()

      expect(wrapper.text()).toContain('1 request declined. Could not decline: Carol Clark.')
    })

    it('only acts on ticked requests the search still shows', async () => {
      await remount(many)
      await tick('Alice Archer', 'Bob Baker')
      await wrapper.find('#request-search').setValue('alice')
      await flushPromises()
      expect(wrapper.find('#selection-count').text()).toBe('1 selected')

      await wrapper.find('#bulk-approve').trigger('click')
      await flushPromises()
      dialogButton('confirm-ok')!.click()
      await flushPromises()

      expect(vi.mocked(approveRequest).mock.calls.map(c => c[0])).toEqual(['a'])
    })
  })

  describe('tab addresses', () => {
    const remountAt = async (path: string) => {
      wrapper.unmount()
      await router.push(path)
      wrapper = mountPage()
      await flushPromises()
    }

    const activeTab = () => wrapper.find('.v-tab--selected').text()

    it('opens the tab named in the address', async () => {
      await remountAt('/admin/users')

      expect(activeTab()).toBe('Users')
      expect(wrapper.find('#request-search').attributes('aria-label')).toBe('Search users by name or email')
    })

    it('opens the pending tab at plain /admin', async () => {
      await remountAt('/admin')

      expect(activeTab()).toBe('Pending')
    })

    it('puts the chosen tab in the address', async () => {
      await remountAt('/admin')

      await wrapper.findAll('.v-tab')[2]!.trigger('click')
      await flushPromises()

      expect(router.currentRoute.value.fullPath).toBe('/admin/declined')
    })

    it('follows the address when it changes, as the back button does', async () => {
      await remountAt('/admin/approved')

      await router.push('/admin/users')
      await flushPromises()

      expect(activeTab()).toBe('Users')
    })

    it('sends an unknown tab to plain /admin', async () => {
      await remountAt('/admin/nonsense')

      expect(router.currentRoute.value.fullPath).toBe('/admin')
      expect(activeTab()).toBe('Pending')
    })
  })

  describe('opened before the role is known', () => {
    const remountUnknown = async () => {
      wrapper.unmount()
      vi.mocked(getAllRequests).mockClear()
      useAuthStore().clearAppUser()
      await router.push('/admin/users')
      wrapper = mountPage()
      await flushPromises()
    }

    it('waits without loading anything', async () => {
      await remountUnknown()

      expect(wrapper.find('#admin-checking').exists()).toBe(true)
      expect(wrapper.text()).not.toContain('Admin')
      expect(getAllRequests).not.toHaveBeenCalled()
    })

    it('loads the tab once the user turns out to be an admin', async () => {
      await remountUnknown()

      useAuthStore().appUser = admin
      useAuthStore().roleResolved = true
      await flushPromises()

      expect(getAllRequests).toHaveBeenCalledTimes(1)
      expect(wrapper.find('.v-tab--selected').text()).toBe('Users')
      expect(router.currentRoute.value.fullPath).toBe('/admin/users')
    })

    it('sends anyone else home', async () => {
      await remountUnknown()

      useAuthStore().setSignedOut()
      await flushPromises()

      expect(router.currentRoute.value.fullPath).toBe('/')
      expect(getAllRequests).not.toHaveBeenCalled()
    })
  })

  describe('users tab', () => {
    const me: AppUser = { userId: 'u-me', displayName: 'Admin Me', email: 'me@example.com', role: 'diary-admin', entraObjectId: 'oid-me', createdAt: '2024-02-01T10:00:00Z' }
    const jane: AppUser = { userId: 'u-jane', displayName: 'Jane Writer', email: 'jane@example.com', role: 'diary-contributor', entraObjectId: 'oid-jane', createdAt: '2024-02-02T11:30:00Z' }
    const sam: AppUser = { userId: 'u-sam', displayName: 'Sam Admin', email: 'sam@sample.org', role: 'diary-admin', entraObjectId: 'oid-sam' }

    const openUsers = async (list: AppUser[] = [me, jane, sam]) => {
      wrapper.unmount()
      document.body.innerHTML = ''
      vi.mocked(getUsers).mockResolvedValue(list)
      useAuthStore().appUser = me
      wrapper = mountPage({ attachTo: document.body })
      await flushPromises()
      await wrapper.findAll('.v-tab')[3]!.trigger('click')
      await flushPromises()
    }

    const confirm = async () => {
      document.querySelector<HTMLElement>('#confirm-ok')!.click()
      await flushPromises()
    }

    afterEach(() => {
      document.body.innerHTML = ''
    })

    it('lists users with their role and when they joined, marking you', async () => {
      await openUsers()
      const text = wrapper.text()
      expect(text).toContain('Admin Me (you)')
      expect(text).toContain('Jane Writer')
      expect(text).toContain('Contributor')
      expect(text).toContain(new Date('2024-02-02T11:30:00Z').toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }))
      expect(text).toContain('—')
    })

    it('does not let you change or remove your own account', async () => {
      await openUsers()
      expect(wrapper.find('#u-me_role').attributes('disabled')).toBeDefined()
      expect(wrapper.find('#u-me_remove').attributes('disabled')).toBeDefined()
      expect(wrapper.find('#u-jane_remove').attributes('disabled')).toBeUndefined()
    })

    it('offers the other role on each row', async () => {
      await openUsers()
      expect(wrapper.find('#u-jane_role').text()).toBe('Make admin')
      expect(wrapper.find('#u-sam_role').text()).toBe('Make contributor')
    })

    it('searches users by name or email', async () => {
      await openUsers()
      await wrapper.find('#request-search').setValue('sample.org')
      await flushPromises()
      expect(wrapper.text()).toContain('Sam Admin')
      expect(wrapper.text()).not.toContain('Jane Writer')

      await wrapper.find('#request-search').setValue('nobody')
      await flushPromises()
      expect(wrapper.text()).toContain('No users match your search')
    })

    it('makes someone an admin after confirming', async () => {
      await openUsers()
      await wrapper.find('#u-jane_role').trigger('click')
      await flushPromises()
      expect(document.querySelector('#confirm-dialog')?.textContent).toContain('Make Jane Writer an admin?')

      await confirm()

      expect(setUserRole).toHaveBeenCalledWith('u-jane', 'diary-admin')
      expect(wrapper.text()).toContain('Jane Writer is now an admin.')
    })

    it('makes an admin a contributor after confirming', async () => {
      await openUsers()
      await wrapper.find('#u-sam_role').trigger('click')
      await flushPromises()
      expect(document.querySelector('#confirm-dialog')?.textContent).toContain('Make Sam Admin a contributor?')

      await confirm()

      expect(setUserRole).toHaveBeenCalledWith('u-sam', 'diary-contributor')
      expect(wrapper.text()).toContain('Sam Admin is now a contributor.')
    })

    it('changes nothing when the confirmation is cancelled', async () => {
      await openUsers()
      await wrapper.find('#u-jane_remove').trigger('click')
      await flushPromises()
      document.querySelector<HTMLElement>('#confirm-cancel')!.click()
      await flushPromises()
      expect(removeUser).not.toHaveBeenCalled()
    })

    it('removes someone after confirming, and says what that means', async () => {
      await openUsers()
      await wrapper.find('#u-jane_remove').trigger('click')
      await flushPromises()
      const dialog = document.querySelector('#confirm-dialog')?.textContent
      expect(dialog).toContain('Remove Jane Writer?')
      expect(dialog).toContain('Their diaries stay.')
      expect(dialog).toContain('their guest account is deleted from Entra')

      await confirm()

      expect(removeUser).toHaveBeenCalledWith('u-jane')
      expect(wrapper.text()).toContain('Jane Writer has been removed, and their guest account deleted from Entra.')
    })

    it.each([
      ['not-guest', 'Jane Writer has been removed. Their Entra account belongs to the directory rather than being a guest, so it was kept.', 'success'],
      ['failed', 'Jane Writer has been removed, but their guest account could not be deleted from Entra. Delete it in the Entra admin centre.', 'warning'],
      ['not-found', 'Jane Writer has been removed.', 'success'],
      ['not-configured', 'Jane Writer has been removed.', 'success'],
      [null, 'Jane Writer has been removed.', 'success'],
    ] as const)('says what became of the Entra account when it was %s', async (entraAccount, expected, type) => {
      vi.mocked(removeUser).mockResolvedValue({ ok: true, message: null, entraAccount })
      await openUsers()
      await wrapper.find('#u-jane_remove').trigger('click')
      await flushPromises()
      await confirm()
      expect(wrapper.text()).toContain(expected)
      expect(wrapper.find(`.v-alert.text-${type}, .v-alert.bg-${type}`).exists()).toBe(true)
    })

    it.each([
      ['the API\'s reason', 'You cannot remove yourself.', 'You cannot remove yourself.'],
      ['a general message', null, 'Failed to remove the user. Please try again.'],
    ])('shows %s when removal fails', async (_what, message, expected) => {
      vi.mocked(removeUser).mockResolvedValue({ ok: false, message, entraAccount: null })
      await openUsers()
      await wrapper.find('#u-jane_remove').trigger('click')
      await flushPromises()
      await confirm()
      expect(wrapper.text()).toContain(expected)
    })

    it.each([
      ['the API\'s reason', 'You cannot change your own role.', 'You cannot change your own role.'],
      ['a general message', null, 'Failed to change the role. Please try again.'],
    ])('shows %s when a role change fails', async (_what, message, expected) => {
      vi.mocked(setUserRole).mockResolvedValue({ ok: false, message })
      await openUsers()
      await wrapper.find('#u-jane_role').trigger('click')
      await flushPromises()
      await confirm()
      expect(wrapper.text()).toContain(expected)
    })

    it('says when there are no users', async () => {
      await openUsers([])
      expect(wrapper.text()).toContain('No users')
    })
  })
})
