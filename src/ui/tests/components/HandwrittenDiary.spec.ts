import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import HandwrittenDiary from '@/components/HandwrittenDiary.vue'

const stubMatchMedia = (reduce: boolean) => {
  vi.spyOn(globalThis, 'matchMedia').mockImplementation(query => ({
    matches: reduce && query.includes('prefers-reduced-motion'),
    media: query,
    onchange: null,
    addListener: vi.fn(),
    removeListener: vi.fn(),
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
    dispatchEvent: vi.fn(),
  }) as MediaQueryList)
}

describe('HandwrittenDiary', () => {
  let wrapper: VueWrapper | undefined

  const line = () => wrapper!.find('.handwriting__line')

  const writeMs = () => Number(/--write: (\d+)ms/.exec(line().attributes('style') ?? '')![1])

  // Exactly as long as the current line is written and then held for.
  const nextLine = async () => {
    vi.advanceTimersByTime(writeMs() + 4000)
    await flushPromises()
  }

  beforeEach(() => {
    vi.useFakeTimers()
  })

  afterEach(() => {
    wrapper?.unmount()
    wrapper = undefined
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('is hidden from screen readers, being decoration', () => {
    stubMatchMedia(false)
    wrapper = mount(HandwrittenDiary)

    expect(wrapper.find('.handwriting').attributes('aria-hidden')).toBe('true')
  })

  it('writes a diary line, timed to its length', () => {
    stubMatchMedia(false)
    wrapper = mount(HandwrittenDiary)

    expect(line().text()).toBe('Rain all morning, then the sun came out.')
    expect(line().attributes('data-hand')).toBe('caveat')
    // 40 characters at 75 ms each.
    expect(line().attributes('style')).toContain('--write: 3000ms')
  })

  it('moves on to another line in another hand', async () => {
    stubMatchMedia(false)
    wrapper = mount(HandwrittenDiary)
    const first = line().text()

    await nextLine()

    expect(line().text()).not.toBe(first)
    expect(line().attributes('data-hand')).toBe('homemade-apple')
  })

  it('uses every hand in turn and comes back round', async () => {
    stubMatchMedia(false)
    wrapper = mount(HandwrittenDiary)
    const seen = [line().attributes('data-hand')]

    for (let i = 0; i < 4; i++) {
      await nextLine()
      seen.push(line().attributes('data-hand'))
    }

    expect(seen).toEqual(['caveat', 'homemade-apple', 'dancing-script', 'la-belle-aurore', 'caveat'])
  })

  it('keeps short lines from being rushed', async () => {
    stubMatchMedia(false)
    wrapper = mount(HandwrittenDiary)

    // Lines cycle through, so every line's pace is checked within one round.
    for (let i = 0; i < 9; i++) {
      const ms = writeMs()
      expect(ms).toBeGreaterThanOrEqual(2200)
      expect(ms).toBeLessThanOrEqual(4200)
      await nextLine()
    }
  })

  it('shows one still, finished line when motion is reduced', async () => {
    stubMatchMedia(true)
    wrapper = mount(HandwrittenDiary)
    const first = line().text()

    vi.advanceTimersByTime(60_000)
    await flushPromises()

    expect(line().text()).toBe(first)
    expect(line().classes()).toContain('handwriting__line--still')
  })

  it('stops writing once it is gone', () => {
    stubMatchMedia(false)
    const clear = vi.spyOn(globalThis, 'clearTimeout')
    wrapper = mount(HandwrittenDiary)

    wrapper.unmount()
    wrapper = undefined

    expect(clear).toHaveBeenCalled()
  })
})
