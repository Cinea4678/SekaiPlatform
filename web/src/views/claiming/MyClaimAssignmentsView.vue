<script setup lang="ts">
import type { MyClaimAssignment } from '@/api/claiming'
import { BadgeCheck, ExternalLink } from 'lucide-vue-next'
import { computed, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { getMyClaimAssignments } from '@/api/claiming'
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
import { formatDateTime } from '@/lib/display'
import { defaultPageSize, readQueryNumber } from '@/lib/query'

const route = useRoute()
const router = useRouter()
const assignments = ref<MyClaimAssignment[]>([])
const loading = ref(false)
const error = ref<ApiError | null>(null)
const page = ref({ page: 1, pageSize: defaultPageSize, total: 0 })
const pageMeta = computed(() => page.value)

onMounted(loadPage)
watch(() => route.fullPath, loadPage)

async function loadPage() {
  loading.value = true
  error.value = null
  page.value = {
    page: readQueryNumber(route.query.page, 1),
    pageSize: readQueryNumber(route.query.page_size, defaultPageSize),
    total: page.value.total,
  }

  try {
    const response = await getMyClaimAssignments({
      page: page.value.page,
      pageSize: page.value.pageSize,
    })
    assignments.value = response.items
    page.value = {
      page: response.page,
      pageSize: response.pageSize,
      total: response.total,
    }
  }
  catch (loadError) {
    error.value = loadError instanceof ApiError
      ? loadError
      : new ApiError(0, '我的抢活结果加载失败，请稍后重试。')
  }
  finally {
    loading.value = false
  }
}

function changePage(nextPage: number) {
  router.push({
    path: '/claims/mine',
    query: {
      page: String(nextPage),
      page_size: String(page.value.pageSize),
    },
  })
}
</script>

<template>
  <div class="space-y-6">
    <section class="rounded-lg border bg-card p-6">
      <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
        <div>
          <p class="text-sm text-muted-foreground">
            抢活模块
          </p>
          <h1 class="mt-2 text-2xl font-semibold tracking-normal">
            我的抢活结果
          </h1>
          <p class="mt-3 max-w-2xl text-sm leading-6 text-muted-foreground">
            查看当前账号在本租户抢到的任务职能。
          </p>
        </div>
        <RouterLink to="/claims">
          <Button variant="outline">
            返回大厅
          </Button>
        </RouterLink>
      </div>
    </section>

    <LoadingState v-if="loading && assignments.length === 0" label="抢活结果加载中" />
    <ErrorState v-else-if="error" :error="error" @retry="loadPage" />
    <EmptyState v-else-if="assignments.length === 0" title="还没有抢到任务" description="抢活成功后，命中的任务职能会出现在这里。" />

    <section v-else class="space-y-4">
      <Card v-for="assignment in assignments" :key="assignment.assignmentId">
        <CardHeader>
          <div class="flex items-center gap-2 text-xs text-primary">
            <BadgeCheck :size="16" />
            已抢到
          </div>
          <CardTitle class="text-base">
            {{ assignment.taskTitle }}
          </CardTitle>
        </CardHeader>
        <CardContent>
          <div class="grid gap-3 text-sm md:grid-cols-3">
            <div>
              <p class="text-xs text-muted-foreground">
                职能
              </p>
              <p class="mt-1 font-medium">
                {{ assignment.roleLabel }}
              </p>
            </div>
            <div>
              <p class="text-xs text-muted-foreground">
                抢到时间
              </p>
              <p class="mt-1 font-medium">
                {{ formatDateTime(assignment.assignedAt) }}
              </p>
            </div>
            <div class="flex items-end justify-start md:justify-end">
              <RouterLink :to="`/claims/${assignment.taskId}`">
                <Button variant="outline" size="sm">
                  <ExternalLink :size="15" class="mr-2" />
                  打开任务
                </Button>
              </RouterLink>
            </div>
          </div>
        </CardContent>
      </Card>
      <PaginationControls :page="pageMeta" @change="changePage" />
    </section>
  </div>
</template>
