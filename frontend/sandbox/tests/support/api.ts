import { vi } from 'vitest';

/** 一条按 URL 子串匹配的模拟响应。 */
export interface ApiRoute {
  path: string;
  body: unknown;
  status?: number;
}

export function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' }
  });
}

function requestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

/**
 * 用固定响应替换 fetch，返回实际请求过的 URL 列表。
 *
 * 路由按声明顺序做包含匹配，因此具体路径（如 `/plugins/demo/health`）必须
 * 排在宽泛路径（如 `/plugins`）之前。
 */
export function stubApi(routes: ApiRoute[]): string[] {
  const requested: string[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const url = requestUrl(input);
      requested.push(url);
      const route = routes.find((candidate) => url.includes(candidate.path));
      if (route === undefined) {
        return jsonResponse({ code: 'test.not_found', detail: 'No mock route for ' + url }, 404);
      }
      return jsonResponse(route.body, route.status ?? 200);
    })
  );
  return requested;
}
