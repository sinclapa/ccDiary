<template>
  <!-- Decoration only: screen readers skip it, and the welcome text above says what the app is. -->
  <div aria-hidden="true" class="handwriting">
    <Transition mode="out-in" name="handwriting-fade">
      <p
        :key="index"
        class="handwriting__line"
        :class="[`handwriting__line--${hand.name}`, { 'handwriting__line--still': reduceMotion }]"
        :data-hand="hand.name"
        :style="{ '--write': `${writeMs}ms`, '--tilt': `${hand.tilt}deg` }"
      >
        {{ text }}
      </p>
    </Transition>
  </div>
</template>

<script lang="ts" setup>
  import { computed, onMounted, onUnmounted, ref } from 'vue'
  // Self-hosted, Latin only: no request to a font service, and each file downloads only when a
  // line first uses that hand.
  import '@fontsource/caveat/latin-400.css'
  import '@fontsource/dancing-script/latin-400.css'
  import '@fontsource/homemade-apple/latin-400.css'
  import '@fontsource/la-belle-aurore/latin-400.css'

  /** Short enough to fit one line on a phone; the reveal sweeps a single line left to right. */
  const snippets = [
    'Rain all morning, then the sun came out.',
    'Walked the coast path to the lighthouse.',
    'Found a café with the bread still warm.',
    'The stars here are brighter than at home.',
    'Twelve miles today. Sore feet, worth it.',
    'Missed the train, so we stayed a night.',
    'Wrote this by candlelight at the inn.',
    'Picnic by the river, swans and all.',
    'Home again, sand still in my boots.',
  ]

  /** Nine lines and four hands, so the same line comes round in a different hand. */
  const hands = [
    { name: 'caveat', tilt: -0.8 },
    { name: 'homemade-apple', tilt: 0.5 },
    { name: 'dancing-script', tilt: -0.3 },
    { name: 'la-belle-aurore', tilt: 1 },
  ] as const

  /** How long a finished line stays before it fades and the next is written. */
  const HOLD_MS = 4000

  const index = ref(0)
  const text = computed(() => snippets[index.value % snippets.length]!)
  const hand = computed(() => hands[index.value % hands.length]!)
  // Roughly a steady writing pace, kept within bounds so short lines are not rushed.
  const writeMs = computed(() => Math.min(Math.max(text.value.length * 75, 2200), 4200))

  const reduceMotion = globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false

  let timer: ReturnType<typeof setTimeout> | undefined

  function scheduleNext () {
    timer = setTimeout(() => {
      index.value++
      scheduleNext()
    }, writeMs.value + HOLD_MS)
  }

  onMounted(() => {
    if (!reduceMotion) scheduleNext()
  })

  onUnmounted(() => clearTimeout(timer))
</script>

<style scoped>
.handwriting {
  position: relative;
  display: flex;
  align-items: flex-end;
  justify-content: center;
  min-height: 3.75rem;
  max-width: 36rem;
  margin: 1.5rem auto 0;
  padding: 0 1rem;
  pointer-events: none;
  user-select: none;
}

/* A faint ruled line for the words to sit on. */
.handwriting::after {
  content: '';
  position: absolute;
  left: 12%;
  right: 12%;
  bottom: 0.6rem;
  border-bottom: 1px solid rgba(var(--v-theme-on-background), 0.08);
}

.handwriting__line {
  margin: 0;
  max-width: 100%;
  overflow: hidden;
  white-space: nowrap;
  line-height: 1.7;
  color: rgba(var(--v-theme-on-background), 0.5);
  font-size: clamp(1rem, 3.6vw, 1.45rem);
  transform: rotate(var(--tilt));
  /* The ink appears left to right behind a soft edge, as if being written. */
  -webkit-mask-image: linear-gradient(90deg, #000 82%, transparent);
  mask-image: linear-gradient(90deg, #000 82%, transparent);
  -webkit-mask-repeat: no-repeat;
  mask-repeat: no-repeat;
  -webkit-mask-size: 0% 100%;
  mask-size: 0% 100%;
  animation: handwriting-write var(--write) cubic-bezier(0.4, 0.15, 0.6, 1) forwards;
}

.handwriting__line--caveat {
  font-family: 'Caveat', cursive;
  font-size: clamp(1.2rem, 4.3vw, 1.75rem);
}

.handwriting__line--homemade-apple {
  font-family: 'Homemade Apple', cursive;
  font-size: clamp(0.8rem, 2.8vw, 1.1rem);
}

.handwriting__line--dancing-script {
  font-family: 'Dancing Script', cursive;
}

.handwriting__line--la-belle-aurore {
  font-family: 'La Belle Aurore', cursive;
  font-size: clamp(1.05rem, 3.8vw, 1.55rem);
}

@keyframes handwriting-write {
  from {
    -webkit-mask-size: 0% 100%;
    mask-size: 0% 100%;
  }

  to {
    -webkit-mask-size: 125% 100%;
    mask-size: 125% 100%;
  }
}

.handwriting-fade-leave-active {
  transition: opacity 0.8s ease;
}

.handwriting-fade-leave-to {
  opacity: 0;
}

/* Reduced motion: one line, already written, and nothing moves. */
.handwriting__line--still {
  animation: none;
  -webkit-mask-image: none;
  mask-image: none;
}

@media (prefers-reduced-motion: reduce) {
  .handwriting__line {
    animation: none;
    -webkit-mask-image: none;
    mask-image: none;
  }
}
</style>
