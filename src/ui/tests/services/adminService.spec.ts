import { beforeEach, describe, expect, it, vi } from 'vitest'
import { approveRequest, declineRequest, deleteRequest, getAllRequests, getUsers, removeUser, resendInvitation, setUserRole } from '@/services/modules/adminService'
import type { AccessRequest } from '@/services/models/accessRequest'

const baseUrl = 'http://localhost'

const mockRequest: AccessRequest = {
  accessRequestId: 'req-1',
  displayName: 'John Doe',
  email: 'john@example.com',
  status: 'pending',
  requestedAt: '2024-01-15T00:00:00Z',
}

describe('adminService', () => {
  beforeEach(() => {
    vi.stubEnv('VITE_API', baseUrl)
  })

  describe('getAllRequests', () => {
    it('returns requests from the API on success', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({
        ok: true,
        json: async () => [mockRequest],
      } as Response)

      const result = await getAllRequests()

      expect(globalThis.fetch).toHaveBeenCalledWith(new URL('v1/Admin/Requests', baseUrl))
      expect(result).toEqual([mockRequest])
    })

    it('returns empty array when response is not ok', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false } as Response)

      const result = await getAllRequests()

      expect(result).toEqual([])
    })
  })

  describe('approveRequest', () => {
    it('returns ok true and redeemUrl on success', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({
        ok: true,
        json: async () => ({ redeemUrl: 'https://example.com/invite/xyz' }),
      } as Response)

      const result = await approveRequest('req-1')

      expect(globalThis.fetch).toHaveBeenCalledWith(
        new URL('v1/Admin/Approve/req-1', baseUrl),
        { method: 'PUT' }
      )
      expect(result).toEqual({ ok: true, redeemUrl: 'https://example.com/invite/xyz' })
    })

    it('returns ok true and null redeemUrl when redeemUrl not in response', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({
        ok: true,
        json: async () => ({}),
      } as Response)

      const result = await approveRequest('req-2')

      expect(result).toEqual({ ok: true, redeemUrl: null })
    })

    it('returns ok false when response is not ok', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false } as Response)

      const result = await approveRequest('req-3')

      expect(result).toEqual({ ok: false, redeemUrl: null })
    })
  })

  describe('declineRequest', () => {
    it('returns true on success', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: true } as Response)

      const result = await declineRequest('req-1')

      expect(globalThis.fetch).toHaveBeenCalledWith(
        new URL('v1/Admin/Decline/req-1', baseUrl),
        { method: 'PUT' }
      )
      expect(result).toBe(true)
    })

    it('returns false when response is not ok', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false } as Response)

      const result = await declineRequest('req-2')

      expect(result).toBe(false)
    })
  })

  describe('deleteRequest', () => {
    it('returns true on success', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: true } as Response)

      const result = await deleteRequest('req-1')

      expect(globalThis.fetch).toHaveBeenCalledWith(
        new URL('v1/Admin/Delete/req-1', baseUrl),
        { method: 'DELETE' }
      )
      expect(result).toBe(true)
    })

    it('returns false when response is not ok', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false } as Response)

      const result = await deleteRequest('req-2')

      expect(result).toBe(false)
    })
  })

  describe('resendInvitation', () => {
    it('returns ok true and redeemUrl on success', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({
        ok: true,
        json: async () => ({ redeemUrl: 'https://example.com/invite/xyz' }),
      } as Response)

      const result = await resendInvitation('req-1')

      expect(globalThis.fetch).toHaveBeenCalledWith(
        new URL('v1/Admin/ResendInvitation/req-1', baseUrl),
        { method: 'POST' }
      )
      expect(result).toEqual({ ok: true, redeemUrl: 'https://example.com/invite/xyz' })
    })

    it('returns ok true and null redeemUrl when redeemUrl not in response', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({
        ok: true,
        json: async () => ({}),
      } as Response)

      const result = await resendInvitation('req-2')

      expect(result).toEqual({ ok: true, redeemUrl: null })
    })

    it('returns ok false when response is not ok', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false } as Response)

      const result = await resendInvitation('req-1')

      expect(result).toEqual({ ok: false, redeemUrl: null })
    })
  })

  describe('users', () => {
    it('getUsers returns the users, or none on failure', async () => {
      const user = { userId: 'u1', displayName: 'Jane', email: 'j@example.com', role: 'diary-contributor', entraObjectId: 'o1' }
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: true, json: async () => [user] } as Response)
      expect(await getUsers()).toEqual([user])
      expect(globalThis.fetch).toHaveBeenCalledWith(new URL('v1/Admin/Users', baseUrl))

      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false } as Response)
      expect(await getUsers()).toEqual([])
    })

    it('setUserRole sends the role and reports success', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: true } as Response)

      const result = await setUserRole('u1', 'diary-admin')

      expect(globalThis.fetch).toHaveBeenCalledWith(new URL('v1/Admin/SetRole/u1', baseUrl), {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ role: 'diary-admin' }),
      })
      expect(result).toEqual({ ok: true, message: null })
    })

    it('removeUser deletes and passes on the API\'s reason for refusing', async () => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false, json: async () => ({ message: 'You cannot remove yourself.' }) } as Response)

      const result = await removeUser('u1')

      expect(globalThis.fetch).toHaveBeenCalledWith(new URL('v1/Admin/RemoveUser/u1', baseUrl), { method: 'DELETE' })
      expect(result).toEqual({ ok: false, message: 'You cannot remove yourself.', entraAccount: null })
    })

    it.each([
      ['what became of the Entra account', async () => ({ entraAccount: 'not-guest' }), 'not-guest'],
      ['nothing when the API does not say', async () => ({}), null],
      ['nothing when the body is not JSON', async () => { throw new SyntaxError('not json') }, null],
    ])('removeUser passes on %s', async (_what, json, expected) => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: true, json } as unknown as Response)
      expect(await removeUser('u1')).toEqual({ ok: true, message: null, entraAccount: expected })
    })

    it.each([
      ['no message', async () => ({})],
      ['a body that is not JSON', async () => { throw new SyntaxError('not json') }],
    ])('a refusal with %s has no message', async (_what, json) => {
      vi.spyOn(globalThis, 'fetch').mockResolvedValue({ ok: false, json } as unknown as Response)
      expect(await removeUser('u1')).toEqual({ ok: false, message: null, entraAccount: null })
    })
  })
})
