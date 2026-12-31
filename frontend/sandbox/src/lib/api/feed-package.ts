import { apiRequest } from '@/lib/api/client';
import type { PackageUploadOptions } from '@/lib/api/upload';
import type { TaskFeedTarget } from '@/stores/tasks';

/** 从插件包源安装或升级插件 */
export function runFeedPackage(
  target: TaskFeedTarget,
  kind: 'install' | 'upgrade',
  options: PackageUploadOptions,
  signal?: AbortSignal,
): Promise<unknown> {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(options)) {
    if (value === true) params.set(key, 'true');
  }
  const query = params.toString();
  const path =
    'plugins/sources/' + encodeURIComponent(target.sourceId) + '/' + kind + (query.length > 0 ? '?' + query : '');
  return apiRequest(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ pluginId: target.pluginId, version: target.version }),
    timeoutMs: 10 * 60_000,
    signal,
  });
}
