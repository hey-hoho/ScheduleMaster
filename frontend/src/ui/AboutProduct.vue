<script setup lang="ts">
import logo from '../assets/logo-black.png'
import { session } from '../lib/session'

const LINKS = [['源代码', 'github.com/hey-hoho/ScheduleMasterCore'], ['使用文档', 'github.com/hey-hoho/ScheduleMasterCore/wiki'], ['反馈问题', 'github.com/hey-hoho/ScheduleMasterCore/issues']] as const
</script>

<template>
  <div class="intro"><img :src="logo" alt="ScheduleMaster" class="logo" /><p>开源的分布式任务调度系统，支持跨平台、多节点部署。</p><strong v-if="session">版本 {{ session.version }}</strong></div>
  <div class="grid-2">
    <section><h3>产品信息</h3><dl class="facts"><div><dt>运行环境</dt><dd>.NET 10</dd></div><div><dt>支持的数据库</dt><dd>MySQL、SQL Server、PostgreSQL、Oracle</dd></div><div><dt>开源协议</dt><dd>Apache License 2.0</dd></div></dl></section>
    <section><h3>帮助与反馈</h3><dl class="facts"><div v-for="[name, url] in LINKS" :key="url"><dt>{{ name }}</dt><dd class="anywhere"><a :href="`https://${url}`" target="_blank" rel="noopener noreferrer">{{ url }}</a></dd></div></dl></section>
  </div>
</template>

<style scoped>
.intro { padding: 16px; margin-bottom: 16px; border-radius: 8px; background: var(--sea); }
.logo { display: block; height: 44px; width: auto; max-width: 100%; object-fit: contain; }
.intro p { margin: 6px 0 2px; }
h3 { margin: 0; font-size: 15px; }
.facts { margin-top: 4px; grid-template-columns: minmax(0, 1fr); }
</style>
