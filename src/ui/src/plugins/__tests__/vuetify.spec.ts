import { describe, expect, it } from 'vitest'
import vuetify from '../vuetify'

describe('vuetify plugin', () => {
  it('exports a Vuetify instance', () => {
    expect(vuetify).toBeDefined()
  })

  it('registers all required mdi icon aliases', () => {
    const icons = (vuetify as any).icons
    const requiredAliases = [
      'mdi-account-circle',
      'mdi-api',
      'mdi-bird',
      'mdi-book-open-variant-outline',
      'mdi-car',
      'mdi-check-circle',
      'mdi-chevron-down',
      'mdi-chevron-left',
      'mdi-chevron-right',
      'mdi-chevron-up',
      'mdi-delete',
      'mdi-fast-forward',
      'mdi-ferry',
      'mdi-github',
      'mdi-image-plus',
      'mdi-login',
      'mdi-map-marker-off',
      'mdi-map-off',
      'mdi-pen',
      'mdi-pencil',
      'mdi-rewind',
      'mdi-server-network-off',
      'mdi-skip-backward',
      'mdi-skip-forward',
      'mdi-train',
      'mdi-walk',
    ]
    for (const alias of requiredAliases) {
      expect(icons.aliases[alias], `${alias} should be registered`).toBeTruthy()
    }
  })

  it('registers the swagger custom icon', () => {
    const icons = (vuetify as any).icons
    expect(icons.aliases.swagger).toBeDefined()
  })

  it('uses mdi as the default icon set', () => {
    const icons = (vuetify as any).icons
    expect(icons.defaultSet).toBe('mdi')
  })

  // Vuetify 4's date picker marks the selected day in surface-variant, with on-surface-variant
  // text. A theme that changes one without the other leaves the number unreadable.
  it.each(['light', 'dark'])('%s theme keeps text on surface-variant readable', name => {
    const colors = vuetify.theme.themes.value[name].colors
    // Vuetify types theme colours loosely (Color); the theme stores them as #rrggbb strings.
    expect(contrastRatio(String(colors['surface-variant']), String(colors['on-surface-variant']))).toBeGreaterThanOrEqual(4.5)
  })
})

/** The WCAG 2 contrast ratio between two `#rrggbb` colours. */
function contrastRatio (a: string, b: string): number {
  const luminance = (hex: string): number => {
    const [r, g, b] = [1, 3, 5].map(i => {
      const c = Number.parseInt(hex.slice(i, i + 2), 16) / 255
      return c <= 0.040_45 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
    })
    return 0.2126 * r + 0.7152 * g + 0.0722 * b
  }
  const [lighter, darker] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (lighter + 0.05) / (darker + 0.05)
}
