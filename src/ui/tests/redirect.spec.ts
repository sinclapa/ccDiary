import { afterEach, describe, expect, it, vi } from 'vitest'

const broadcastResponseToMainFrame = vi.fn()
vi.mock('@azure/msal-browser/redirect-bridge', () => ({ broadcastResponseToMainFrame }))

describe('redirect bridge entry', () => {
  afterEach(() => {
    vi.resetModules()
    vi.restoreAllMocks()
    broadcastResponseToMainFrame.mockReset()
  })

  it('hands the sign-in response back as soon as the page loads', async () => {
    broadcastResponseToMainFrame.mockResolvedValue(undefined)
    const { bridged } = await import('@/redirect')
    await bridged
    expect(broadcastResponseToMainFrame).toHaveBeenCalledOnce()
  })

  it('logs, rather than throws, when the page has no response to pass on', async () => {
    const error = new Error('no_auth_payload')
    broadcastResponseToMainFrame.mockRejectedValue(error)
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {})
    const { bridged } = await import('@/redirect')
    await expect(bridged).resolves.toBeUndefined()
    expect(consoleError).toHaveBeenCalledWith('Sign-in redirect error:', error)
  })
})
