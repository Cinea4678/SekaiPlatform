import type {
  ClaimAttemptChoiceResult,
  ClaimAttemptResult,
  ClaimPage,
  ClaimRoleKey,
  ClaimTask,
  ClaimTaskRoleStatus,
  ClaimTaskStatus,
} from '@/api/claiming'
import type { PageMeta } from '@/api/types'

export const claimRoleOptions: Array<{ key: ClaimRoleKey, label: string }> = [
  { key: 'translation_approval', label: '翻译（合意）' },
  { key: 'proofreading', label: '校对' },
  { key: 'timing', label: '时轴' },
  { key: 'timing_review', label: '轴校' },
  { key: 'typesetting', label: '嵌字' },
]

export const claimAttemptResultOptions: Array<{ key: ClaimAttemptResult, label: string }> = [
  { key: 'pending', label: '排队中' },
  { key: 'succeeded', label: '抢活成功' },
  { key: 'no_available_role', label: '未抢到' },
  { key: 'not_unlocked', label: '未解锁' },
  { key: 'captcha_failed', label: '验证码失败' },
  { key: 'cancelled', label: '任务已取消' },
  { key: 'forbidden', label: '无权限' },
  { key: 'invalid_request', label: '请求无效' },
]

const taskStatusLabels: Record<ClaimTaskStatus, string> = {
  draft: '草稿',
  published: '已发布',
  cancelled: '已取消',
}

const roleStatusLabels: Record<ClaimTaskRoleStatus, string> = {
  not_open: '未开放',
  available: '可抢',
  assigned: '已抢到',
  task_cancelled: '任务已取消',
}

const attemptResultLabels: Record<ClaimAttemptResult, string> = {
  pending: '排队中',
  succeeded: '抢活成功',
  no_available_role: '未抢到',
  not_unlocked: '未解锁',
  captcha_failed: '验证码失败',
  cancelled: '任务已取消',
  forbidden: '无权限',
  invalid_request: '请求无效',
}

const choiceResultLabels: Record<ClaimAttemptChoiceResult, string> = {
  pending: '待判定',
  assigned: '命中',
  already_claimed: '已被抢',
  skipped_after_assignment: '命中后跳过',
  not_evaluated: '未判定',
  invalid_choice: '志愿无效',
}

export function getClaimRoleLabel(roleKey: ClaimRoleKey | string) {
  return claimRoleOptions.find(item => item.key === roleKey)?.label || roleKey
}

export function getClaimTaskStatusLabel(status: ClaimTaskStatus) {
  return taskStatusLabels[status] || status
}

export function getClaimRoleStatusLabel(status: ClaimTaskRoleStatus) {
  return roleStatusLabels[status] || status
}

export function canSelectClaimRolePreference(status: ClaimTaskRoleStatus) {
  return status === 'available' || status === 'not_open'
}

export function getClaimAttemptResultLabel(result: ClaimAttemptResult | '') {
  return result ? attemptResultLabels[result] || result : '全部结果'
}

export function getClaimChoiceResultLabel(result: ClaimAttemptChoiceResult) {
  return choiceResultLabels[result] || result
}

export function getClaimTaskStatusClass(status: ClaimTaskStatus) {
  if (status === 'published') {
    return 'bg-emerald-500/10 text-emerald-700'
  }

  if (status === 'cancelled') {
    return 'bg-destructive/10 text-destructive'
  }

  return 'bg-muted text-muted-foreground'
}

export function getClaimRoleStatusClass(status: ClaimTaskRoleStatus) {
  if (status === 'available') {
    return 'border-emerald-500/40 bg-emerald-500/10 text-emerald-700'
  }

  if (status === 'assigned') {
    return 'border-primary/30 bg-primary/10 text-primary'
  }

  if (status === 'task_cancelled') {
    return 'border-destructive/30 bg-destructive/10 text-destructive'
  }

  return 'border-border bg-muted/50 text-muted-foreground'
}

export function getClaimAttemptResultClass(result: ClaimAttemptResult) {
  if (result === 'succeeded') {
    return 'bg-emerald-500/10 text-emerald-700'
  }

  if (result === 'pending') {
    return 'bg-amber-500/10 text-amber-700'
  }

  if (result === 'captcha_failed' || result === 'forbidden' || result === 'invalid_request') {
    return 'bg-destructive/10 text-destructive'
  }

  return 'bg-muted text-muted-foreground'
}

export function formatClaimCountdown(task: ClaimTask, serverNowMs: number) {
  if (task.status === 'cancelled') {
    return '任务已取消'
  }

  if (task.status !== 'published') {
    return '尚未发布'
  }

  const unlockMs = new Date(task.unlockAt).getTime()
  const diffMs = unlockMs - serverNowMs
  if (diffMs <= 0) {
    return '已开放'
  }

  const totalSeconds = Math.ceil(diffMs / 1000)
  const hours = Math.floor(totalSeconds / 3600)
  const minutes = Math.floor((totalSeconds % 3600) / 60)
  const seconds = totalSeconds % 60

  if (hours > 0) {
    return `${hours}小时${minutes.toString().padStart(2, '0')}分`
  }

  return `${minutes.toString().padStart(2, '0')}:${seconds.toString().padStart(2, '0')}`
}

export function isClaimTaskOpen(task: ClaimTask, serverNowMs: number) {
  return task.status === 'published' && new Date(task.unlockAt).getTime() <= serverNowMs
}

export function toPageMeta<TItem>(page: ClaimPage<TItem>): PageMeta {
  return {
    page: page.page,
    pageSize: page.pageSize,
    total: page.total,
  }
}
