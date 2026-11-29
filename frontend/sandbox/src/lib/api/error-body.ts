import { ApiError, parseRetryAfter, type IdentityDenial, type TrustDenial } from '@/lib/errors';

/** 从 problem+json 错误体里取出的通用字段。 */
interface ProblemFields {
  code: string | null;
  detail: string | null;
  traceId: string | null;
  title: string | null;
}

const ProblemSchema = {
  read(value: Record<string, unknown>): ProblemFields {
    const text = (key: string): string | null => {
      const candidate = value[key];
      return typeof candidate === 'string' && candidate.length > 0 ? candidate : null;
    };
    return { code: text('code'), detail: text('detail'), traceId: text('traceId'), title: text('title') };
  }
};

/** 读取 409 信任拒绝体；缺少指纹或插件标识时不算该形状。 */
function readTrust(value: Record<string, unknown>): TrustDenial | null {
  if (typeof value.fingerprint !== 'string' || typeof value.pluginId !== 'string') return null;
  return {
    pluginId: value.pluginId,
    fingerprint: value.fingerprint,
    signer: typeof value.signer === 'string' ? value.signer : '',
    code: typeof value.code === 'string' ? value.code : '',
    message: typeof value.message === 'string' ? value.message : ''
  };
}

/** 读取 409 保留身份拒绝体；缺少原因或插件标识时不算该形状。 */
function readIdentity(value: Record<string, unknown>): IdentityDenial | null {
  if (typeof value.reason !== 'string' || typeof value.pluginId !== 'string') return null;
  return {
    pluginId: value.pluginId,
    reason: value.reason,
    code: typeof value.code === 'string' ? value.code : '',
    message: typeof value.message === 'string' ? value.message : ''
  };
}

/**
 * 解析响应文本里的 JSON 对象
 *
 * 不依赖 content-type：部分宿主会把 problem+json 标成 text/plain。
 * 空文本、非 JSON、数组与标量一律返回 null。
 *
 * @param text 响应原文
 * @returns 解析后的 JSON 对象；无法解析时返回 null
 */
function readJsonObject(text: string): Record<string, unknown> | null {
  const trimmed = text.trim();
  if (!trimmed.startsWith('{')) return null;
  try {
    const value: unknown = JSON.parse(trimmed);
    return typeof value === 'object' && value !== null && !Array.isArray(value)
      ? (value as Record<string, unknown>)
      : null;
  } catch {
    return null;
  }
}

/**
 * 读取原生 ValidationProblemDetails 的字段错误表
 *
 * `[ApiController]` 的模型校验失败没有 Furion 的稳定 `code`，只有 `errors` 对象；
 * 取出来放进 ApiError 的 details 便于调用方展示。
 *
 * @param value 已解析的 JSON 错误体
 * @returns 字段错误表；不存在时返回 null
 */
function readValidationErrors(value: Record<string, unknown>): Record<string, unknown> | null {
  const errors = value.errors;
  return typeof errors === 'object' && errors !== null && !Array.isArray(errors)
    ? (errors as Record<string, unknown>)
    : null;
}

/**
 * 把 JSON 错误体归一化为 ApiError
 *
 * 409 的两种专用拒绝体按字段分流；其余 JSON 体一律按 problem 处理，
 * 原生 ValidationProblemDetails 始终走 problem 分支，不会被识别成 trust/identity。
 *
 * @param response 非 2xx 响应
 * @param value 已解析的 JSON 错误体
 * @param retryAfterMs 已解析的 Retry-After 毫秒数
 * @returns 归一化后的失败
 */
function jsonApiError(response: Response, value: Record<string, unknown>, retryAfterMs: number | null): ApiError {
  const trust = response.status === 409 ? readTrust(value) : null;
  if (trust !== null) {
    return new ApiError({
      status: response.status,
      message: trust.message || trust.code,
      code: trust.code,
      kind: 'trust',
      trust,
      retryAfterMs
    });
  }
  const identity = response.status === 409 ? readIdentity(value) : null;
  if (identity !== null) {
    return new ApiError({
      status: response.status,
      message: identity.message || identity.code,
      code: identity.code,
      kind: 'identity',
      identity,
      retryAfterMs
    });
  }
  const problem = ProblemSchema.read(value);
  const failureReason = typeof value.failureReason === 'string' && value.failureReason.length > 0
    ? value.failureReason
    : null;
  const note = typeof value.note === 'string' && value.note.length > 0 ? value.note : null;
  const validationErrors = readValidationErrors(value);
  return new ApiError({
    status: response.status,
    message:
      failureReason
      ?? problem.detail
      ?? note
      ?? problem.title
      ?? problem.code
      ?? `The server returned HTTP ${response.status}.`,
    code: problem.code,
    traceId: problem.traceId,
    kind: 'problem',
    details: value.details ?? validationErrors ?? null,
    note,
    retryAfterMs
  });
}

/**
 * 把非 2xx 响应归一化为 ApiError
 *
 * 覆盖五种失败形状：problem+json、空 body、纯文本 413、原生校验 ProblemDetails、
 * 以及 409 的 trust/identity 专用体；空 body 不编造错误文案，kind 与可解析错误区分。
 *
 * @param response 非 2xx 响应
 * @returns 归一化后的失败
 */
export async function toApiError(response: Response): Promise<ApiError> {
  const retryAfterMs = parseRetryAfter(response.headers.get('retry-after'));
  const text = await response.text().catch(() => '');
  const value = readJsonObject(text);
  if (value !== null) return jsonApiError(response, value, retryAfterMs);

  const plainText = text.trim();
  if (plainText.length === 0) {
    return new ApiError({
      status: response.status,
      message: `The server returned HTTP ${response.status} without a response body.`,
      kind: response.status === 413 ? 'too-large' : 'unknown',
      retryAfterMs
    });
  }
  return new ApiError({
    status: response.status,
    message: plainText,
    kind: response.status === 413 ? 'too-large' : 'unknown',
    body: text,
    retryAfterMs
  });
}
