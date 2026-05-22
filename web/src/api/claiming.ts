import { apiRequest } from './client'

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
