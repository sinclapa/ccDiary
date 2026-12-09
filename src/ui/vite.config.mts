// Plugins
/// <reference types="vitest/config" />
import AutoImport from 'unplugin-auto-import/vite'
import Components from 'unplugin-vue-components/vite'
import Fonts from 'unplugin-fonts/vite'
import Layouts from 'vite-plugin-vue-layouts-next'
import Vue from '@vitejs/plugin-vue'
import VueRouter from 'unplugin-vue-router/vite'
import Vuetify, { transformAssetUrls } from 'vite-plugin-vuetify'

// Utilities
import { defineConfig } from 'vite'
import path from 'node:path'
import pkg from './package.json' with { type: 'json' }

// https://vitejs.dev/config/
export default defineConfig({
  plugins: [
    VueRouter({
      dts: 'src/typed-router.d.ts',
    }),
    Layouts(),
    AutoImport({
      imports: [
        'vue',
        {
          'vue-router': ['useRoute', 'useRouter'],
        },
      ],
      dts: 'src/auto-imports.d.ts',
      eslintrc: {
        enabled: true,
      },
      vueTemplate: true,
    }),
    Components({
      dts: 'src/components.d.ts',
    }),
    Vue({
      template: { transformAssetUrls },
    }),
    // https://github.com/vuetifyjs/vuetify-loader/tree/master/packages/vite-plugin#readme
    Vuetify({
      autoImport: true,
      // Tests never process CSS: vitest swaps stylesheets for empty modules. Skipping the styles
      // there also avoids the plugin's virtual stylesheet, whose id is a Windows path on Windows
      // and so is not found when Vite 8's module runner asks for it with forward slashes.
      styles: process.env.VITEST
        ? 'none'
        : {
            configFile: 'src/styles/settings.scss',
          },
    }),
    Fonts({
      google: {
        families: [{
          name: 'Roboto',
          styles: 'wght@100;300;400;500;700;900',
        }],
      },
    }),
  ],
  define: {
    'process.env': {},
    __APP_VERSION__: JSON.stringify(pkg.version),
  },
  resolve: {
    alias: {
      // '@': fileURLToPath(new URL('./src', import.meta.url)),
      '@': path.resolve(import.meta.dirname, 'src'),
    },
    extensions: [
      '.js',
      '.json',
      '.jsx',
      '.mjs',
      '.ts',
      '.tsx',
      '.vue',
    ],
  },
  css: {
    // Vuetify 3's own Sass calls the if() function, which newer Sass deprecates, so every build
    // printed ~350 warnings about files we do not own. quietDeps cannot hide them: the Vuetify
    // plugin loads those files by path, so Sass does not see them as dependencies. Our styles do
    // not use if(), and every other deprecation is still reported. Drop this with Vuetify 4.
    preprocessorOptions: {
      sass: { silenceDeprecations: ['if-function'] },
      scss: { silenceDeprecations: ['if-function'] },
    },
  },
  server: {
    port: 8080,
    strictPort: true,
  },
  test: {
    unstubEnvs: true,
    globals: true,
    environment: 'happy-dom',
    exclude: ['**/node_modules/**', '**/dist/**', 'e2e/**'],
    server: {
      deps: {
        inline: ['vuetify', 'leaflet'],
      },
    },
    coverage: {
      reporter: ['lcov', 'cobertura', 'text', 'html'],
      provider: 'v8',
      exclude: [
        'src/plugins/index.ts',
        'src/plugins/vuetify.ts',
        'src/router/index.ts',
        'src/auto-imports.d.ts',
        'src/components.d.ts',
        'src/env.d.ts',
        'src/main.ts',
        'src/typed-router.d.ts',
        'src/vite-env.d.ts',
        'src/stores/index.ts',
        'eslint.config.mjs',
        'vite.config.mts',
        '**/dist/**',
        'e2e/**',
        'playwright.config.ts',
        'public/**',
      ],
    },
    setupFiles: './tests/setupTests.ts',
  },
})
