<script setup lang="ts">
import { ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import AppHeader from './ui/AppHeader.vue'
import DialogHost from './ui/DialogHost.vue'
import ToastHost from './ui/ToastHost.vue'

const route = useRoute()
const main = ref<HTMLElement>()
// The keys that scroll work on what has the focus, and the window itself does not scroll
watch(main, (el) => { if (el && document.activeElement === document.body) el.focus({ preventScroll: true }) }, { flush: 'post' })
</script>

<template>
  <RouterView v-if="route.meta.open" />
  <div v-else-if="route.matched.length" class="frame">
    <AppHeader />
    <!-- The header stays; only this part scrolls -->
    <div id="body">
      <div id="trail" />
      <main id="main" ref="main" class="page" tabindex="-1">
        <!-- Another task on the same page starts afresh -->
        <RouterView :key="route.path" />
      </main>
    </div>
  </div>
  <ToastHost />
  <DialogHost />
</template>
