import { apiRequest } from './client'

export type ClaimRoleKey
  = | 'translation_approval'
    | 'proofreading'
    | 'timing'
    | 'timing_review'
    | 'typesetting'

export type ClaimTaskStatus = 'draft' | 'published' | 'cancelled'
export type ClaimTaskRoleStatus = 'not_open' | 'available' | 'assigned' | 'task_cancelled'
export type ClaimAttemptResult
  = | 'pending'
    | 'succeeded'
    | 'no_available_role'
    | 'not_unlocked'
    | 'captcha_failed'
    | 'cancelled'
    | 'forbidden'
    | 'invalid_request'
export type ClaimAttemptChoiceResult
  = | 'pending'
    | 'assigned'
    | 'already_claimed'
    | 'skipped_after_assignment'
    | 'not_evaluated'
    | 'invalid_choice'

export interface ClaimPage<TItem> {
  items: TItem[]
  page: number
  pageSize: number
  total: number
}

export interface ClaimServerTime {
  serverTime: string
}

export interface ClaimAssignmentSummary {
  assignmentId: number
  userId: number
  nickname: string
  assignedAt: string
}

export interface ClaimTaskRole {
  taskRoleId: number
  roleKey: ClaimRoleKey
  roleLabel: string
  sortOrder: number
  status: ClaimTaskRoleStatus
  assignment: ClaimAssignmentSummary | null
}

export interface ClaimTask {
  taskId: number
  title: string
  description: string | null
  wordCount: number | null
  deadlineAt: string | null
  unlockAt: string
  status: ClaimTaskStatus
  isDemo: boolean
  roles: ClaimTaskRole[]
}

export interface ClaimTaskListParams {
  includeDemo?: boolean
  roleKey?: ClaimRoleKey | ''
  status?: ClaimTaskStatus | ''
  page?: number
  pageSize?: number
}

export interface ClaimTaskCreateRequest {
  title: string
  description?: string | null
  wordCount?: number | null
  deadlineAt?: string | null
  unlockAt: string
  roleKeys: ClaimRoleKey[]
}

export interface ClaimTaskUpdateRequest {
  title?: string | null
  description?: string | null
  wordCount?: number | null
  deadlineAt?: string | null
  unlockAt?: string | null
  roleKeys?: ClaimRoleKey[]
}

export interface ClaimSubmitRoleChoice {
  taskRoleId: number
  preferenceOrder: number
}

export interface ClaimSubmitRequest {
  captchaVerifyParam: string
  roleChoices: ClaimSubmitRoleChoice[]
  clientTimeOffsetMs?: number
}

export interface ClaimSubmitResponse {
  result: ClaimAttemptResult
  taskId: number
  attemptId: number
  assignedTaskRoleId: number | null
  assignmentId: number | null
  serverTime: string
}

export interface MyClaimAssignment {
  assignmentId: number
  taskId: number
  taskTitle: string
  taskRoleId: number
  roleKey: ClaimRoleKey
  roleLabel: string
  assignedAt: string
}

export interface ClaimAttemptUser {
  userId: number
  nickname: string
}

export interface ClaimAttemptChoice {
  taskRoleId: number
  roleKey: ClaimRoleKey
  roleLabel: string
  preferenceOrder: number
  result: ClaimAttemptChoiceResult
}

export interface ClaimAttempt {
  attemptId: number
  taskId: number
  taskTitle: string
  user: ClaimAttemptUser
  arrivalSequence: number
  receivedAt: string
  decidedAt: string | null
  result: ClaimAttemptResult
  assignedTaskRoleId: number | null
  assignedRoleLabel: string | null
  roleChoices: ClaimAttemptChoice[]
}

export interface ClaimAttemptAudit extends ClaimAttempt {
  clientIp: string | null
  traceId: string | null
  captchaRequestId: string | null
  captchaCode: string | null
  captchaVerifyCode: string | null
  captchaCertifyId: string | null
  diagnosticSummary: string | null
}

export interface ClaimAttemptListParams {
  taskId?: number | null
  userId?: number | null
  result?: ClaimAttemptResult | ''
  page?: number
  pageSize?: number
}

interface ClaimCaptchaConfigResponse {
  provider: string
  region: string
  prefix: string
  scene_id: string
  script_url: string
  mode: 'popup' | 'embed'
  encrypted_scene_id: string | null
  encrypted_scene_id_expires_at: string | null
}

export interface ClaimCaptchaConfig {
  provider: string
  region: string
  prefix: string
  sceneId: string
  scriptUrl: string
  mode: 'popup' | 'embed'
  encryptedSceneId: string | null
  encryptedSceneIdExpiresAt: string | null
}

interface ClaimServerTimeResponse {
  server_time: string
}

interface ClaimPageResponseDto<TItem> {
  items: TItem[]
  total: number
  page: number
  page_size: number
}

interface ClaimAssignmentSummaryDto {
  assignment_id: number
  user_id: number
  nickname: string
  assigned_at: string
}

interface ClaimTaskRoleDto {
  task_role_id: number
  role_key: ClaimRoleKey
  role_label: string
  sort_order: number
  status: ClaimTaskRoleStatus
  assignment: ClaimAssignmentSummaryDto | null
}

interface ClaimTaskDto {
  task_id: number
  title: string
  description: string | null
  word_count: number | null
  deadline_at: string | null
  unlock_at: string
  status: ClaimTaskStatus
  is_demo: boolean
  roles: ClaimTaskRoleDto[]
}

interface ClaimSubmitResponseDto {
  result: ClaimAttemptResult
  task_id: number
  attempt_id: number
  assigned_task_role_id: number | null
  assignment_id: number | null
  server_time: string
}

interface MyClaimAssignmentDto {
  assignment_id: number
  task_id: number
  task_title: string
  task_role_id: number
  role_key: ClaimRoleKey
  role_label: string
  assigned_at: string
}

interface ClaimAttemptUserDto {
  user_id: number
  nickname: string
}

interface ClaimAttemptChoiceDto {
  task_role_id: number
  role_key: ClaimRoleKey
  role_label: string
  preference_order: number
  result: ClaimAttemptChoiceResult
}

interface ClaimAttemptDto {
  attempt_id: number
  task_id: number
  task_title: string
  user: ClaimAttemptUserDto
  arrival_sequence: number
  received_at: string
  decided_at: string | null
  result: ClaimAttemptResult
  assigned_task_role_id: number | null
  assigned_role_label: string | null
  role_choices: ClaimAttemptChoiceDto[]
}

interface ClaimAttemptAuditDto extends ClaimAttemptDto {
  client_ip: string | null
  trace_id: string | null
  captcha_request_id: string | null
  captcha_code: string | null
  captcha_verify_code: string | null
  captcha_certify_id: string | null
  diagnostic_summary: string | null
}

export function getClaimServerTime(): Promise<ClaimServerTime> {
  return apiRequest<ClaimServerTimeResponse>('/api/claiming/server-time')
    .then(response => ({ serverTime: response.server_time }))
}

export async function getClaimCaptchaConfig(): Promise<ClaimCaptchaConfig> {
  const response = await apiRequest<ClaimCaptchaConfigResponse>('/api/claiming/captcha/config')
  return {
    provider: response.provider,
    region: response.region,
    prefix: response.prefix,
    sceneId: response.scene_id,
    scriptUrl: response.script_url,
    mode: response.mode,
    encryptedSceneId: response.encrypted_scene_id,
    encryptedSceneIdExpiresAt: response.encrypted_scene_id_expires_at,
  }
}

export function getClaimTasks(params: ClaimTaskListParams = {}) {
  return apiRequest<ClaimPageResponseDto<ClaimTaskDto>>(`/api/claiming/tasks${toClaimQueryString(params)}`)
    .then(response => mapClaimPage(response, mapClaimTask))
}

export function getClaimTask(claimTaskId: number) {
  return apiRequest<ClaimTaskDto>(`/api/claiming/tasks/${claimTaskId}`).then(mapClaimTask)
}

export function createClaimTask(request: ClaimTaskCreateRequest) {
  return apiRequest<ClaimTaskDto>('/api/claiming/admin/tasks', {
    method: 'POST',
    body: JSON.stringify(mapClaimTaskCreateRequest(request)),
  }).then(mapClaimTask)
}

export function updateClaimTask(claimTaskId: number, request: ClaimTaskUpdateRequest) {
  return apiRequest<ClaimTaskDto>(`/api/claiming/admin/tasks/${claimTaskId}`, {
    method: 'PATCH',
    body: JSON.stringify(mapClaimTaskUpdateRequest(request)),
  }).then(mapClaimTask)
}

export function publishClaimTask(claimTaskId: number) {
  return apiRequest<ClaimTaskDto>(`/api/claiming/admin/tasks/${claimTaskId}/publish`, {
    method: 'POST',
  }).then(mapClaimTask)
}

export function cancelClaimTask(claimTaskId: number) {
  return apiRequest<ClaimTaskDto>(`/api/claiming/admin/tasks/${claimTaskId}/cancel`, {
    method: 'POST',
  }).then(mapClaimTask)
}

export function submitClaim(claimTaskId: number, request: ClaimSubmitRequest) {
  return apiRequest<ClaimSubmitResponseDto>(`/api/claiming/tasks/${claimTaskId}/claim`, {
    method: 'POST',
    body: JSON.stringify({
      captcha_verify_param: request.captchaVerifyParam,
      role_choices: request.roleChoices.map(choice => ({
        task_role_id: choice.taskRoleId,
        preference_order: choice.preferenceOrder,
      })),
      client_time_offset_ms: request.clientTimeOffsetMs,
    }),
  }).then(mapClaimSubmitResponse)
}

export function getMyClaimAssignments(params: Pick<ClaimTaskListParams, 'page' | 'pageSize'> = {}) {
  return apiRequest<ClaimPageResponseDto<MyClaimAssignmentDto>>(
    `/api/claiming/my-assignments${toClaimQueryString(params)}`,
  ).then(response => mapClaimPage(response, mapMyClaimAssignment))
}

export function getClaimAttempts(params: ClaimAttemptListParams = {}) {
  return apiRequest<ClaimPageResponseDto<ClaimAttemptDto>>(`/api/claiming/attempts${toClaimQueryString(params)}`)
    .then(response => mapClaimPage(response, mapClaimAttempt))
}

export function getClaimAdminAttempts(params: ClaimAttemptListParams = {}) {
  return apiRequest<ClaimPageResponseDto<ClaimAttemptAuditDto>>(
    `/api/claiming/admin/attempts${toClaimQueryString(params)}`,
  ).then(response => mapClaimPage(response, mapClaimAttemptAudit))
}

function mapClaimPage<TDto, TItem>(
  response: ClaimPageResponseDto<TDto>,
  mapItem: (item: TDto) => TItem,
): ClaimPage<TItem> {
  return {
    items: response.items.map(mapItem),
    total: response.total,
    page: response.page,
    pageSize: response.page_size,
  }
}

function mapClaimTask(task: ClaimTaskDto): ClaimTask {
  return {
    taskId: task.task_id,
    title: task.title,
    description: task.description,
    wordCount: task.word_count,
    deadlineAt: task.deadline_at,
    unlockAt: task.unlock_at,
    status: task.status,
    isDemo: task.is_demo,
    roles: task.roles
      .map(mapClaimTaskRole)
      .sort((left, right) => left.sortOrder - right.sortOrder),
  }
}

function mapClaimTaskRole(role: ClaimTaskRoleDto): ClaimTaskRole {
  return {
    taskRoleId: role.task_role_id,
    roleKey: role.role_key,
    roleLabel: role.role_label,
    sortOrder: role.sort_order,
    status: role.status,
    assignment: role.assignment ? mapClaimAssignmentSummary(role.assignment) : null,
  }
}

function mapClaimAssignmentSummary(assignment: ClaimAssignmentSummaryDto): ClaimAssignmentSummary {
  return {
    assignmentId: assignment.assignment_id,
    userId: assignment.user_id,
    nickname: assignment.nickname,
    assignedAt: assignment.assigned_at,
  }
}

function mapClaimSubmitResponse(response: ClaimSubmitResponseDto): ClaimSubmitResponse {
  return {
    result: response.result,
    taskId: response.task_id,
    attemptId: response.attempt_id,
    assignedTaskRoleId: response.assigned_task_role_id,
    assignmentId: response.assignment_id,
    serverTime: response.server_time,
  }
}

function mapMyClaimAssignment(assignment: MyClaimAssignmentDto): MyClaimAssignment {
  return {
    assignmentId: assignment.assignment_id,
    taskId: assignment.task_id,
    taskTitle: assignment.task_title,
    taskRoleId: assignment.task_role_id,
    roleKey: assignment.role_key,
    roleLabel: assignment.role_label,
    assignedAt: assignment.assigned_at,
  }
}

function mapClaimAttempt(attempt: ClaimAttemptDto): ClaimAttempt {
  return {
    attemptId: attempt.attempt_id,
    taskId: attempt.task_id,
    taskTitle: attempt.task_title,
    user: {
      userId: attempt.user.user_id,
      nickname: attempt.user.nickname,
    },
    arrivalSequence: attempt.arrival_sequence,
    receivedAt: attempt.received_at,
    decidedAt: attempt.decided_at,
    result: attempt.result,
    assignedTaskRoleId: attempt.assigned_task_role_id,
    assignedRoleLabel: attempt.assigned_role_label,
    roleChoices: attempt.role_choices.map(mapClaimAttemptChoice),
  }
}

function mapClaimAttemptAudit(attempt: ClaimAttemptAuditDto): ClaimAttemptAudit {
  return {
    ...mapClaimAttempt(attempt),
    clientIp: attempt.client_ip,
    traceId: attempt.trace_id,
    captchaRequestId: attempt.captcha_request_id,
    captchaCode: attempt.captcha_code,
    captchaVerifyCode: attempt.captcha_verify_code,
    captchaCertifyId: attempt.captcha_certify_id,
    diagnosticSummary: attempt.diagnostic_summary,
  }
}

function mapClaimAttemptChoice(choice: ClaimAttemptChoiceDto): ClaimAttemptChoice {
  return {
    taskRoleId: choice.task_role_id,
    roleKey: choice.role_key,
    roleLabel: choice.role_label,
    preferenceOrder: choice.preference_order,
    result: choice.result,
  }
}

function mapClaimTaskCreateRequest(request: ClaimTaskCreateRequest) {
  return {
    title: request.title,
    description: request.description ?? null,
    word_count: request.wordCount ?? null,
    deadline_at: request.deadlineAt ?? null,
    unlock_at: request.unlockAt,
    role_keys: request.roleKeys,
  }
}

function mapClaimTaskUpdateRequest(request: ClaimTaskUpdateRequest) {
  return {
    ...(request.title !== undefined ? { title: request.title } : {}),
    ...(request.description !== undefined ? { description: request.description } : {}),
    ...(request.wordCount !== undefined ? { word_count: request.wordCount } : {}),
    ...(request.deadlineAt !== undefined ? { deadline_at: request.deadlineAt } : {}),
    ...(request.unlockAt !== undefined ? { unlock_at: request.unlockAt } : {}),
    ...(request.roleKeys !== undefined ? { role_keys: request.roleKeys } : {}),
  }
}

function toClaimQueryString(params: object) {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === '') {
      continue
    }

    const queryKey = key.replace(/[A-Z]/g, match => `_${match.toLowerCase()}`)
    query.set(queryKey, String(value))
  }

  const text = query.toString()
  return text ? `?${text}` : ''
}
