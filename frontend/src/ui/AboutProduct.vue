<script setup lang="ts">
import { computed } from 'vue'
import crab from '../assets/icon.png'
import logo from '../assets/logo-black.png'
import { session } from '../lib/session'
import { now, parts } from '../lib/time'
import LineIcon from './LineIcon.vue'

const HOME = 'https://github.com/hey-hoho/ScheduleMasterCore'
const FEATURES = [
  ['clock', '定时和延时', '按 Cron 规则定时运行，或在一段时间后运行一次。可以请求 HTTP 接口，也可以运行 .NET 程序包。'],
  ['nodes', '多节点高可用', '任务分配到多个节点，同一时刻只由一个节点运行。节点故障恢复后会自动重新加入。'],
  ['trace', '运行可追踪', '每次运行都留下结果、耗时和日志。运行失败时，邮件通知任务的监护人。'],
  ['link', '方便集成', '任务成功后自动触发后置任务。业务系统可以通过 REST API 创建和管理任务。'],
] as const
const LINKS = [['源代码', HOME], ['使用文档', `${HOME}/wiki`], ['反馈问题', `${HOME}/issues`]] as const
const year = computed(() => parts(now.value).year)
</script>

<template>
  <div class="intro">
    <div class="words">
      <img :src="logo" alt="ScheduleMaster" class="logo" />
      <p>开源的分布式任务调度系统，支持跨平台、多节点部署。</p>
      <strong v-if="session">版本 {{ session.version }}</strong>
    </div>
    <img :src="crab" alt="" class="crab" width="120" height="120" />
  </div>
  <ul class="features" aria-label="核心特性">
    <li v-for="[icon, title, text] in FEATURES" :key="title"><span class="tile"><LineIcon :name="icon" :size="22" /></span><h3>{{ title }}</h3><p>{{ text }}</p></li>
  </ul>
  <dl class="details">
    <div><dt>作者</dt><dd><a href="https://github.com/hey-hoho" target="_blank" rel="noopener noreferrer">HOHO</a><a class="mail" href="mailto:ao.he@foxmail.com">ao.he@foxmail.com</a></dd></div>
    <div><dt>运行环境</dt><dd>.NET 10</dd></div>
    <div><dt>支持的数据库</dt><dd>MySQL、SQL Server、PostgreSQL、Oracle</dd></div>
    <div><dt>开源协议</dt><dd><a href="https://www.apache.org/licenses/LICENSE-2.0" target="_blank" rel="noopener noreferrer">Apache License 2.0</a></dd></div>
  </dl>
  <div class="end">
    <span class="small">版权所有 © 2019-{{ year }} HOHO</span>
    <span class="links"><a v-for="[name, url] in LINKS" :key="url" :href="url" target="_blank" rel="noopener noreferrer">{{ name }}</a></span>
  </div>
</template>

<style scoped>
/* The crab stands on the beach, like on the login page */
.intro {
  display: flex; align-items: flex-end; justify-content: space-between; gap: 24px; padding: 0 32px 0 24px; border-radius: 8px;
  background: linear-gradient(var(--sea) calc(100% - 28px), var(--sand) 0);
}
.words { min-width: 0; padding: 24px 0 48px; }
.logo { display: block; height: 48px; width: auto; max-width: 100%; object-fit: contain; }
.words p { margin: 10px 0 2px; font-size: 15px; }
.crab { flex: none; margin-bottom: 14px; object-fit: contain; }
.features { list-style: none; margin: 16px 0 0; padding: 0; display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
.features li { padding: 16px; border: 1px solid var(--line); border-radius: 8px; }
.tile { display: flex; align-items: center; justify-content: center; width: 40px; height: 40px; border-radius: 8px; background: var(--pale); }
h3 { margin: 12px 0 4px; font-size: 15px; }
.features p { color: var(--muted); font-size: 13px; line-height: 1.65; }
.details { margin: 20px 0 0; display: grid; grid-template-columns: 1.2fr 0.8fr 2.1fr 1.3fr; gap: 12px 24px; }
dt { color: var(--muted); font-size: 13px; }
dd { margin: 0; font-weight: 500; overflow-wrap: anywhere; }
.mail { display: block; }
.end { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px 24px; margin-top: 16px; padding-top: 14px; border-top: 1px solid var(--line); }
.links { display: flex; flex-wrap: wrap; gap: 4px 20px; }
@media (max-width: 820px) {
  .features, .details { grid-template-columns: repeat(2, minmax(0, 1fr)); }
}
@media (max-width: 480px) {
  .intro { padding: 0 12px 0 16px; gap: 8px; }
  .words { padding: 16px 0 40px; }
  .logo { height: 36px; }
  .crab { width: 72px; height: 72px; }
  .features { grid-template-columns: minmax(0, 1fr); }
  /* The icon stands beside the words, which keeps the list short */
  .features li { display: grid; grid-template-columns: 40px minmax(0, 1fr); column-gap: 12px; padding: 12px; }
  .tile { grid-row: span 2; }
  h3 { margin: 0 0 2px; }
}
</style>
