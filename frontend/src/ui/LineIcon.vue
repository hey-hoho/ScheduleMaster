<script setup lang="ts">
const PATHS = {
  key: 'M11.5 12.5L20 4M16.5 7.5l2.5 2.5M12.5 16a4.5 4.5 0 11-9 0 4.5 4.5 0 019 0z',
  info: 'M12 11v5.5M12 7.6v.1M21 12a9 9 0 11-18 0 9 9 0 0118 0z',
  news: 'M12 3.5l2.2 5.3 5.3 2.2-5.3 2.2L12 18.5l-2.2-5.3L4.5 11l5.3-2.2zM19 17v4M17 19h4',
  out: 'M10 4H6a2 2 0 00-2 2v12a2 2 0 002 2h4M15 8l4 4-4 4M19 12H9.5',
  clock: 'M12 7v5l3.5 2M21 12a9 9 0 11-18 0 9 9 0 0118 0z',
  nodes: 'M5 4h14a1 1 0 011 1v4a1 1 0 01-1 1H5a1 1 0 01-1-1V5a1 1 0 011-1zM5 14h14a1 1 0 011 1v4a1 1 0 01-1 1H5a1 1 0 01-1-1v-4a1 1 0 011-1zM7.5 7v.1M7.5 17v.1M11 7h5M11 17h5',
  trace: 'M4 5h7M4 12h5M4 19h7M20.5 20.5L17.6 17.6M19 14a4 4 0 11-8 0 4 4 0 018 0zM15 5h5',
  link: 'M6 9a3 3 0 100-6 3 3 0 000 6zM18 21a3 3 0 100-6 3 3 0 000 6zM9 6h5a4 4 0 014 4v5M15.5 12.5L18 15l2.5-2.5',
}
withDefaults(defineProps<{ name: keyof typeof PATHS; size?: number }>(), { size: 18 })
</script>

<template>
  <svg :width="size" :height="size" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path :d="PATHS[name]" /></svg>
</template>

<style scoped>
svg { flex: none; display: block; }
</style>
