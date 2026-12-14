import { bareErrorCode, errorCodeMessageKey, errorCodeNextStepKey } from '@/lib/error-code-messages';

export { bareErrorCode, errorCodeMessageKey, errorCodeNextStepKey };

/** 错误分类 */
export type ApiErrorKind =
  'problem' | 'trust' | 'identity' | 'too-large' | 'network' | 'timeout' | 'schema' | 'aborted' | 'unknown';

/** 409 的信任拒绝响应体 */
export interface TrustDenial {
  pluginId: string;
  fingerprint: string;
  signer: string;
  code: string;
  message: string;
}

/** 409 的身份拒绝响应体 */
export interface IdentityDenial {
  pluginId: string;
  reason: string;
  code: string;
  message: string;
}

/** API 错误 */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string | null;
  readonly traceId: string | null;
  readonly kind: ApiErrorKind;
  readonly trust: TrustDenial | null;
  readonly identity: IdentityDenial | null;
  readonly details: unknown;
  readonly body: string | null;
  /** JSON 错误体原文 */
  readonly payload: unknown;
  /** 后端随响应给出的备注 */
  readonly note: string | null;
  /** 限流响应声明的等待毫秒数 */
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
    payload?: unknown;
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
    this.payload = init.payload ?? null;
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

/** 从任意抛出值中取错误摘要 */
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
      kind: error.kind,
    };
  }
  if (error instanceof Error) {
    return { status: null, code: null, traceId: null, message: error.message, kind: null };
  }
  return { status: null, code: null, traceId: null, message: String(error), kind: null };
}

/** 解析 `Retry-After` 响应头 */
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

/** 错误到主文案翻译键的映射 */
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
    case 400:
      return 'errors.invalidRequest.message';
    case 401:
      return 'errors.unauthorized.message';
    case 403:
      return 'errors.forbidden.message';
    case 404:
      return 'errors.notFound.message';
    case 409:
      return error.kind === 'trust' ? 'errors.trust.message' : 'errors.conflict.message';
    case 413:
      return 'errors.tooLarge.message';
    case 415:
      return 'errors.unsupportedMediaType.message';
    case 429:
      return 'errors.rateLimited.message';
    case 503:
      return 'errors.unavailable.message';
    default:
      return error.status >= 500 ? 'errors.server.message' : 'errors.unknown.message';
  }
}

/** 错误到下一步翻译键的映射 */
export function errorNextStepKey(error: unknown): string {
  if (!(error instanceof ApiError)) return 'errors.unknown.next';
  const byCode = errorCodeNextStepKey(error.code);
  if (byCode !== null) return byCode;
  if (error.isSessionExpired) return 'errors.sessionExpired.next';
  if (error.kind === 'network') return 'errors.network.next';
  if (error.kind === 'timeout') return 'errors.timeout.next';
  if (error.kind === 'schema') return 'errors.schema.next';
  if (error.kind === 'aborted') return 'errors.aborted.next';
  switch (error.status) {
    case 400:
      return 'errors.invalidRequest.next';
    case 401:
      return 'errors.unauthorized.next';
    case 403:
      return 'errors.forbidden.next';
    case 404:
      return 'errors.notFound.next';
    case 409:
      return error.kind === 'trust' ? 'errors.trust.next' : 'errors.conflict.next';
    case 413:
      return 'errors.tooLarge.next';
    case 415:
      return 'errors.unsupportedMediaType.next';
    case 429:
      return 'errors.rateLimited.next';
    case 503:
      return 'errors.unavailable.next';
    default:
      return error.status >= 500 ? 'errors.server.next' : 'errors.unknown.next';
  }
}

/** SWR 最多重试次数 */
export const MAX_RETRIES = 2;

/** 5xx 与网络错误的退避基数（毫秒） */
const RETRY_BASE_MS = 1000;

/** 429 没有 Retry-After 时的等待毫秒数 */
const RATE_LIMIT_DEFAULT_MS = 5000;

/** 不重试的客户端状态 */
const TERMINAL_STATUSES = new Set([400, 401, 403, 404, 409, 413, 422]);

/** SWR 重试策略 */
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
