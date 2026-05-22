<script setup lang="ts">
import type { ClaimRoleKey, ClaimTask } from '@/api/claiming'
import { Clock, ListChecks, RefreshCw } from 'lucide-vue-next'
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { getClaimServerTime, getClaimTasks } from '@/api/claiming'
import { ApiError } from '@/api/client'
import ClaimRoleSlots from '@/components/claiming/ClaimRoleSlots.vue'
import EmptyState from '@/components/EmptyState.vue'
import ErrorState from '@/components/ErrorState.vue'
import LoadingState from '@/components/LoadingState.vue'
import PaginationControls from '@/components/PaginationControls.vue'
import Button from '@/components/ui/Button.vue'
import Card from '@/components/ui/Card.vue'
import CardContent from '@/components/ui/CardContent.vue'
import CardHeader from '@/components/ui/CardHeader.vue'
import CardTitle from '@/components/ui/CardTitle.vue'
import {
  claimRoleOptions,
  formatClaimCountdown,
  getClaimTaskStatusClass,
  getClaimTaskStatusLabel,
  toPageMeta,
} from '@/lib/claiming'
import { formatDateTime } from '@/lib/display'
import { defaultPageSize, readQueryNumber, readQueryString } from '@/lib/query'

const route = useRoute()
const router = useRouter()
const tasks = ref<ClaimTask[]>([])
const loading = ref(false)
const error = ref<ApiError | null>(null)
const includeDemo = ref(true)
const roleKey = ref<ClaimRoleKey | ''>('')
const page = ref({ page: 1, pageSize: defaultPageSize, total: 0 })
const serverOffsetMs = ref(0)
const nowMs = ref(Date.now())
let clockTimer: ReturnType<typeof window.setInterval> | null = null
let refreshTimer: ReturnType<typeof window.setInterval> | null = null

const pageMeta = computed(() => page.value)
const serverNowMs = computed(() => nowMs.value + serverOffsetMs.value)

onMounted(() => {
  loadPage()
  clockTimer = window.setInterval(() => {
    nowMs.value = Date.now()
  }, 1000)
  refreshTimer = window.setInterval(loadPage, 30000)
})

onUnmounted(() => {
  if (clockTimer) {
    window.clearInterval(clockTimer)
  }

  if (refreshTimer) {
    window.clearInterval(refreshTimer)
  }
})

watch(() => route.fullPath, loadPage)

async function loadPage() {
  includeDemo.value = readQueryString(route.query.include_demo) !== 'false'
  roleKey.value = readQueryString(route.query.role_key) as ClaimRoleKey | ''
  page.value = {
    page: readQueryNumber(route.query.page, 1),
    pageSize: readQueryNumber(route.query.page_size, defaultPageSize),
    total: page.value.total,
  }

  loading.value = true
  error.value = null
  try {
    const [time, response] = await Promise.all([
      getClaimServerTime(),
      getClaimTasks({
        includeDemo: includeDemo.value,
        roleKey: roleKey.value,
        page: page.value.page,
        pageSize: page.value.pageSize,
      }),
    ])
    serverOffsetMs.value = new Date(time.serverTime).getTime() - Date.now()
    nowMs.value = Date.now()
    tasks.value = response.items
    page.value = toPageMeta(response)
  }
  catch (loadError) {
    error.value = loadError instanceof ApiError
      ? loadError
      : new ApiError(0, '抢活大厅加载失败，请稍后重试。')
  }
  finally {
    loading.value = false
  }
}

function applyFilters() {
  router.push({
    path: '/claims',
    query: {
      include_demo: String(includeDemo.value),
      ...(roleKey.value ? { role_key: roleKey.value } : {}),
      page: '1',
      page_size: String(page.value.pageSize),
    },
  })
}

function changePage(nextPage: number) {
  router.push({
    path: '/claims',
    query: {
      include_demo: String(includeDemo.value),
      ...(roleKey.value ? { role_key: roleKey.value } : {}),
      page: String(nextPage),
      page_size: String(page.value.pageSize),
    },
  })
}
</script>

<template>
  <div class="space-y-6">
    <section class="rounded-lg border bg-card p-6">
      <div class="flex flex-col gap-5 lg:flex-row lg:items-end lg:justify-between">
        <div>
          <p class="text-sm text-muted-foreground">
            抢活模块
          </p>
          <h1 class="mt-2 text-2xl font-semibold tracking-normal">
            抢活大厅
          </h1>
          <p class="mt-3 max-w-2xl text-sm leading-6 text-muted-foreground">
            查看已发布任务、倒计时、职能名额和当前领取人。
          </p>
        </div>
        <div class="flex flex-wrap gap-2">
          <RouterLink to="/claims/mine">
            <Button variant="outline">
              <ListChecks :size="16" class="mr-2" />
              我的结果
            </Button>
          </RouterLink>
          <Button variant="outline" :disabled="loading" @click="loadPage">
            <RefreshCw :size="16" class="mr-2" />
            刷新
          </Button>
        </div>
      </div>
    </section>

    <section class="rounded-lg border bg-card p-4">
      <form class="flex flex-col gap-3 md:flex-row md:items-end" @submit.prevent="applyFilters">
        <label class="space-y-1 text-sm">
          <span class="text-muted-foreground">职能</span>
          <select
            v-model="roleKey"
            class="h-10 min-w-44 rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
          >
            <option value="">
              全部职能
            </option>
            <option v-for="role in claimRoleOptions" :key="role.key" :value="role.key">
              {{ role.label }}
            </option>
          </select>
        </label>
        <label class="inline-flex h-10 items-center gap-2 text-sm text-muted-foreground md:mt-6">
          <input v-model="includeDemo" class="size-4 rounded border" type="checkbox">
          包含 Demo
        </label>
        <Button class="md:mt-6">
          应用筛选
        </Button>
      </form>
    </section>

    <LoadingState v-if="loading && tasks.length === 0" label="抢活任务加载中" />
    <ErrorState v-else-if="error" :error="error" @retry="loadPage" />
    <EmptyState v-else-if="tasks.length === 0" title="暂无可见抢活任务" description="可以稍后刷新，或让管理员发布新的抢活任务。" />

    <section v-else class="space-y-4">
      <Card v-for="task in tasks" :key="task.taskId">
        <CardHeader>
          <div class="flex flex-wrap items-center gap-2 text-xs">
            <span class="rounded-md px-2 py-1" :class="getClaimTaskStatusClass(task.status)">
              {{ getClaimTaskStatusLabel(task.status) }}
            </span>
            <span v-if="task.isDemo" class="rounded-md bg-amber-500/10 px-2 py-1 text-amber-700">
              模拟体验
            </span>
            <span class="text-muted-foreground">任务 #{{ task.taskId }}</span>
          </div>
          <CardTitle class="text-lg">
            {{ task.title }}
          </CardTitle>
        </CardHeader>
        <CardContent class="space-y-4">
          <p v-if="task.description" class="text-sm leading-6 text-muted-foreground">
            {{ task.description }}
          </p>
          <div class="grid gap-3 text-sm md:grid-cols-3">
            <div class="rounded-md border bg-background p-3">
              <p class="text-xs text-muted-foreground">
                解锁倒计时
              </p>
              <p class="mt-1 flex items-center gap-2 font-medium">
                <Clock :size="16" />
                {{ formatClaimCountdown(task, serverNowMs) }}
              </p>
            </div>
            <div class="rounded-md border bg-background p-3">
              <p class="text-xs text-muted-foreground">
                解锁时间
              </p>
              <p class="mt-1 font-medium">
                {{ formatDateTime(task.unlockAt) }}
              </p>
            </div>
            <div class="rounded-md border bg-background p-3">
              <p class="text-xs text-muted-foreground">
                字数 / DDL
              </p>
              <p class="mt-1 font-medium">
                {{ task.wordCount ?? '-' }} 字 · {{ formatDateTime(task.deadlineAt) }}
              </p>
            </div>
          </div>
          <ClaimRoleSlots :roles="task.roles" compact />
          <div class="flex justify-end">
            <RouterLink :to="`/claims/${task.taskId}`">
              <Button>
                查看并抢活
              </Button>
            </RouterLink>
          </div>
        </CardContent>
      </Card>
      <PaginationControls :page="pageMeta" @change="changePage" />
    </section>
  </div>
</template>
