<script setup lang="ts">
import type { ClaimTaskRole } from '@/api/claiming'
import { UserRound } from 'lucide-vue-next'
import { getClaimRoleStatusClass, getClaimRoleStatusLabel } from '@/lib/claiming'

const props = defineProps<{
  roles: ClaimTaskRole[]
  selectable?: boolean
  selectedIds?: number[]
}>()

const emit = defineEmits<{
  toggle: [role: ClaimTaskRole]
}>()

function canToggle(role: ClaimTaskRole) {
  return !!props.selectable && role.status === 'available'
}

function handleToggle(role: ClaimTaskRole) {
  if (canToggle(role)) {
    emit('toggle', role)
  }
}
</script>

<template>
  <div class="grid gap-2 sm:grid-cols-2 xl:grid-cols-5">
    <component
      :is="props.selectable ? 'button' : 'div'"
      v-for="role in props.roles"
      :key="role.taskRoleId"
      :type="props.selectable ? 'button' : undefined"
      class="min-h-24 rounded-md border p-3 text-left transition"
      :class="[
        getClaimRoleStatusClass(role.status),
        props.selectable ? 'hover:border-primary/70 hover:shadow-sm' : '',
        props.selectedIds?.includes(role.taskRoleId) ? 'ring-2 ring-primary ring-offset-2 ring-offset-background' : '',
      ]"
      :disabled="props.selectable && role.status !== 'available'"
      @click="handleToggle(role)"
    >
      <div class="flex items-start justify-between gap-2">
        <p class="font-medium">
          {{ role.roleLabel }}
        </p>
        <span class="rounded-md bg-background/70 px-2 py-1 text-[11px]">
          {{ getClaimRoleStatusLabel(role.status) }}
        </span>
      </div>
      <div class="mt-3 flex items-center gap-1.5 text-xs">
        <UserRound :size="14" />
        <span class="truncate">
          {{ role.assignment?.nickname || '暂无领取人' }}
        </span>
      </div>
    </component>
  </div>
</template>
