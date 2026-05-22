<script setup lang="ts">
import type { ClaimAttempt, ClaimAttemptAudit, ClaimAttemptResult } from '@/api/claiming'
import { ClipboardList, ShieldAlert } from 'lucide-vue-next'
import { computed, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { getClaimAdminAttempts, getClaimAttempts } from '@/api/claiming'
import { ApiError } from '@/api/client'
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
  claimAttemptResultOptions,
  getClaimAttemptResultClass,
  getClaimAttemptResultLabel,
  getClaimChoiceResultLabel,
} from '@/lib/claiming'
import { formatDateTime } from '@/lib/display'
import { defaultPageSize, readQueryNumber, readQueryString } from '@/lib/query'

type AttemptRow = ClaimAttempt | ClaimAttemptAudit

const route = useRoute()
const router = useRouter()
const attempts = ref<AttemptRow[]>([])
const loading = ref(false)
const error = ref<ApiError | null>(null)
const page = ref({ page: 1, pageSize: defaultPageSize, total: 0 })
const taskIdText = ref('')
const userIdText = ref('')
const result = ref<ClaimAttemptResult | ''>('')

const isAdmin = computed(() => route.meta.claimAudit === true)
const pageMeta = computed(() => page.value)

onMounted(loadPage)
watch(() => route.fullPath, loadPage)

async function loadPage() {
  taskIdText.value = readQueryString(route.query.task_id)
  userIdText.value = readQueryString(route.query.user_id)
  result.value = readQueryString(route.query.result) as ClaimAttemptResult | ''
  page.value = {
    page: readQueryNumber(route.query.page, 1),
    pageSize: readQueryNumber(route.query.page_size, defaultPageSize),
    total: page.value.total,
  }

  loading.value = true
  error.value = null
  try {
    const request = {
      taskId: readPositiveNumber(taskIdText.value),
      userId: readPositiveNumber(userIdText.value),
      result: result.value,
      page: page.value.page,
      pageSize: page.value.pageSize,
    }
    const response = isAdmin.value
      ? await getClaimAdminAttempts(request)
      : await getClaimAttempts(request)
    attempts.value = response.items
    page.value = {
      page: response.page,
      pageSize: response.pageSize,
      total: response.total,
    }
  }
  catch (loadError) {
    error.value = loadError instanceof ApiError
      ? loadError
      : new ApiError(0, '抢活记录加载失败，请稍后重试。')
  }
  finally {
    loading.value = false
  }
}

function applyFilters() {
  router.push({
    path: isAdmin.value ? '/admin/claiming/attempts' : '/claims/attempts',
    query: buildQuery(1),
  })
}

function changePage(nextPage: number) {
  router.push({
    path: isAdmin.value ? '/admin/claiming/attempts' : '/claims/attempts',
    query: buildQuery(nextPage),
  })
}

function buildQuery(nextPage: number) {
  return {
    ...(taskIdText.value.trim() ? { task_id: taskIdText.value.trim() } : {}),
    ...(userIdText.value.trim() ? { user_id: userIdText.value.trim() } : {}),
    ...(result.value ? { result: result.value } : {}),
    page: String(nextPage),
    page_size: String(page.value.pageSize),
  }
}

function readPositiveNumber(value: string) {
  const parsed = Number(value)
  return Number.isInteger(parsed) && parsed > 0 ? parsed : undefined
}

function isAuditAttempt(attempt: AttemptRow): attempt is ClaimAttemptAudit {
  return 'clientIp' in attempt
}
</script>

<template>
  <div class="space-y-6">
    <section class="rounded-lg border bg-card p-6">
      <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
        <div>
          <p class="text-sm text-muted-foreground">
            {{ isAdmin ? '抢活审计' : '抢活模块' }}
          </p>
          <h1 class="mt-2 text-2xl font-semibold tracking-normal">
            {{ isAdmin ? '抢活审计日志' : '抢活记录' }}
          </h1>
          <p class="mt-3 max-w-2xl text-sm leading-6 text-muted-foreground">
            {{ isAdmin ? '查看同租户抢活尝试和验证码排障字段。' : '查看同租户所有抢活尝试、志愿顺序和判定结果。' }}
          </p>
        </div>
        <RouterLink :to="isAdmin ? '/admin/claiming/tasks' : '/claims'">
          <Button variant="outline">
            {{ isAdmin ? '任务管理' : '返回大厅' }}
          </Button>
        </RouterLink>
      </div>
    </section>

    <section class="rounded-lg border bg-card p-4">
      <form class="grid gap-3 md:grid-cols-[1fr_1fr_1fr_auto]" @submit.prevent="applyFilters">
        <label class="space-y-1 text-sm">
          <span class="text-muted-foreground">任务 ID</span>
          <input
            v-model="taskIdText"
            class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
            inputmode="numeric"
            placeholder="全部任务"
          >
        </label>
        <label class="space-y-1 text-sm">
          <span class="text-muted-foreground">用户 ID</span>
          <input
            v-model="userIdText"
            class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
            inputmode="numeric"
            placeholder="全部用户"
          >
        </label>
        <label class="space-y-1 text-sm">
          <span class="text-muted-foreground">结果</span>
          <select
            v-model="result"
            class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
          >
            <option value="">
              全部结果
            </option>
            <option v-for="item in claimAttemptResultOptions" :key="item.key" :value="item.key">
              {{ item.label }}
            </option>
          </select>
        </label>
        <Button class="self-end">
          筛选
        </Button>
      </form>
    </section>

    <LoadingState v-if="loading && attempts.length === 0" label="抢活记录加载中" />
    <ErrorState v-else-if="error" :error="error" @retry="loadPage" />
    <EmptyState v-else-if="attempts.length === 0" title="暂无抢活记录" description="有用户提交抢活后，这里会展示完整判定过程。" />

    <section v-else class="space-y-4">
      <Card v-for="attempt in attempts" :key="attempt.attemptId">
        <CardHeader>
          <div class="flex flex-wrap items-center gap-2 text-xs">
            <span class="rounded-md px-2 py-1" :class="getClaimAttemptResultClass(attempt.result)">
              {{ getClaimAttemptResultLabel(attempt.result) }}
            </span>
            <span class="text-muted-foreground">到达序号 #{{ attempt.arrivalSequence }}</span>
            <span class="text-muted-foreground">attempt #{{ attempt.attemptId }}</span>
          </div>
          <CardTitle class="text-base">
            {{ attempt.taskTitle }}
          </CardTitle>
        </CardHeader>
        <CardContent class="space-y-4">
          <div class="grid gap-3 text-sm md:grid-cols-4">
            <div>
              <p class="text-xs text-muted-foreground">
                用户
              </p>
              <p class="mt-1 font-medium">
                {{ attempt.user.nickname }} · #{{ attempt.user.userId }}
              </p>
            </div>
            <div>
              <p class="text-xs text-muted-foreground">
                收到时间
              </p>
              <p class="mt-1 font-medium">
                {{ formatDateTime(attempt.receivedAt) }}
              </p>
            </div>
            <div>
              <p class="text-xs text-muted-foreground">
                判定时间
              </p>
              <p class="mt-1 font-medium">
                {{ formatDateTime(attempt.decidedAt) }}
              </p>
            </div>
            <div>
              <p class="text-xs text-muted-foreground">
                命中职能
              </p>
              <p class="mt-1 font-medium">
                {{ attempt.assignedRoleLabel || '-' }}
              </p>
            </div>
          </div>

          <div class="space-y-2">
            <p class="text-sm font-medium">
              志愿判定
            </p>
            <div class="flex flex-wrap gap-2">
              <span
                v-for="choice in attempt.roleChoices"
                :key="`${attempt.attemptId}-${choice.preferenceOrder}`"
                class="rounded-md border bg-background px-3 py-2 text-xs"
              >
                {{ choice.preferenceOrder }}. {{ choice.roleLabel }} · {{ getClaimChoiceResultLabel(choice.result) }}
              </span>
            </div>
          </div>

          <div v-if="isAdmin && isAuditAttempt(attempt)" class="rounded-md border bg-background p-4">
            <div class="mb-3 flex items-center gap-2 text-sm font-medium">
              <ShieldAlert :size="16" />
              审计字段
            </div>
            <div class="grid gap-3 break-all text-xs md:grid-cols-3">
              <p><span class="text-muted-foreground">IP：</span>{{ attempt.clientIp || '-' }}</p>
              <p><span class="text-muted-foreground">trace：</span>{{ attempt.traceId || '-' }}</p>
              <p><span class="text-muted-foreground">RequestId：</span>{{ attempt.captchaRequestId || '-' }}</p>
              <p><span class="text-muted-foreground">Code：</span>{{ attempt.captchaCode || '-' }}</p>
              <p><span class="text-muted-foreground">VerifyCode：</span>{{ attempt.captchaVerifyCode || '-' }}</p>
              <p><span class="text-muted-foreground">CertifyId：</span>{{ attempt.captchaCertifyId || '-' }}</p>
            </div>
            <p class="mt-3 text-xs text-muted-foreground">
              {{ attempt.diagnosticSummary || '暂无排障摘要' }}
            </p>
          </div>

          <div class="flex justify-end">
            <RouterLink :to="`/claims/${attempt.taskId}`">
              <Button variant="outline" size="sm">
                <ClipboardList :size="15" class="mr-2" />
                打开任务
              </Button>
            </RouterLink>
          </div>
        </CardContent>
      </Card>
      <PaginationControls :page="pageMeta" @change="changePage" />
    </section>
  </div>
</template>
