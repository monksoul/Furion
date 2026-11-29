import { ApiError } from '@/lib/errors';
import { apiUrl, getApiBase } from '@/lib/api/base';
import { toApiError } from '@/lib/api/error-body';
import { expireSession, getAccessToken, renewAccessToken } from '@/lib/auth/session';

/** 管理 API 请求选项。 */
interface RequestOptions {
  /** HTTP 方法，默认 GET。 */
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  /** 请求体。 */
  body?: BodyInit | null;
  /** 额外请求头。 */
  headers?: Record<string, string>;
  /** 调用方取消信号。 */
  signal?: AbortSignal;
  /** 超时毫秒数，默认 30 秒。 */
  timeoutMs?: number;
  /** 匿名请求，不附带访问令牌。 */
  anonymous?: boolean;
  /** 401 时是否尝试续期，默认 true。 */
  retryAuth?: boolean;
  /** 显式内容类型；省略时不设置。 */
  contentType?: string;
}

function isAbortError(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError';
}

/**
 * 判断是否为请求超时
 *
 * 超时与调用方主动取消要分开呈现；部分运行环境把 AbortSignal.timeout 的拒绝归入 AbortError，
 * 只有超时原因才按超时处理。
 */
function isTimeoutError(error: unknown): boolean {
  if (!(error instanceof DOMException)) return false;
  return error.name === 'TimeoutError'
    || (error.name === 'AbortError' && typeof error.message === 'string' && error.message.toLowerCase().includes('timeout'));
}

/** 发送一次 HTTP 请求，合并调用方信号与超时。 */
async function send(path: string, options: RequestOptions): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json', ...options.headers };
  if (options.contentType !== undefined) headers['Content-Type'] = options.contentType;
  if (options.anonymous !== true) {
    const token = getAccessToken();
    if (token !== null) headers.Authorization = 'Bearer ' + token;
  }

  const timeout = options.timeoutMs ?? 30_000;
  const signal = options.signal !== undefined && typeof AbortSignal.any === 'function'
    ? AbortSignal.any([options.signal, AbortSignal.timeout(timeout)])
    : options.signal ?? AbortSignal.timeout(timeout);

  return fetch(apiUrl(path, getApiBase()), {
    method: options.method ?? 'GET',
    headers,
    body: options.body ?? null,
    signal,
    credentials: 'same-origin',
    cache: 'no-store'
  });
}

function sessionExpiredError(): ApiError {
  return new ApiError({ status: 401, code: 'console.session_expired', message: 'The session expired.', kind: 'problem' });
}

function sessionRenewalError(): ApiError {
  return new ApiError({
    status: 0,
    code: 'console.network',
    message: 'The session could not be renewed.',
    kind: 'network'
  });
}

/**
 * 执行一次带 Bearer 认证的管理 API 请求
 *
 * 请求前补访问令牌；服务端返回 401 时强制换新令牌并重试一次。
 * 令牌被拒会清除会话，网络或服务临时故障保留会话并抛出可重试错误。
 *
 * @param path 相对 API 基地址的路径
 * @param options 请求方法、请求体、超时、取消信号与匿名标记
 * @returns 解析后的 JSON、纯文本响应，204 时返回 undefined
 * @throws ApiError 网络、超时、取消、HTTP 错误和无法续期时的统一错误
 */
export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  try {
    if (options.anonymous !== true && getAccessToken() === null && options.retryAuth !== false) {
      const restored = await renewAccessToken();
      if (restored === 'rejected') {
        expireSession();
        throw sessionExpiredError();
      }
      if (restored === 'transient') {
        throw sessionRenewalError();
      }
    }

    let response = await send(path, options);
    if (response.status === 401 && options.anonymous !== true && options.retryAuth !== false) {
      const renewed = await renewAccessToken(true);
      if (renewed === 'rejected') {
        expireSession();
        throw sessionExpiredError();
      }
      if (renewed === 'transient') {
        throw sessionRenewalError();
      }
      response = await send(path, options);
      if (response.status === 401) {
        expireSession();
        throw sessionExpiredError();
      }
    }

    if (!response.ok) {
      throw await toApiError(response);
    }

    if (response.status === 204) {
      return undefined as T;
    }
    const contentType = response.headers.get('content-type') ?? '';
    if (contentType.includes('json')) {
      return (await response.json()) as T;
    }
    return (await response.text()) as T;
  } catch (error) {
    if (error instanceof ApiError) throw error;
    if (isAbortError(error)) {
      throw new ApiError({ status: 0, code: 'console.aborted', message: 'Aborted', kind: 'aborted' });
    }
    if (isTimeoutError(error)) {
      throw new ApiError({ status: 0, code: 'console.timeout', message: 'The request timed out.', kind: 'timeout' });
    }
    throw new ApiError({
      status: 0,
      code: 'console.network',
      message: error instanceof Error ? error.message : 'Network request failed',
      kind: 'network'
    });
  }
}
