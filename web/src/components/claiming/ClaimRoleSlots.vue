<script setup lang="ts">
import type { ClaimTaskRole } from '@/api/claiming'
import { CheckCircle2, PlusCircle, UserRound } from 'lucide-vue-next'
import { canSelectClaimRolePreference, getClaimRoleStatusClass, getClaimRoleStatusLabel } from '@/lib/claiming'

const props = defineProps<{
  roles: ClaimTaskRole[]
  selectable?: boolean
  selectedIds?: number[]
  compact?: boolean
}>()

const emit = defineEmits<{
  toggle: [role: ClaimTaskRole]
}>()

function canToggle(role: ClaimTaskRole) {
  return !!props.selectable && canSelectClaimRolePreference(role.status)
}

function handleToggle(role: ClaimTaskRole) {
  if (canToggle(role)) {
    emit('toggle', role)
  }
}
</script>

<template>
  <div
    class="grid gap-2"
    :class="props.compact ? 'sm:grid-cols-2 md:grid-cols-5' : 'sm:grid-cols-2 xl:grid-cols-5'"
  >
    <component
      :is="props.selectable ? 'button' : 'div'"
      v-for="role in props.roles"
      :key="role.taskRoleId"
      :type="props.selectable ? 'button' : undefined"
      class="rounded-md border text-left transition"
      :class="[
        getClaimRoleStatusClass(role.status),
        props.compact ? 'min-h-16 p-2.5' : 'min-h-24 p-3',
        canToggle(role) ? 'hover:border-primary/70 hover:shadow-sm' : '',
        props.selectedIds?.includes(role.taskRoleId) ? 'ring-2 ring-primary ring-offset-2 ring-offset-background' : '',
      ]"
      :disabled="props.selectable && !canToggle(role)"
      @click="handleToggle(role)"
    >
      <div class="flex items-start justify-between gap-2">
        <p class="font-medium" :class="props.compact ? 'min-w-0 truncate text-xs leading-4' : ''">
          {{ role.roleLabel }}
        </p>
        <span
          class="shrink-0 rounded-md bg-background/70 text-[11px]"
          :class="props.compact ? 'px-1.5 py-0.5' : 'px-2 py-1'"
        >
          {{ getClaimRoleStatusLabel(role.status) }}
        </span>
      </div>
      <div class="flex items-center gap-1.5 text-xs" :class="props.compact ? 'mt-1.5' : 'mt-3'">
        <UserRound :size="props.compact ? 12 : 14" />
        <span class="truncate">
          {{ role.assignment?.nickname || '暂无领取人' }}
        </span>
      </div>
      <div
        v-if="canToggle(role)"
        class="mt-3 flex items-center gap-1.5 text-xs font-medium"
        :class="props.selectedIds?.includes(role.taskRoleId) ? 'text-primary' : 'text-muted-foreground'"
      >
        <CheckCircle2 v-if="props.selectedIds?.includes(role.taskRoleId)" :size="14" />
        <PlusCircle v-else :size="14" />
        <span>
          {{ props.selectedIds?.includes(role.taskRoleId) ? '已加入志愿列表' : '点击添加到志愿列表' }}
        </span>
      </div>
    </component>
  </div>
</template>
