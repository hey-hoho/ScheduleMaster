<script setup lang="ts">
/** The highlights of CHANGELOG.md for the people who use the pages */
const VERSIONS: { version: string; note: string; groups: [string, string[]][] }[] = [
  { version: '3.0.0', note: '当前版本', groups: [
    ['新增', [
      '全新的界面：仪表盘会列出需要处理的事，任务列表能看到每个任务一整天的运行时刻',
      '创建任务时可以用 Cron 生成器选择运行时间，并预览接下来几次运行',
      '可以在页面上修改自己的密码',
      '用初始密码登录后，必须先修改密码才能使用其他功能',
      '可以设置系统日志和运行记录的保留天数，过期后自动清理。新安装时系统日志默认保留 90 天',
      '可以发送测试邮件，检查告警邮件的配置',
      '启动 worker 程序就会自动加入；崩溃、断网或重启后会自动恢复，不用再手动连接',
      '节点列表可以看到主机 ID、在线时间和任务数',
      '支持 Oracle 数据库',
      '任务锁可以改用 Redis',
    ]],
    ['改进', ['升级到 .NET 10', '程序包有变化时才重新下载', '日志很多时，查看单个任务的日志更快', '延时任务分配给多个节点时，一个节点停止后由其他节点接着执行', '用更安全的方式保存密码，原来的密码和接口密钥不变', '节点太忙时，到时间的任务最多等 60 秒再运行，原来只等 5 秒，等待时间可以配置', '同一任务重叠运行时，记录为互斥取消，不再算作成功', 'HTTP 任务的响应状态码不是 2xx 时，记为运行失败并通知监护人，不再算作成功']],
    ['修复', ['到时间没能及时开始的运行会留下记录和原因，不再没有任何提示', '更新程序包后，不用再重启节点', '节点崩溃后会自动释放任务锁，任务可以继续运行', '系统日志列表可以翻到 600 条以前的记录', '可以同时按监护人和节点筛选任务', '节点重启后，延时任务会接着等剩下的时间，停机期间到期的会马上补上', '后置任务和前一个任务不在同一个节点上时，也会触发', '多个节点的时钟不一致时，任务不会重复运行']],
  ] },
  { version: '2.2', note: '2020-10-18', groups: [['新增', ['支持 SQL Server 和 PostgreSQL，自动创建数据表', '每个节点可以设置任务并发量']], ['改进', ['优化运行统计']]] },
]
</script>

<template>
  <section class="before"><h3>升级到 3.0.0 之前</h3><ul><li>主节点和工作节点都要安装 .NET 10 运行环境</li><li>引用 ScheduleMaster 包的任务程序要改为 .NET 10</li><li>Oracle 需要 19c 或更高版本</li><li>工作节点的容器端口从 80 改为 8080</li></ul></section>
  <section v-for="v in VERSIONS" :key="v.version" class="version">
    <div class="title"><h3>{{ v.version }}</h3><span class="muted">{{ v.note }}</span></div>
    <template v-for="[name, lines] in v.groups" :key="name"><h4>{{ name }}</h4><ul><li v-for="x in lines" :key="x">{{ x }}</li></ul></template>
  </section>
</template>

<style scoped>
.before { background: var(--pale); border-radius: 8px; padding: 12px 16px; }
.before h3 { margin: 0 0 4px; font-size: 15px; }
.version { padding-top: 16px; }
.version + .version { margin-top: 16px; border-top: 1px solid var(--line); }
.title { display: flex; flex-wrap: wrap; align-items: baseline; gap: 12px; }
.title h3 { margin: 0; font: 700 20px/1.3 var(--num); }
h4 { margin: 10px 0 2px; font-size: 14px; }
ul { margin: 0; padding-left: 20px; line-height: 1.8; }
</style>
