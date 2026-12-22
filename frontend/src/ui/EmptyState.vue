<script setup lang="ts">
import crab from '../assets/icon.png'
defineProps<{ title: string; text?: string }>()
</script>

<template>
  <div class="empty">
    <img :src="crab" alt="" class="crab" width="96" height="96" />
    <strong>{{ title }}</strong>
    <p v-if="text">{{ text }}</p>
    <div v-if="$slots.default" class="slot"><slot /></div>
  </div>
</template>

<style scoped>
.empty { text-align: center; padding: 20px 0 4px; }
.empty img { margin: 0 auto; }
.empty strong { display: block; font-size: 18px; margin-top: 10px; }
.empty p { margin-top: 4px; color: var(--muted); }
.slot { margin-top: 16px; }
</style>
