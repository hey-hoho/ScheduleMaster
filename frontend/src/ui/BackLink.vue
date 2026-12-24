<script setup lang="ts">
import { useRouter } from 'vue-router'

const props = defineProps<{ /** The page above this one */ to: string }>()
const router = useRouter()

/** Go back in the history when that leads to a list or the page above, so that filters and the page of the list are kept */
function go(e: MouseEvent, navigate: (e: MouseEvent) => unknown) {
  const last = history.state?.back
  const from = typeof last === 'string' ? router.resolve(last) : undefined
  const plain = !e.button && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.altKey
  if (!plain || !from || (from.path !== from.meta.nav && from.path !== props.to)) return navigate(e)
  e.preventDefault()
  router.back()
}
</script>

<template>
  <RouterLink v-slot="{ href, navigate }" :to="to" custom><a class="btn" :href="href" @click="go($event, navigate)">返回</a></RouterLink>
</template>
