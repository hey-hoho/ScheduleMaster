<script setup lang="ts">
defineProps<{ text: string }>()
</script>

<template>
  <button type="button" class="tip" :aria-label="`说明：${text}`" :data-tip="text" @click.prevent>?</button>
</template>

<style scoped>
.tip {
  position: relative; flex: none; width: 20px; height: 20px; padding: 0; border: 1px solid var(--field); border-radius: 50%;
  background: #fff; font-size: 13px; font-weight: 700; line-height: 18px; color: var(--muted);
}
.tip::after {
  content: attr(data-tip); display: none; position: absolute; z-index: 20; left: -12px; top: calc(100% + 8px); width: max-content;
  max-width: 240px; background: var(--navy); color: #fff; border-radius: 6px; padding: 8px 12px; font-size: 13px; font-weight: 400;
  line-height: 1.6; text-align: left; white-space: normal;
}
.tip:hover::after, .tip:focus::after { display: block; }
</style>
