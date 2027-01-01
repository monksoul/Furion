import { afterEach, describe, expect, it, vi } from 'vitest';
import { apiRequest } from '@/lib/api/client';
import { ApiError } from '@/lib/errors';

function stubResponse(response: Response): void {
  vi.stubGlobal(
    'fetch',
    vi.fn(async () => response),
  );
}

async function failureOf(path: string): Promise<ApiError> {
  try {
    await apiRequest(path, { anonymous: true, retryAuth: false });
  } catch (error) {
    if (error instanceof ApiError) return error;
    throw error;
  }
  throw new Error('期望请求失败，但请求成功返回');
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('管理 API 失败形状', () => {
  it('problem+json 保留 code、traceId 与 details', async () => {
    stubResponse(
      new Response(
        JSON.stringify({
          type: 'https://httpstatuses.io/400',
          title: 'Bad Request',
          status: 400,
          detail: 'The plugin was not found.',
          instance: '/furion/plugins/missing',
          code: 'plugin.not_found',
          pluginId: 'furion-sandbox',
          traceId: 'trace-1',
          details: { field: 'id' },
        }),
        { status: 400, headers: { 'content-type': 'application/problem+json; charset=utf-8' } },
      ),
    );

    const error = await failureOf('plugins/missing');
    expect(error.kind).toBe('problem');
    expect(error.status).toBe(400);
    expect(error.code).toBe('plugin.not_found');
    expect(error.traceId).toBe('trace-1');
    expect(error.details).toEqual({ field: 'id' });
    expect(error.message).toBe('The plugin was not found.');
  });

  it('content-type 不是 json 但 body 含 code 时仍按 problem 处理', async () => {
    stubResponse(
      new Response(JSON.stringify({ code: 'plugin.reload_failed', detail: 'reload failed' }), {
        status: 400,
        headers: { 'content-type': 'text/plain' },
      }),
    );

    const error = await failureOf('plugins/demo/reload');
    expect(error.kind).toBe('problem');
    expect(error.code).toBe('plugin.reload_failed');
    expect(error.message).toBe('reload failed');
  });

  it('空 body 的 403/404/500/503 不编造错误文案，且与 problem 区分', async () => {
    for (const status of [403, 404, 500, 503]) {
      stubResponse(new Response(null, { status }));
      const error = await failureOf('plugins');
      expect(error.status).toBe(status);
      expect(error.kind).toBe('unknown');
      expect(error.code).toBeNull();
      expect(error.traceId).toBeNull();
      expect(error.body).toBeNull();
      expect(error.message).toContain('without a response body');
    }
  });

  it('纯文本 413 归为 too-large 并保留后端原文', async () => {
    const text = 'The plugin package is too large (2048 bytes). The limit is 1024 bytes.';
    stubResponse(new Response(text, { status: 413, headers: { 'content-type': 'text/plain; charset=utf-8' } }));

    const error = await failureOf('plugins');
    expect(error.kind).toBe('too-large');
    expect(error.status).toBe(413);
    expect(error.message).toBe(text);
    expect(error.body).toBe(text);
  });

  it('原生 ValidationProblemDetails 没有 code 时按 problem 处理并保留 errors', async () => {
    const errors = {
      Fingerprint: ['Fingerprint must contain exactly 64 hexadecimal characters.'],
    };
    stubResponse(
      new Response(
        JSON.stringify({
          type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
          title: 'One or more validation errors occurred.',
          status: 400,
          errors,
        }),
        { status: 400, headers: { 'content-type': 'application/problem+json' } },
      ),
    );

    const error = await failureOf('plugins/trusted-authors');
    expect(error.kind).toBe('problem');
    expect(error.code).toBeNull();
    expect(error.traceId).toBeNull();
    expect(error.message).toContain('validation');
    expect(error.details).toEqual(errors);
  });

  it('409 信任拒绝按 fingerprint 与 pluginId 识别', async () => {
    stubResponse(
      new Response(
        JSON.stringify({
          pluginId: 'demo',
          fingerprint: 'A'.repeat(64),
          signer: 'Furion',
          code: 'plugin.trust_untrusted',
          message: 'The package author is not trusted.',
        }),
        { status: 409, headers: { 'content-type': 'application/json' } },
      ),
    );

    const error = await failureOf('plugins');
    expect(error.kind).toBe('trust');
    expect(error.code).toBe('plugin.trust_untrusted');
    expect(error.trust?.fingerprint).toBe('A'.repeat(64));
    expect(error.trust?.pluginId).toBe('demo');
    expect(error.message).toBe('The package author is not trusted.');
  });

  it('409 保留身份拒绝按 reason 与 pluginId 识别', async () => {
    stubResponse(
      new Response(
        JSON.stringify({
          pluginId: 'furion-demo',
          reason: 'reservedPrefix',
          code: 'plugin.id_reserved',
          message: 'The plugin identity is reserved.',
        }),
        { status: 409, headers: { 'content-type': 'application/json' } },
      ),
    );

    const error = await failureOf('plugins');
    expect(error.kind).toBe('identity');
    expect(error.code).toBe('plugin.id_reserved');
    expect(error.identity?.reason).toBe('reservedPrefix');
    expect(error.identity?.pluginId).toBe('furion-demo');
  });

  it('非 409 的 JSON 即使带 pluginId 与 fingerprint 也不误判为 trust', async () => {
    stubResponse(
      new Response(
        JSON.stringify({
          pluginId: 'demo',
          fingerprint: 'A'.repeat(64),
          code: 'plugin.not_found',
          detail: 'not installed',
        }),
        { status: 400, headers: { 'content-type': 'application/problem+json' } },
      ),
    );

    const error = await failureOf('plugins');
    expect(error.kind).toBe('problem');
    expect(error.trust).toBeNull();
    expect(error.code).toBe('plugin.not_found');
  });

  it('带 body 的重启失败 503 保留 failureReason', async () => {
    stubResponse(
      new Response(JSON.stringify({ restarted: false, failureReason: 'The new host process did not start.' }), {
        status: 503,
        headers: { 'content-type': 'application/json' },
      }),
    );

    const error = await failureOf('host/restart');
    expect(error.kind).toBe('problem');
    expect(error.status).toBe(503);
    expect(error.message).toBe('The new host process did not start.');
  });

  it('普通 JSON 错误体的 message 字段作为兜底原文', async () => {
    stubResponse(
      new Response(
        JSON.stringify({
          code: 'host.garbage_collection_in_progress',
          message: 'A garbage collection is already running.',
        }),
        { status: 409, headers: { 'content-type': 'application/json' } },
      ),
    );

    const error = await failureOf('host/memory/collect');
    expect(error.kind).toBe('problem');
    expect(error.code).toBe('host.garbage_collection_in_progress');
    expect(error.message).toBe('A garbage collection is already running.');
  });

  it('设置写入 503 保留后端 note 供界面展示未应用原因', async () => {
    const note = 'The runtime configuration writer is not available; the change was not applied.';
    stubResponse(
      new Response(JSON.stringify({ key: 'Furion:RoutePrefix', changed: false, note }), {
        status: 503,
        headers: { 'content-type': 'application/json' },
      }),
    );

    const error = await failureOf('settings/Furion%3ARoutePrefix');
    expect(error.kind).toBe('problem');
    expect(error.note).toBe(note);
    expect(error.message).toBe(note);
  });
});
