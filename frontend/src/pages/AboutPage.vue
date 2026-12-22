<script setup lang="ts">
import crab from '../assets/icon.png'
import logo from '../assets/logo-black.png'
import { session } from '../lib/session'

const LINKS = [['源代码', 'github.com/hey-hoho/ScheduleMasterCore'], ['使用文档', 'github.com/hey-hoho/ScheduleMasterCore/wiki'], ['反馈问题', 'github.com/hey-hoho/ScheduleMasterCore/issues']] as const
</script>

<template>
  <div class="head"><h1>关于产品</h1><RouterLink class="btn" to="/changes">查看新变化</RouterLink></div>
  <section class="card sea intro">
    <div class="text"><img :src="crab" alt="" width="150" height="150" /><div><img :src="logo" alt="ScheduleMaster" class="logo" /><p>开源的分布式任务调度系统，支持跨平台、多节点部署。</p><strong v-if="session">版本 {{ session.version }}</strong></div></div>
    <div class="sand" />
  </section>
  <div class="grid-2">
    <section class="card"><h2>产品信息</h2><dl class="facts"><div><dt>运行环境</dt><dd>.NET 10</dd></div><div><dt>支持的数据库</dt><dd>MySQL、SQL Server、PostgreSQL、Oracle</dd></div><div><dt>开源协议</dt><dd>Apache License 2.0</dd></div></dl></section>
    <section class="card"><h2>帮助与反馈</h2><dl class="facts"><div v-for="[name, url] in LINKS" :key="url"><dt>{{ name }}</dt><dd><a :href="`https://${url}`" target="_blank" rel="noopener noreferrer">{{ url }}</a></dd></div></dl></section>
  </div>
</template>

<style scoped>
.text { display: flex; flex-wrap: wrap; align-items: center; gap: 16px 32px; padding: 32px 32px 0; }
.text > img { object-fit: contain; }
.logo { height: 52px; width: auto; max-width: 100%; object-fit: contain; }
.text p { margin: 12px 0 4px; font-size: 18px; }
.sand { height: 48px; background: var(--sand); }
.facts { margin-top: 8px; grid-template-columns: minmax(0, 1fr); }
</style>
