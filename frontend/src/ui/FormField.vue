<script setup lang="ts">
import { useId } from 'vue'
import HelpTip from './HelpTip.vue'

defineProps<{ label: string; error?: string; hint?: string; tip?: string; group?: boolean }>()
const id = useId()
defineSlots<{ default(props: { id: string; 'aria-invalid': 'true' | undefined; 'aria-describedby': string }): unknown; hint(): unknown }>()
</script>

<template>
  <div class="field" :role="group ? 'group' : undefined" :aria-labelledby="group ? `${id}-l` : undefined" :data-invalid="group && error ? 'true' : undefined">
    <strong v-if="group" :id="`${id}-l`">{{ label }}</strong>
    <span v-else class="label"><label :for="id">{{ label }}</label><HelpTip v-if="tip" :text="tip" /></span>
    <slot v-bind="{ id, 'aria-invalid': error ? 'true' as const : undefined, 'aria-describedby': `${id}-e` }" />
    <span v-if="hint || $slots.hint" class="small"><slot name="hint">{{ hint }}</slot></span>
    <span :id="`${id}-e`" class="error" role="alert">{{ error }}</span>
  </div>
</template>

<style scoped>
.error:empty { display: none; }
</style>
