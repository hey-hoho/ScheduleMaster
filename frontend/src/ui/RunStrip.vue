<script setup lang="ts">
import { computed } from 'vue'
import { SLOT_MINUTES, type Today } from '../lib/api'

/** The runs of a day as marks between 00:00 and 24:00 */
const props = withDefaults(defineProps<{ today: Today; label: string; height?: number; dense?: boolean }>(), { height: 44 })

/** Marks that stand side by side run together on a narrow strip, so draw them as one bar there */
function draw(slots: number[]) {
  const bars: [from: number, to: number][] = []
  const ticks: number[] = []
  let start = 0
  for (let i = 1; i <= slots.length; i++) {
    if (i < slots.length && slots[i] === slots[i - 1]! + 1) continue
    if (props.dense && i - start >= 3) bars.push([slots[start]!, slots[i - 1]! + 1])
    else ticks.push(...slots.slice(start, i))
    start = i
  }
  return { bars, ticks }
}

const path = (ticks: number[], from: number, to: number) =>
  ticks.map((x) => `M${x * SLOT_MINUTES + 2} ${props.height * from}V${props.height * to}`).join('')

const layers = computed(() => [
  { ...draw(props.today.done), colour: 'var(--good)', width: 2.5 },
  { ...draw(props.today.pending), colour: 'var(--line-2)', width: 1.5 },
])
</script>

<template>
  <svg :viewBox="`0 0 1440 ${height}`" preserveAspectRatio="none" role="img" :aria-label="label" :style="{ height: `${height}px` }">
    <template v-for="layer in layers" :key="layer.colour">
      <rect v-for="[a, b] in layer.bars" :key="a" :x="a * SLOT_MINUTES" :width="(b - a) * SLOT_MINUTES" :y="height * 0.225" :height="height * 0.55" :style="{ fill: layer.colour }" />
      <path :d="path(layer.ticks, 0.225, 0.775)" :style="{ stroke: layer.colour }" :stroke-width="layer.width" vector-effect="non-scaling-stroke" />
    </template>
    <path :d="path(today.missed, 0.15, 0.85)" style="stroke: var(--warn)" stroke-width="3" vector-effect="non-scaling-stroke" />
    <path :d="path(today.failed, 0.08, 0.92)" style="stroke: var(--bad)" stroke-width="3.5" vector-effect="non-scaling-stroke" />
  </svg>
</template>

<style scoped>
svg { display: block; width: 100%; }
</style>
