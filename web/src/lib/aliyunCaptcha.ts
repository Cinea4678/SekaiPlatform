import type { ClaimCaptchaConfig } from '@/api/claiming'
import { getClaimCaptchaConfig } from '@/api/claiming'

export interface InitAliyunClaimCaptchaOptions {
  element: string
  button: string
  mode?: 'popup' | 'embed'
  slideStyle?: {
    width: number
    height: number
  }
  language?: string
  timeout?: number
  rem?: number
  userCertifyId?: string
  zIndex?: number
  disableMaskClick?: boolean
  delayBeforeSuccess?: boolean
  showErrorTip?: boolean
  onSuccess: (captchaVerifyParam: string) => void
  onFail?: (result: unknown) => void
  onError?: (errorInfo: { code?: string, msg?: string }) => void
  onClose?: () => void
  onReady?: (instance: AliyunCaptchaInstance, config: ClaimCaptchaConfig) => void
}

const activeInstances = new Map<string, AliyunCaptchaInstance>()

export async function initAliyunClaimCaptcha(
  options: InitAliyunClaimCaptchaOptions,
): Promise<AliyunCaptchaInstance> {
  const config = await getClaimCaptchaConfig()
  if (config.provider !== 'aliyun') {
    throw new Error(`Unsupported captcha provider: ${config.provider}`)
  }

  await loadAliyunCaptchaScript(config)

  if (!window.initAliyunCaptcha) {
    throw new Error('Aliyun captcha initializer is unavailable.')
  }

  const instanceKey = createInstanceKey(options.element, options.button)
  destroyAliyunClaimCaptcha(options.element, options.button)

  return await new Promise<AliyunCaptchaInstance>((resolve, reject) => {
    let ready = false
    window.initAliyunCaptcha?.({
      SceneId: config.sceneId,
      EncryptedSceneId: config.encryptedSceneId ?? undefined,
      mode: options.mode ?? config.mode,
      element: options.element,
      button: options.button,
      success: options.onSuccess,
      fail: options.onFail,
      getInstance(instance) {
        ready = true
        activeInstances.set(instanceKey, instance)
        options.onReady?.(instance, config)
        resolve(instance)
      },
      slideStyle: options.slideStyle,
      language: options.language,
      timeout: options.timeout,
      rem: options.rem,
      onError(errorInfo) {
        options.onError?.(errorInfo)
        if (!ready) {
          reject(new Error(errorInfo.msg || errorInfo.code || 'Aliyun captcha initialization failed.'))
        }
      },
      onClose: options.onClose,
      UserCertifyId: options.userCertifyId,
      zIndex: options.zIndex,
      disableMaskClick: options.disableMaskClick,
      delayBeforeSuccess: options.delayBeforeSuccess,
      showErrorTip: options.showErrorTip,
    })
  })
}

export async function preloadAliyunClaimCaptchaScript(): Promise<ClaimCaptchaConfig> {
  const config = await getClaimCaptchaConfig()
  if (config.provider === 'aliyun') {
    await loadAliyunCaptchaScript(config)
  }

  return config
}

export function isLocalClaimCaptchaStubBypassEnabled() {
  return import.meta.env.DEV && import.meta.env.VITE_CLAIM_CAPTCHA_STUB_BYPASS === 'true'
}

export function destroyAliyunClaimCaptcha(element: string, button: string) {
  const instanceKey = createInstanceKey(element, button)
  activeInstances.get(instanceKey)?.destroy?.()
  activeInstances.delete(instanceKey)
}

export function destroyAllAliyunClaimCaptchas() {
  for (const instance of activeInstances.values()) {
    instance.destroy?.()
  }

  activeInstances.clear()
}

async function loadAliyunCaptchaScript(config: ClaimCaptchaConfig) {
  if (!window.__sekaiLoadAliyunCaptchaScript) {
    throw new Error('Aliyun captcha loader is unavailable.')
  }

  await window.__sekaiLoadAliyunCaptchaScript({
    region: config.region,
    prefix: config.prefix,
    scriptUrl: config.scriptUrl,
  })
}

function createInstanceKey(element: string, button: string) {
  return `${element}\n${button}`
}
