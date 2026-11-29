import { bareErrorCode, errorCodeMessageKey, errorCodeNextStepKey } from '@/lib/error-code-messages';

export { bareErrorCode, errorCodeMessageKey, errorCodeNextStepKey };

/** 响应体的识别方式。 */
export type ApiErrorKind =
  | 'problem'
  | 'trust'
  | 'identity'
  | 'too-large'
  | 'network'
  | 'timeout'
  | 'schema'
  | 'aborted'
  | 'unknown';

/** 409 返回的受信拒绝响应体。 */
export interface TrustDenial {
  pluginId: string;
  fingerprint: string;
  signer: string;
  code: string;
  message: string;
}

/** 409 返回的保留身份拒绝响应体。 */
export interface IdentityDenial {
  pluginId: string;
  reason: string;
  code: string;
  message: string;
}

/** 归一化后的 API 失败。 */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string | null;
  readonly traceId: string | null;
  readonly kind: ApiErrorKind;
  readonly trust: TrustDenial | null;
  readonly identity: IdentityDenial | null;
  readonly details: unknown;
  readonly body: string | null;
  /** 后端随响应给出的宿主说明或未应用原因，可能为空。 */
  readonly note: string | null;
  /** 429 等限流响应声明的等待毫秒数；未声明时为 null。 */
  readonly retryAfterMs: number | null;

  constructor(init: {
    status: number;
    message: string;
    code?: string | null;
    traceId?: string | null;
    kind?: ApiErrorKind;
    trust?: TrustDenial | null;
    identity?: IdentityDenial | null;
    details?: unknown;
    body?: string | null;
    note?: string | null;
    retryAfterMs?: number | null;
  }) {
    super(init.message);
    this.name = 'ApiError';
    this.status = init.status;
    this.code = init.code ?? null;
    this.traceId = init.traceId ?? null;
    this.kind = init.kind ?? 'unknown';
    this.trust = init.trust ?? null;
    this.identity = init.identity ?? null;
    this.details = init.details;
    this.body = init.body ?? null;
    this.note = init.note ?? null;
    this.retryAfterMs = init.retryAfterMs ?? null;
  }

  get isForbidden(): boolean {
    return this.status === 403;
  }

  get isNotFound(): boolean {
    return this.status === 404;
  }

  get isConflict(): boolean {
    return this.status === 409;
  }

  get isSessionExpired(): boolean {
    return this.status === 401 && this.code === 'console.session_expired';
  }
}

/** 从任意抛出值中读取稳定、非敏感的诊段块。 */
export function describeError(error: unknown): {
  status: number | null;
  code: string | null;
  traceId: string | null;
  message: string;
  kind: ApiErrorKind | null;
} {
  if (error instanceof ApiError) {
    return {
      status: error.status,
      code: error.code,
      traceId: error.traceId,
      message: error.message,
      kind: error.kind
    };
  }
  if (error instanceof Error) {
    return { status: null, code: null, traceId: null, message: error.message, kind: null };
  }
  return { status: null, code: null, traceId: null, message: String(error), kind: null };
}

/**
 * 解析 `Retry-After` 响应头。
 *
 * 同时接受 delta-seconds 与 HTTP-date；无法解析时返回 null，
 * 已经过期的 HTTP-date 返回 0（表示可以立即重试一次）。
 */
export function parseRetryAfter(value: string | null | undefined, now: number = Date.now()): number | null {
  if (value === null || value === undefined) return null;
  const trimmed = value.trim();
  if (trimmed.length === 0) return null;
  if (/^\d+$/.test(trimmed)) {
    const seconds = Number(trimmed);
    return Number.isFinite(seconds) && seconds >= 0 ? seconds * 1000 : null;
  }
  const at = Date.parse(trimmed);
  if (Number.isNaN(at)) return null;
  const delta = at - now;
  return delta > 0 ? delta : 0;
}

/** 把状态映射为主文案使用的翻译键。 */
export function errorMessageKey(error: unknown): string {
  if (!(error instanceof ApiError)) {
    return 'errors.unknown.message';
  }
  const byCode = errorCodeMessageKey(error.code);
  if (byCode !== null) return byCode;
  if (error.isSessionExpired) return 'errors.sessionExpired.message';
  if (error.kind === 'network') return 'errors.network.message';
  if (error.kind === 'timeout') return 'errors.timeout.message';
  if (error.kind === 'schema') return 'errors.schema.message';
  if (error.kind === 'aborted') return 'errors.aborted.message';
  switch (error.status) {
    case 400: return 'errors.invalidRequest.message';
    case 401: return 'errors.unauthorized.message';
    case 403: return 'errors.forbidden.message';
    case 404: return 'errors.notFound.message';
    case 409: return error.kind === 'trust' ? 'errors.trust.message' : 'errors.conflict.message';
    case 413: return 'errors.tooLarge.message';
    case 429: return 'errors.rateLimited.message';
    case 503: return 'errors.unavailable.message';
    default:
      return error.status >= 500 ? 'errors.server.message' : 'errors.unknown.message';
  }
}

/** 把状态映射为下一步建议使用的翻译键。 */
export function errorNextStepKey(error: unknown): string {
  if (!(error instanceof ApiError)) return 'errors.unknown.next';
  const byCode = errorCodeNextStepKey(error.code);
  if (byCode !== null) return byCode;
  if (error.kind === 'network') return 'errors.network.next';
  if (error.kind === 'timeout') return 'errors.timeout.next';
  if (error.kind === 'schema') return 'errors.schema.next';
  if (error.kind === 'aborted') return 'errors.aborted.next';
  switch (error.status) {
    case 400: return 'errors.invalidRequest.next';
    case 403: return 'errors.forbidden.next';
    case 404: return 'errors.notFound.next';
    case 409: return error.kind === 'trust' ? 'errors.trust.next' : 'errors.conflict.next';
    case 413: return 'errors.tooLarge.next';
    case 429: return 'errors.rateLimited.next';
    case 503: return 'errors.unavailable.next';
    default: return error.status >= 500 ? 'errors.server.next' : 'errors.unknown.next';
  }
}

/** 单次 SWR 失败最多重试的轮数。 */
export const MAX_RETRIES = 2;

/** 5xx / 网络抖动的指数退避基数（毫秒）。 */
const RETRY_BASE_MS = 1000;

/** 服务端未声明 Retry-After 时 429 的保守等待。 */
const RATE_LIMIT_DEFAULT_MS = 5000;

/** 明确不该重试的客户端状态。 */
const TERMINAL_STATUSES = new Set([400, 401, 403, 404, 409, 413, 422]);

/**
 * 统一的 SWR 重试策略。
 *
 * - 400/401/403/404/409/413/422、契约不匹配与主动取消：不重试；
 * - 429：优先使用响应头 `Retry-After`，否则固定保守等待；
 * - 5xx 与网络中断：1s、2s 指数退避，最多 {@link MAX_RETRIES} 次。
 *
 * 返回 null 表示不再重试；返回毫秒数表示等待该时长后重试。
 */
export function retryDelayFor(error: unknown, retryCount: number): number | null {
  if (retryCount >= MAX_RETRIES) return null;
  if (!(error instanceof ApiError)) {
    return RETRY_BASE_MS * 2 ** retryCount;
  }
  if (error.kind === 'schema' || error.kind === 'aborted') return null;
  if (error.status === 429) return error.retryAfterMs ?? RATE_LIMIT_DEFAULT_MS;
  if (TERMINAL_STATUSES.has(error.status)) return null;
  if (error.status >= 500 || error.status === 0) {
    return RETRY_BASE_MS * 2 ** retryCount;
  }
  return null;
}
