<script setup lang="ts">
defineProps<{ /** The pages above this one, from the top */ up: [text: string, to: string][]; at: string }>()
</script>

<template>
  <!-- The bar stands above the page, right below the header -->
  <Teleport defer to="#trail">
    <nav class="trail" aria-label="面包屑">
      <ol>
        <li v-for="[text, to] in up" :key="to">
          <RouterLink :to="to" :title="text">
            <svg class="back" width="8" height="12" viewBox="0 0 8 12" aria-hidden="true"><path d="M6.5 1.5 2 6l4.5 4.5" /></svg>
            <span>{{ text }}</span>
          </RouterLink>
          <svg class="next" width="8" height="12" viewBox="0 0 8 12" aria-hidden="true"><path d="M1.5 1.5 6 6l-4.5 4.5" /></svg>
        </li>
        <li class="at"><span aria-current="page" :title="at">{{ at }}</span></li>
      </ol>
    </nav>
  </Teleport>
</template>

<style scoped>
.trail { background: #fff; border-bottom: 1px solid var(--line); padding: 0 24px; }
/* The words, not their padding, stand above the edge of the page */
ol { list-style: none; max-width: 1328px; margin: 0 auto; padding: 0; display: flex; align-items: center; min-height: 46px; }
li { display: flex; align-items: center; gap: 4px; margin-right: 4px; min-width: 0; }
a { padding: 6px 8px; border-radius: 6px; color: var(--muted); text-decoration: none; min-width: 0; }
a:hover { background: var(--page); color: var(--navy); }
span { display: block; max-width: 20em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
svg { flex: none; fill: none; stroke: var(--field); stroke-width: 2; stroke-linecap: round; stroke-linejoin: round; }
.back { display: none; stroke: currentColor; }
.at { flex: 0 1 auto; align-self: stretch; margin: 0 8px; }
.at span { line-height: 46px; font-weight: 700; box-shadow: inset 0 -3px var(--yellow); max-width: 30em; }
@media (max-width: 900px) { .trail { padding: 0 8px; } }
/* A phone has room for the way back only */
@media (max-width: 600px) {
  li:not(:nth-last-child(2)), .next { display: none; }
  a { display: flex; align-items: center; gap: 6px; min-height: 44px; color: var(--navy); font-weight: 500; }
  .back { display: block; }
}
</style>
