<script setup lang="ts">
import { watch } from 'vue'
import { api, type User } from '../lib/api'
import { ask, report, toast } from '../lib/feedback'
import { when } from '../lib/format'
import { session } from '../lib/session'
import { useLoad, useQuery, useTyped } from '../lib/use'
import EmptyState from '../ui/EmptyState.vue'
import LoadState from '../ui/LoadState.vue'
import PagerBar from '../ui/PagerBar.vue'
import StatusTag from '../ui/StatusTag.vue'

const { query, set, clear } = useQuery({ name: '', page: '1', size: '20' })
const name = useTyped(() => query.name, (value) => set({ name: value }))
const { data, message, reload } = useLoad(() => api.users({ name: query.name, page: Number(query.page), size: Number(query.size) }))
watch(query, () => reload())
const call = (u: User) => u.realName || u.userName

async function enable(u: User) {
  try { await api.userAction(u.id, 'enable'); toast('ok', `“${call(u)}”已启用`) } catch (e) { report(e, '没有启用成功') }
  await reload(true)
}
async function disable(u: User) {
  if (await ask({ kind: 'warn', red: false, title: `禁用“${call(u)}”？`, list: ['这个用户不能再登录，也不能调用接口', '已经创建的任务照常运行', '之后可以随时重新启用'], ok: '禁用用户', doing: '正在禁用…', work: () => api.userAction(u.id, 'disable') })) toast('ok', `“${call(u)}”已禁用`)
  await reload(true)
}
async function reset(u: User) {
  if (await ask({ kind: 'warn', title: `重置“${call(u)}”的密码？`, list: ['密码会变成系统配置的初始密码', '用这个账号调用接口的程序，要换成新的密钥', '对方用初始密码登录后，必须先修改密码'], ok: '重置密码', doing: '正在重置…', work: () => api.userAction(u.id, 'reset-password') })) toast('ok', '密码已重置', `“${call(u)}”可以用初始密码登录了`)
}
async function remove(u: User) {
  if (await ask({ kind: 'warn', title: `删除用户“${call(u)}”？`, list: ['这个用户不能再登录，也不能调用接口', '不会再收到任务告警邮件，正在运行的任务要重新启动后才生效'], ok: '删除用户', doing: '正在删除…', work: () => api.deleteUser(u.id) })) toast('ok', `用户“${call(u)}”已删除`)
  await reload(true)
}
</script>

<template>
  <div class="head"><h1>账号管理</h1><RouterLink class="btn cta" to="/users/new">创建用户</RouterLink></div>
  <section class="card" aria-label="用户列表">
    <div class="between top"><span>{{ data ? `共 ${data.all} 个用户${data.locked ? `，${data.locked} 个已锁定` : ''}` : '' }}</span><label>查找<input v-model="name" class="input" type="search" placeholder="用户名或姓名" /></label></div>
    <LoadState v-if="message || !data" :message="message" title="用户加载失败" @retry="reload()" />
    <EmptyState v-else-if="!data.rows.length" title="没有符合条件的用户" text="换个关键字，或者清空筛选条件再试。"><button type="button" class="btn" @click="clear">清空筛选条件</button></EmptyState>
    <template v-else>
      <div class="scroll">
        <table class="table" style="min-width: 960px">
          <thead><tr><th scope="col" style="width: 19%">用户</th><th scope="col" style="width: 15%">联系电话</th><th scope="col" style="width: 15%">上次登录</th><th scope="col" style="width: 15%">创建时间</th><th scope="col" style="width: 10%">状态</th><th scope="col" class="right" style="width: 26%">操作</th></tr></thead>
          <tbody>
            <tr v-for="u in data.rows" :key="u.id">
              <th scope="row"><strong class="name">{{ call(u) }}</strong><span class="small">{{ u.userName }}</span></th>
              <td>{{ u.phone || '-' }}</td><td><span class="num">{{ when(u.lastLogin, '还没有登录') }}</span></td><td><span class="num">{{ u.createTime.slice(0, 16) }}</span></td>
              <td><StatusTag of="user" :value="u.status" /></td>
              <td>
                <div class="actions">
                  <RouterLink class="link" :to="`/users/${u.id}`">编辑</RouterLink>
                  <template v-if="u.id !== session?.id">
                    <button v-if="u.status === 1" type="button" class="link" @click="disable(u)">禁用</button><button v-else type="button" class="link" @click="enable(u)">启用</button>
                    <button type="button" class="link" @click="reset(u)">重置密码</button><button type="button" class="link danger" @click="remove(u)">删除</button>
                  </template>
                  <RouterLink v-else class="link" to="/password">修改密码</RouterLink>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <PagerBar :total="data.total" :page="Number(query.page)" :size="Number(query.size)" @change="(page, size) => set({ page: String(page), size: String(size) })" />
    </template>
  </section>
</template>

<style scoped>
.top { padding-bottom: 12px; color: var(--muted); }
.top label { display: flex; align-items: center; gap: 8px; white-space: nowrap; max-width: 100%; }
.top .input { width: 220px; height: var(--button); color: var(--navy); }
</style>
