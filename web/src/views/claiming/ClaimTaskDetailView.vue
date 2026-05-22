<script setup lang="ts">
import type { ClaimSubmitResponse, ClaimTask, ClaimTaskRole } from '@/api/claiming'
import { ArrowDown, ArrowUp, CheckCircle2, Clock, ListPlus, RotateCcw } from 'lucide-vue-next'
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { getClaimServerTime, getClaimTask, submitClaim } from '@/api/claiming'
import { ApiError } from '@/api/client'
import ClaimRoleSlots from '@/components/claiming/ClaimRoleSlots.vue'
import EmptyState from '@/components/EmptyState.vue'
import ErrorState from '@/components/ErrorState.vue'
import LoadingState from '@/components/LoadingState.vue'
import Button from '@/components/ui/Button.vue'
import Card from '@/components/ui/Card.vue'
import CardContent from '@/components/ui/CardContent.vue'
import CardHeader from '@/components/ui/CardHeader.vue'
import CardTitle from '@/components/ui/CardTitle.vue'
import {
  destroyAliyunClaimCaptcha,
  initAliyunClaimCaptcha,
  isLocalClaimCaptchaStubBypassEnabled,
  preloadAliyunClaimCaptchaScript,
} from '@/lib/aliyunCaptcha'
import {
  canSelectClaimRolePreference,
  formatClaimCountdown,
  getClaimAttemptResultClass,
  getClaimAttemptResultLabel,
  getClaimRoleStatusLabel,
  getClaimTaskStatusClass,
  getClaimTaskStatusLabel,
  isClaimTaskOpen,
} from '@/lib/claiming'
import { formatDateTime } from '@/lib/display'

const route = useRoute()
const task = ref<ClaimTask | null>(null)
const loading = ref(false)
const error = ref<ApiError | null>(null)
const localError = ref('')
const selectedRoleIds = ref<number[]>([])
const claimResult = ref<ClaimSubmitResponse | null>(null)
const captchaPending = ref(false)
const submitting = ref(false)
const serverOffsetMs = ref(0)
const nowMs = ref(Date.now())
const captchaPreloaded = ref(false)
const captchaElementSelector = '#claim-captcha-element'
const captchaButtonSelector = '#claim-captcha-button'
const submittedCaptchaVerifyParams = new Set<string>()
let clockTimer: ReturnType<typeof window.setInterval> | null = null
let refreshTimer: ReturnType<typeof window.setInterval> | null = null

const claimTaskId = computed(() => Number(route.params.taskId))
const serverNowMs = computed(() => nowMs.value + serverOffsetMs.value)
const selectedRoles = computed(() => {
  const roles = task.value?.roles ?? []
  return selectedRoleIds.value
    .map(id => roles.find(role => role.taskRoleId === id))
    .filter((role): role is ClaimTaskRole => !!role)
})
const canSubmit = computed(() => {
  return !!task.value
    && selectedRoleIds.value.length > 0
    && isClaimTaskOpen(task.value, serverNowMs.value)
    && !captchaPending.value
    && !submitting.value
})
const claimButtonLabel = computed(() => {
  if (submitting.value) {
    return '提交中'
  }

  if (captchaPending.value) {
    return '验证码中'
  }

  if (selectedRoleIds.value.length === 0) {
    return '请添加志愿'
  }

  if (task.value && !isClaimTaskOpen(task.value, serverNowMs.value)) {
    const countdown = formatClaimCountdown(task.value, serverNowMs.value)
    return task.value.status === 'published'
      ? `${countdown} 后可抢`
      : countdown
  }

  return '抢活'
})

onMounted(() => {
  loadTask()
  clockTimer = window.setInterval(() => {
    nowMs.value = Date.now()
  }, 1000)
  refreshTimer = window.setInterval(loadTask, 20000)
})

onUnmounted(() => {
  if (clockTimer) {
    window.clearInterval(clockTimer)
  }

  if (refreshTimer) {
    window.clearInterval(refreshTimer)
  }

  destroyAliyunClaimCaptcha(captchaElementSelector, captchaButtonSelector)
})

watch(() => route.params.taskId, () => {
  selectedRoleIds.value = []
  claimResult.value = null
  localError.value = ''
  submittedCaptchaVerifyParams.clear()
  loadTask()
})

async function loadTask() {
  if (!Number.isFinite(claimTaskId.value) || claimTaskId.value <= 0) {
    error.value = new ApiError(404, '抢活任务不存在。')
    return
  }

  loading.value = true
  error.value = null
  try {
    const [time, response] = await Promise.all([
      getClaimServerTime(),
      getClaimTask(claimTaskId.value),
    ])
    serverOffsetMs.value = new Date(time.serverTime).getTime() - Date.now()
    nowMs.value = Date.now()
    task.value = response
    if (!captchaPending.value && !submitting.value) {
      selectedRoleIds.value = selectedRoleIds.value.filter(id =>
        response.roles.some(role => role.taskRoleId === id && canSelectClaimRolePreference(role.status)),
      )
    }

    if (isClaimTaskOpen(response, serverOffsetMs.value + Date.now())) {
      void preloadCaptcha()
    }
  }
  catch (loadError) {
    error.value = loadError instanceof ApiError
      ? loadError
      : new ApiError(0, '任务详情加载失败，请稍后重试。')
  }
  finally {
    loading.value = false
  }
}

async function preloadCaptcha() {
  if (captchaPreloaded.value || isLocalClaimCaptchaStubBypassEnabled()) {
    return
  }

  captchaPreloaded.value = true
  try {
    await preloadAliyunClaimCaptchaScript()
  }
  catch {
    captchaPreloaded.value = false
  }
}

function toggleRole(role: ClaimTaskRole) {
  claimResult.value = null
  localError.value = ''
  if (selectedRoleIds.value.includes(role.taskRoleId)) {
    selectedRoleIds.value = selectedRoleIds.value.filter(id => id !== role.taskRoleId)
    return
  }

  selectedRoleIds.value = [...selectedRoleIds.value, role.taskRoleId]
}

function moveRole(index: number, direction: -1 | 1) {
  const nextIndex = index + direction
  if (nextIndex < 0 || nextIndex >= selectedRoleIds.value.length) {
    return
  }

  const next = [...selectedRoleIds.value]
  const [item] = next.splice(index, 1)
  next.splice(nextIndex, 0, item)
  selectedRoleIds.value = next
}

async function startClaim() {
  if (!task.value || selectedRoleIds.value.length === 0) {
    localError.value = '请至少选择一个可抢职能。'
    return
  }

  if (!isClaimTaskOpen(task.value, serverNowMs.value)) {
    localError.value = '任务尚未开放，稍后再试。'
    return
  }

  localError.value = ''
  claimResult.value = null
  const roleIdsSnapshot = [...selectedRoleIds.value]
  captchaPending.value = true
  try {
    if (isLocalClaimCaptchaStubBypassEnabled()) {
      await submitWithCaptcha(`m4-stub-web-${Date.now()}`, roleIdsSnapshot)
      return
    }

    const instance = await initAliyunClaimCaptcha({
      element: captchaElementSelector,
      button: captchaButtonSelector,
      mode: 'popup',
      onSuccess: (captchaVerifyParam) => {
        void submitWithCaptcha(captchaVerifyParam, roleIdsSnapshot)
      },
      onFail: () => {
        captchaPending.value = false
        localError.value = '验证码未通过，请重试。'
      },
      onError: (errorInfo) => {
        captchaPending.value = false
        localError.value = errorInfo.msg || '验证码初始化失败，请稍后重试。'
      },
      onClose: () => {
        if (!submitting.value) {
          captchaPending.value = false
        }
      },
    })
    instance.show?.()
  }
  catch (captchaError) {
    captchaPending.value = false
    localError.value = captchaError instanceof Error
      ? captchaError.message
      : '验证码加载失败，请稍后重试。'
  }
}

async function submitWithCaptcha(captchaVerifyParam: string, roleIdsSnapshot: number[]) {
  if (!task.value) {
    return
  }

  if (submitting.value || submittedCaptchaVerifyParams.has(captchaVerifyParam)) {
    return
  }

  if (roleIdsSnapshot.length === 0) {
    captchaPending.value = false
    localError.value = '请至少选择一个可抢职能。'
    return
  }

  submittedCaptchaVerifyParams.add(captchaVerifyParam)
  submitting.value = true
  try {
    const response = await submitClaim(task.value.taskId, {
      captchaVerifyParam,
      clientTimeOffsetMs: serverOffsetMs.value,
      roleChoices: roleIdsSnapshot.map((taskRoleId, index) => ({
        taskRoleId,
        preferenceOrder: index + 1,
      })),
    })
    claimResult.value = response
    await loadTask()
  }
  catch (claimError) {
    localError.value = claimError instanceof ApiError
      ? claimError.message
      : '抢活提交失败，请稍后重试。'
  }
  finally {
    submitting.value = false
    captchaPending.value = false
    destroyAliyunClaimCaptcha(captchaElementSelector, captchaButtonSelector)
  }
}
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-wrap items-center justify-between gap-3">
      <RouterLink class="text-sm text-primary hover:underline" to="/claims">
        返回抢活大厅
      </RouterLink>
      <RouterLink class="text-sm text-primary hover:underline" to="/claims/attempts">
        查看抢活记录
      </RouterLink>
    </div>

    <LoadingState v-if="loading && !task" label="任务详情加载中" />
    <ErrorState v-else-if="error" :error="error" @retry="loadTask" />
    <EmptyState v-else-if="!task" title="任务不存在" description="这个抢活任务不可见或已被删除。" />

    <template v-else>
      <section class="rounded-lg border bg-card p-6">
        <div class="flex flex-col gap-5 lg:flex-row lg:items-start lg:justify-between">
          <div class="min-w-0">
            <div class="flex flex-wrap items-center gap-2 text-xs">
              <span class="rounded-md px-2 py-1" :class="getClaimTaskStatusClass(task.status)">
                {{ getClaimTaskStatusLabel(task.status) }}
              </span>
              <span v-if="task.isDemo" class="rounded-md bg-amber-500/10 px-2 py-1 text-amber-700">
                模拟体验
              </span>
              <span class="text-muted-foreground">任务 #{{ task.taskId }}</span>
            </div>
            <h1 class="mt-3 text-2xl font-semibold tracking-normal">
              {{ task.title }}
            </h1>
            <p v-if="task.description" class="mt-3 max-w-3xl text-sm leading-6 text-muted-foreground">
              {{ task.description }}
            </p>
          </div>
          <div class="rounded-md border bg-background p-4 text-sm">
            <p class="text-xs text-muted-foreground">
              开放状态
            </p>
            <p class="mt-2 flex items-center gap-2 font-semibold">
              <Clock :size="16" />
              {{ formatClaimCountdown(task, serverNowMs) }}
            </p>
          </div>
        </div>
      </section>

      <section class="grid gap-4 md:grid-cols-3">
        <div class="rounded-lg border bg-card p-4">
          <p class="text-xs text-muted-foreground">
            解锁时间
          </p>
          <p class="mt-2 text-sm font-medium">
            {{ formatDateTime(task.unlockAt) }}
          </p>
        </div>
        <div class="rounded-lg border bg-card p-4">
          <p class="text-xs text-muted-foreground">
            DDL
          </p>
          <p class="mt-2 text-sm font-medium">
            {{ formatDateTime(task.deadlineAt) }}
          </p>
        </div>
        <div class="rounded-lg border bg-card p-4">
          <p class="text-xs text-muted-foreground">
            字数
          </p>
          <p class="mt-2 text-sm font-medium">
            {{ task.wordCount ?? '-' }}
          </p>
        </div>
      </section>

      <Card>
        <CardHeader>
          <div class="flex flex-col gap-1 sm:flex-row sm:items-end sm:justify-between">
            <div>
              <CardTitle class="text-base">
                职能名额
              </CardTitle>
              <p class="mt-1 text-xs text-muted-foreground">
                点击职能添加到志愿列表，开放前也可以先选择；开放后再提交。
              </p>
            </div>
          </div>
        </CardHeader>
        <CardContent class="space-y-4">
          <ClaimRoleSlots
            :roles="task.roles"
            :selectable="!captchaPending && !submitting"
            :selected-ids="selectedRoleIds"
            @toggle="toggleRole"
          />
          <div class="rounded-md border bg-background p-4">
            <div class="flex items-center gap-2 text-sm font-medium">
              <ListPlus :size="16" />
              志愿列表
            </div>
            <div v-if="selectedRoles.length" class="mt-3 space-y-2">
              <div
                v-for="(role, index) in selectedRoles"
                :key="role.taskRoleId"
                class="flex flex-wrap items-center justify-between gap-3 rounded-md border p-3"
              >
                <div>
                  <p class="text-sm font-medium">
                    第 {{ index + 1 }} 志愿 · {{ role.roleLabel }}
                  </p>
                  <p class="mt-1 text-xs text-muted-foreground">
                    {{ getClaimRoleStatusLabel(role.status) }}
                  </p>
                </div>
                <div class="flex gap-2">
                  <Button variant="outline" size="icon" :disabled="index === 0" @click="moveRole(index, -1)">
                    <ArrowUp :size="16" />
                  </Button>
                  <Button variant="outline" size="icon" :disabled="index === selectedRoles.length - 1" @click="moveRole(index, 1)">
                    <ArrowDown :size="16" />
                  </Button>
                </div>
              </div>
            </div>
            <div v-else class="mt-3 rounded-md border border-dashed p-4 text-sm text-muted-foreground">
              点击上方职能，添加志愿
            </div>
          </div>

          <div v-if="claimResult" class="rounded-md border p-4" :class="getClaimAttemptResultClass(claimResult.result)">
            <div class="flex items-center gap-2 font-medium">
              <CheckCircle2 :size="18" />
              {{ getClaimAttemptResultLabel(claimResult.result) }}
            </div>
            <p class="mt-2 text-sm">
              attempt #{{ claimResult.attemptId }}
              <span v-if="claimResult.assignedTaskRoleId"> · 命中职能 #{{ claimResult.assignedTaskRoleId }}</span>
            </p>
          </div>
          <p v-if="localError" class="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive">
            {{ localError }}
          </p>

          <div id="claim-captcha-element" />
          <div class="flex flex-wrap items-center justify-between gap-3">
            <p class="text-xs text-muted-foreground">
              提交前会完成验证码校验，最终顺序以服务端收到请求为准。
            </p>
            <Button
              id="claim-captcha-button"
              class="min-w-28"
              :disabled="!canSubmit"
              @click="startClaim"
            >
              {{ claimButtonLabel }}
            </Button>
          </div>
        </CardContent>
      </Card>

      <div class="flex justify-end">
        <Button variant="outline" :disabled="loading" @click="loadTask">
          <RotateCcw :size="16" class="mr-2" />
          刷新任务状态
        </Button>
      </div>
    </template>
  </div>
</template>
