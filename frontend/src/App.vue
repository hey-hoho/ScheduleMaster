<script setup lang="ts">
import { useRoute } from 'vue-router'
import AppHeader from './ui/AppHeader.vue'
import DialogHost from './ui/DialogHost.vue'
import ToastHost from './ui/ToastHost.vue'

const route = useRoute()
</script>

<template>
  <RouterView v-if="route.meta.open" />
  <template v-else-if="route.matched.length">
    <AppHeader />
    <div id="trail" />
    <main id="main" class="page" tabindex="-1">
      <!-- Another task on the same page starts afresh -->
      <RouterView :key="route.path" />
    </main>
  </template>
  <ToastHost />
  <DialogHost />
</template>
