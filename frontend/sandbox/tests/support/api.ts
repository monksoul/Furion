import { vi } from 'vitest';

export interface ApiRoute {
  path: string;
  body: unknown;
  status?: number;
}

export function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  });
}

function requestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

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
    }),
  );
  return requested;
}
