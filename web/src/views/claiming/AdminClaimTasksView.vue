<script setup lang="ts">
import type { ClaimRoleKey, ClaimTask, ClaimTaskStatus } from '@/api/claiming'
import { Ban, Pencil, Save, Send, X } from 'lucide-vue-next'
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import {
  cancelClaimTask,
  createClaimTask,
  getClaimTasks,
  publishClaimTask,
  updateClaimTask,
} from '@/api/claiming'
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
  getClaimTaskStatusClass,
  getClaimTaskStatusLabel,
  toPageMeta,
} from '@/lib/claiming'
import { formatDateTime } from '@/lib/display'
import { defaultPageSize, readQueryNumber, readQueryString } from '@/lib/query'

interface TaskFormState {
  title: string
  description: string
  wordCount: string
  deadlineAt: string
  unlockAt: string
  roleKeys: ClaimRoleKey[]
}

const route = useRoute()
const router = useRouter()
const tasks = ref<ClaimTask[]>([])
const loading = ref(false)
const saving = ref(false)
const actingTaskId = ref<number | null>(null)
const error = ref<ApiError | null>(null)
const formError = ref('')
const includeDemo = ref(false)
const status = ref<ClaimTaskStatus | ''>('')
const page = ref({ page: 1, pageSize: defaultPageSize, total: 0 })
const editingTaskId = ref<number | null>(null)
const form = reactive<TaskFormState>({
  title: '',
  description: '',
  wordCount: '',
  deadlineAt: '',
  unlockAt: '',
  roleKeys: claimRoleOptions.map(item => item.key),
})

const pageMeta = computed(() => page.value)
const isEditing = computed(() => editingTaskId.value !== null)

onMounted(loadPage)
watch(() => route.fullPath, loadPage)

async function loadPage() {
  includeDemo.value = readQueryString(route.query.include_demo) === 'true'
  status.value = readQueryString(route.query.status) as ClaimTaskStatus | ''
  page.value = {
    page: readQueryNumber(route.query.page, 1),
    pageSize: readQueryNumber(route.query.page_size, defaultPageSize),
    total: page.value.total,
  }

  loading.value = true
  error.value = null
  try {
    const response = await getClaimTasks({
      includeDemo: includeDemo.value,
      status: status.value,
      page: page.value.page,
      pageSize: page.value.pageSize,
    })
    tasks.value = response.items
    page.value = toPageMeta(response)
  }
  catch (loadError) {
    error.value = loadError instanceof ApiError
      ? loadError
      : new ApiError(0, '抢活任务加载失败，请稍后重试。')
  }
  finally {
    loading.value = false
  }
}

function applyFilters() {
  router.push({
    path: '/admin/claiming/tasks',
    query: buildQuery(1),
  })
}

function changePage(nextPage: number) {
  router.push({
    path: '/admin/claiming/tasks',
    query: buildQuery(nextPage),
  })
}

function buildQuery(nextPage: number) {
  return {
    include_demo: String(includeDemo.value),
    ...(status.value ? { status: status.value } : {}),
    page: String(nextPage),
    page_size: String(page.value.pageSize),
  }
}

function toggleRoleKey(roleKey: ClaimRoleKey) {
  if (form.roleKeys.includes(roleKey)) {
    form.roleKeys = form.roleKeys.filter(item => item !== roleKey)
    return
  }

  form.roleKeys = claimRoleOptions
    .map(item => item.key)
    .filter(item => item === roleKey || form.roleKeys.includes(item))
}

function startCreate() {
  editingTaskId.value = null
  resetForm()
}

function startEdit(task: ClaimTask) {
  editingTaskId.value = task.taskId
  form.title = task.title
  form.description = task.description ?? ''
  form.wordCount = task.wordCount ? String(task.wordCount) : ''
  form.deadlineAt = toLocalInputValue(task.deadlineAt)
  form.unlockAt = toLocalInputValue(task.unlockAt)
  form.roleKeys = task.roles.map(role => role.roleKey)
  formError.value = ''
  window.scrollTo({ top: 0, behavior: 'smooth' })
}

function resetForm() {
  form.title = ''
  form.description = ''
  form.wordCount = ''
  form.deadlineAt = ''
  form.unlockAt = ''
  form.roleKeys = claimRoleOptions.map(item => item.key)
  formError.value = ''
}

async function submitForm() {
  const payload = readFormPayload()
  if (!payload) {
    return
  }

  saving.value = true
  formError.value = ''
  try {
    if (editingTaskId.value) {
      await updateClaimTask(editingTaskId.value, payload)
    }
    else {
      await createClaimTask(payload)
    }

    resetForm()
    editingTaskId.value = null
    await loadPage()
  }
  catch (saveError) {
    formError.value = saveError instanceof ApiError
      ? saveError.message
      : '保存失败，请稍后重试。'
  }
  finally {
    saving.value = false
  }
}

async function publishTask(task: ClaimTask) {
  await runTaskAction(task.taskId, () => publishClaimTask(task.taskId))
}

async function cancelTask(task: ClaimTask) {
  await runTaskAction(task.taskId, () => cancelClaimTask(task.taskId))
}

async function runTaskAction(taskId: number, action: () => Promise<ClaimTask>) {
  actingTaskId.value = taskId
  error.value = null
  try {
    await action()
    await loadPage()
  }
  catch (actionError) {
    error.value = actionError instanceof ApiError
      ? actionError
      : new ApiError(0, '任务操作失败，请稍后重试。')
  }
  finally {
    actingTaskId.value = null
  }
}

function readFormPayload() {
  const title = form.title.trim()
  if (!title) {
    formError.value = '请填写任务标题。'
    return null
  }

  if (!form.unlockAt) {
    formError.value = '请设置解锁时间。'
    return null
  }

  if (form.roleKeys.length === 0) {
    formError.value = '请至少选择一个职能。'
    return null
  }

  const wordCount = form.wordCount.trim() ? Number(form.wordCount) : null
  if (wordCount !== null && (!Number.isInteger(wordCount) || wordCount <= 0)) {
    formError.value = '字数必须是正整数。'
    return null
  }

  return {
    title,
    description: form.description.trim() || null,
    wordCount,
    deadlineAt: form.deadlineAt ? new Date(form.deadlineAt).toISOString() : null,
    unlockAt: new Date(form.unlockAt).toISOString(),
    roleKeys: form.roleKeys,
  }
}

function toLocalInputValue(value: string | null) {
  if (!value) {
    return ''
  }

  const date = new Date(value)
  const offsetMs = date.getTimezoneOffset() * 60000
  return new Date(date.getTime() - offsetMs).toISOString().slice(0, 16)
}
</script>

<template>
  <div class="space-y-6">
    <section class="rounded-lg border bg-card p-6">
      <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
        <div>
          <p class="text-sm text-muted-foreground">
            管理后台
          </p>
          <h1 class="mt-2 text-2xl font-semibold tracking-normal">
            抢活任务管理
          </h1>
          <p class="mt-3 max-w-2xl text-sm leading-6 text-muted-foreground">
            创建草稿、编辑未发布任务，并控制任务发布或取消。
          </p>
        </div>
        <RouterLink to="/admin/claiming/attempts">
          <Button variant="outline">
            审计日志
          </Button>
        </RouterLink>
      </div>
    </section>

    <section class="rounded-lg border bg-card p-5">
      <div class="mb-4 flex items-center justify-between gap-3">
        <h2 class="text-base font-semibold">
          {{ isEditing ? '编辑草稿' : '新建抢活任务' }}
        </h2>
        <Button v-if="isEditing" type="button" variant="ghost" size="sm" @click="startCreate">
          <X :size="16" class="mr-2" />
          取消编辑
        </Button>
      </div>
      <form class="space-y-4" @submit.prevent="submitForm">
        <div class="grid gap-3 md:grid-cols-2">
          <label class="space-y-1 text-sm">
            <span class="text-muted-foreground">标题</span>
            <input
              v-model="form.title"
              class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
              placeholder="例如：第 10 话字幕"
            >
          </label>
          <label class="space-y-1 text-sm">
            <span class="text-muted-foreground">字数</span>
            <input
              v-model="form.wordCount"
              class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
              inputmode="numeric"
              placeholder="可选"
            >
          </label>
          <label class="space-y-1 text-sm">
            <span class="text-muted-foreground">解锁时间</span>
            <input
              v-model="form.unlockAt"
              class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
              type="datetime-local"
            >
          </label>
          <label class="space-y-1 text-sm">
            <span class="text-muted-foreground">DDL</span>
            <input
              v-model="form.deadlineAt"
              class="h-10 w-full rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
              type="datetime-local"
            >
          </label>
        </div>
        <label class="space-y-1 text-sm">
          <span class="text-muted-foreground">说明</span>
          <textarea
            v-model="form.description"
            class="min-h-24 w-full rounded-md border bg-background px-3 py-2 text-sm outline-none focus:ring-2 focus:ring-ring"
            placeholder="可选"
          />
        </label>
        <div class="space-y-2">
          <p class="text-sm text-muted-foreground">
            开放职能
          </p>
          <div class="flex flex-wrap gap-2">
            <button
              v-for="role in claimRoleOptions"
              :key="role.key"
              type="button"
              class="rounded-md border px-3 py-2 text-sm transition"
              :class="form.roleKeys.includes(role.key) ? 'border-primary bg-primary/10 text-primary' : 'bg-background text-muted-foreground'"
              @click="toggleRoleKey(role.key)"
            >
              {{ role.label }}
            </button>
          </div>
        </div>
        <p v-if="formError" class="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive">
          {{ formError }}
        </p>
        <div class="flex justify-end">
          <Button :disabled="saving">
            <Save :size="16" class="mr-2" />
            {{ saving ? '保存中' : isEditing ? '保存修改' : '保存草稿' }}
          </Button>
        </div>
      </form>
    </section>

    <section class="rounded-lg border bg-card p-4">
      <form class="flex flex-col gap-3 md:flex-row md:items-end" @submit.prevent="applyFilters">
        <label class="space-y-1 text-sm">
          <span class="text-muted-foreground">状态</span>
          <select
            v-model="status"
            class="h-10 min-w-44 rounded-md border bg-background px-3 text-sm outline-none focus:ring-2 focus:ring-ring"
          >
            <option value="">
              全部状态
            </option>
            <option value="draft">
              草稿
            </option>
            <option value="published">
              已发布
            </option>
            <option value="cancelled">
              已取消
            </option>
          </select>
        </label>
        <label class="inline-flex h-10 items-center gap-2 text-sm text-muted-foreground md:mt-6">
          <input v-model="includeDemo" class="size-4 rounded border" type="checkbox">
          包含 Demo
        </label>
        <Button class="md:mt-6">
          筛选
        </Button>
      </form>
    </section>

    <LoadingState v-if="loading && tasks.length === 0" label="抢活任务加载中" />
    <ErrorState v-else-if="error" :error="error" @retry="loadPage" />
    <EmptyState v-else-if="tasks.length === 0" title="暂无任务" description="创建草稿后，可以在这里发布或取消抢活任务。" />

    <section v-else class="space-y-4">
      <Card v-for="task in tasks" :key="task.taskId">
        <CardHeader>
          <div class="flex flex-wrap items-center gap-2 text-xs">
            <span class="rounded-md px-2 py-1" :class="getClaimTaskStatusClass(task.status)">
              {{ getClaimTaskStatusLabel(task.status) }}
            </span>
            <span v-if="task.isDemo" class="rounded-md bg-amber-500/10 px-2 py-1 text-amber-700">
              Demo
            </span>
            <span class="text-muted-foreground">任务 #{{ task.taskId }}</span>
          </div>
          <CardTitle class="text-base">
            {{ task.title }}
          </CardTitle>
        </CardHeader>
        <CardContent class="space-y-4">
          <div class="grid gap-3 text-sm md:grid-cols-3">
            <p><span class="text-muted-foreground">解锁：</span>{{ formatDateTime(task.unlockAt) }}</p>
            <p><span class="text-muted-foreground">DDL：</span>{{ formatDateTime(task.deadlineAt) }}</p>
            <p><span class="text-muted-foreground">字数：</span>{{ task.wordCount ?? '-' }}</p>
          </div>
          <ClaimRoleSlots :roles="task.roles" compact />
          <div class="flex flex-wrap justify-end gap-2">
            <RouterLink :to="`/claims/${task.taskId}`">
              <Button variant="outline" size="sm">
                打开
              </Button>
            </RouterLink>
            <Button
              type="button"
              variant="outline"
              size="sm"
              :disabled="task.status !== 'draft' || task.isDemo"
              @click="startEdit(task)"
            >
              <Pencil :size="15" class="mr-2" />
              编辑
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              :disabled="task.status !== 'draft' || actingTaskId === task.taskId"
              @click="publishTask(task)"
            >
              <Send :size="15" class="mr-2" />
              发布
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              :disabled="task.status === 'cancelled' || task.isDemo || actingTaskId === task.taskId"
              @click="cancelTask(task)"
            >
              <Ban :size="15" class="mr-2" />
              取消
            </Button>
          </div>
        </CardContent>
      </Card>
      <PaginationControls :page="pageMeta" @change="changePage" />
    </section>
  </div>
</template>
