/// <reference types="vite/client" />

declare global {
  interface ImportMeta {
    readonly env: ImportMetaEnv
  }

  interface ImportMetaEnv {
    readonly VITE_CLAIM_CAPTCHA_STUB_BYPASS?: string
  }

  interface AliyunCaptchaConfig {
    region: string
    prefix: string
  }

  interface AliyunCaptchaInstance {
    show?: () => void
    hide?: () => void
    refresh?: () => void
    destroy?: () => void
    startTracelessVerification?: () => void
  }

  interface AliyunCaptchaInitOptions {
    SceneId: string
    EncryptedSceneId?: string
    mode: 'popup' | 'embed'
    element: string
    button: string
    success: (captchaVerifyParam: string) => void
    fail?: (result: unknown) => void
    getInstance: (instance: AliyunCaptchaInstance) => void
    slideStyle?: {
      width: number
      height: number
    }
    language?: string
    timeout?: number
    rem?: number
    onError?: (errorInfo: { code?: string, msg?: string }) => void
    onClose?: () => void
    UserCertifyId?: string
    zIndex?: number
    disableMaskClick?: boolean
    delayBeforeSuccess?: boolean
    showErrorTip?: boolean
  }

  interface Window {
    AliyunCaptchaConfig?: AliyunCaptchaConfig
    initAliyunCaptcha?: (options: AliyunCaptchaInitOptions) => void
    __sekaiLoadAliyunCaptchaScript?: (config: {
      region: string
      prefix: string
      scriptUrl: string
    }) => Promise<void>
    __sekaiAliyunCaptchaScriptPromise?: Promise<void>
  }
}

export {}
