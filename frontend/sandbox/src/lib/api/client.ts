import { ApiError } from '@/lib/errors';
import { apiUrl, getApiBase } from '@/lib/api/base';
import { toApiError } from '@/lib/api/error-body';
import { expireSession, getAccessToken, renewAccessToken } from '@/lib/auth/session';

/** 管理 API 请求选项 */
interface RequestOptions {
  /** HTTP 方法 */
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  /** 请求体 */
  body?: BodyInit | null;
  /** 额外请求头 */
  headers?: Record<string, string>;
  /** 调用方取消信号 */
  signal?: AbortSignal;
  /** 超时毫秒数 */
  timeoutMs?: number;
  /** 匿名请求 */
  anonymous?: boolean;
  /** 401 时是否尝试续期 */
  retryAuth?: boolean;
  /** 显式内容类型 */
  contentType?: string;
  /** 路径已是站内绝对路径 */
  absolute?: boolean;
}

function isAbortError(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError';
}

/** 判断是否为请求超时 */
function isTimeoutError(error: unknown): boolean {
  if (!(error instanceof DOMException)) return false;
  return (
    error.name === 'TimeoutError' ||
    (error.name === 'AbortError' &&
      typeof error.message === 'string' &&
      error.message.toLowerCase().includes('timeout'))
  );
}

/** 发送一次 HTTP 请求 */
async function send(path: string, options: RequestOptions): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json', ...options.headers };
  if (options.contentType !== undefined) headers['Content-Type'] = options.contentType;
  if (options.anonymous !== true) {
    const token = getAccessToken();
    if (token !== null) headers.Authorization = 'Bearer ' + token;
  }

  const timeout = options.timeoutMs ?? 30_000;
  const signal =
    options.signal !== undefined && typeof AbortSignal.any === 'function'
      ? AbortSignal.any([options.signal, AbortSignal.timeout(timeout)])
      : (options.signal ?? AbortSignal.timeout(timeout));

  const target = options.absolute === true ? path : apiUrl(path, getApiBase());
  return fetch(target, {
    method: options.method ?? 'GET',
    headers,
    body: options.body ?? null,
    signal,
    credentials: 'same-origin',
    cache: 'no-store',
  });
}

function sessionExpiredError(): ApiError {
  return new ApiError({
    status: 401,
    code: 'console.session_expired',
    message: 'The session expired.',
    kind: 'problem',
  });
}

function sessionRenewalError(): ApiError {
  return new ApiError({
    status: 0,
    code: 'console.network',
    message: 'The session could not be renewed.',
    kind: 'network',
  });
}

/** 判断是否认证守门服务故障 */
function isAuthenticationGateError(error: ApiError): boolean {
  return (
    error.code === 'authentication.gate_missing' ||
    error.code === 'authentication.gate_timeout' ||
    error.code === 'authentication.gate_faulted'
  );
}

/** 发送带 Bearer 认证的请求并返回响应 */
async function sendWithAuth(path: string, options: RequestOptions): Promise<Response> {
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
    const failed = await toApiError(response);
    if (isAuthenticationGateError(failed)) throw failed;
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
      const retryFailed = await toApiError(response);
      if (isAuthenticationGateError(retryFailed)) throw retryFailed;
      expireSession();
      throw sessionExpiredError();
    }
  }

  if (!response.ok) {
    throw await toApiError(response);
  }

  return response;
}

/** 把请求异常归一成 ApiError */
function toRequestError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  if (isAbortError(error)) {
    return new ApiError({ status: 0, code: 'console.aborted', message: 'Aborted', kind: 'aborted' });
  }
  if (isTimeoutError(error)) {
    return new ApiError({ status: 0, code: 'console.timeout', message: 'The request timed out.', kind: 'timeout' });
  }
  return new ApiError({
    status: 0,
    code: 'console.network',
    message: error instanceof Error ? error.message : 'Network request failed',
    kind: 'network',
  });
}

/** 发送带 Bearer 认证的管理 API 请求 */
export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  try {
    const response = await sendWithAuth(path, options);
    if (response.status === 204) {
      return undefined as T;
    }
    const contentType = response.headers.get('content-type') ?? '';
    if (contentType.includes('json')) {
      return (await response.json()) as T;
    }
    return (await response.text()) as T;
  } catch (error) {
    throw toRequestError(error);
  }
}

/** 发送带 Bearer 认证的请求并返回字节内容 */
export async function apiRequestBlob(path: string, options: RequestOptions = {}): Promise<Blob> {
  try {
    const response = await sendWithAuth(path, options);
    return await response.blob();
  } catch (error) {
    throw toRequestError(error);
  }
}
