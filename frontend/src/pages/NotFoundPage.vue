<script setup lang="ts">
import crab from '../assets/icon.png'
</script>

<template>
  <section class="card sea lost">
    <div class="text">
      <h1>找不到这个页面</h1>
      <p>链接可能写错了，或者这条数据已经删除。</p>
      <div class="row"><RouterLink class="btn cta" to="/">回到仪表盘</RouterLink><RouterLink class="btn" to="/tasks">查看任务列表</RouterLink></div>
    </div>
    <img :src="crab" alt="" class="crab offline" width="170" height="170" />
    <div class="sand" />
  </section>
</template>

<style scoped>
.lost { text-align: center; }
.text { padding: 56px 24px 0; }
h1 { font-size: 36px; }
p { margin: 8px 0 24px; font-size: 16px; }
.row { justify-content: center; }
img { margin: 48px auto 0; }
.sand { background: var(--sand); height: 70px; }
</style>
