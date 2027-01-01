import type { Bootstrap, PluginRow } from '@/lib/api/schemas';
import { safeSitePath } from '@/lib/format';

/** 引导载荷中的插件前端 */
type FrontendPlugin = Bootstrap['plugins'][number];

/** 可在控制台内打开的应用 */
export interface PluginApp {
  /** 插件标识 */
  pluginId: string;
  /** 插件展示名称 */
  name: string;
  /** 插件版本 */
  version: string;
  /** 插件图标地址 */
  iconUrl: string | null;
  /** 插件安装或升级时间 */
  installedAtUtc: string | null;
  /** 插件简介，来自引导载荷 */
  description?: string | null;
  /** 插件前端访问地址 */
  url: string;
}

/** 解析插件公开地址，接受站内根路径与 HTTP 地址，无有效地址时返回空 */
export function pluginAppUrl(publicPath: string | null | undefined): string | null {
  if (publicPath === null || publicPath === undefined) return null;
  const value = publicPath.trim();
  if (value.length === 0 || value === '/') return null;
  if (value.startsWith('/')) return safeSitePath(value);
  return /^https?:\/\//i.test(value) ? value : null;
}

/** 规范应用地址，目录地址补齐斜杠 */
export function normalizeAppUrl(raw: string | null | undefined): string | null {
  if (raw === null || raw === undefined) return null;
  const value = raw.trim();
  if (value.length === 0 || value === '/') return null;
  if (value.startsWith('/')) {
    if (safeSitePath(value) === null) return null;
  } else if (!/^https?:\/\//i.test(value)) {
    return null;
  }
  if (value.startsWith('http://') || value.startsWith('https://')) return value;
  const suffixIndex = value.search(/[?#]/);
  const path = suffixIndex === -1 ? value : value.slice(0, suffixIndex);
  const suffix = suffixIndex === -1 ? '' : value.slice(suffixIndex);
  const lastSegment = path.slice(path.lastIndexOf('/') + 1);
  if (path.endsWith('/') || lastSegment.includes('.')) return value;
  return path + '/' + suffix;
}

/** 按 API 前缀拼出插件槽前端地址 */
function pluginSlotUrl(apiPrefix: string, pluginId: string): string {
  const prefix = apiPrefix.endsWith('/') ? apiPrefix.slice(0, -1) : apiPrefix;
  return prefix + '/' + encodeURIComponent(pluginId) + '/';
}

/** 从插件列表与引导载荷筛出可打开的应用 */
export function pluginApps(
  items: readonly PluginRow[],
  frontends: readonly FrontendPlugin[] = [],
  apiPrefix: string | null = null,
): PluginApp[] {
  const frontendById = new Map(frontends.map((plugin) => [plugin.pluginId, plugin]));
  const apps: PluginApp[] = [];
  const seen = new Set<string>();

  for (const item of items) {
    if (item.state !== 'enabled') continue;
    const frontend = frontendById.get(item.pluginId);
    if (item.system && item.slot !== 'root' && frontend === undefined) continue;
    let url: string | null;
    if (item.slot === 'root') {
      url = '/';
    } else {
      const publicPath = pluginAppUrl(item.publicPath);
      url = publicPath === null ? null : normalizeAppUrl(publicPath);
      if (url === null) url = normalizeAppUrl(frontend?.assetsBase);
      if (url === null && item.slot === 'plugin' && apiPrefix !== null) url = pluginSlotUrl(apiPrefix, item.pluginId);
    }
    if (url === null) continue;
    seen.add(item.pluginId);
    apps.push({
      pluginId: item.pluginId,
      name: item.name,
      version: item.version,
      iconUrl: item.iconUrl,
      installedAtUtc: item.installedAtUtc ?? null,
      description: frontend?.description ?? null,
      url,
    });
  }

  for (const frontend of frontends) {
    if (seen.has(frontend.pluginId)) continue;
    const row = items.find((item) => item.pluginId === frontend.pluginId);
    const url = normalizeAppUrl(frontend.assetsBase);
    if (url === null) continue;
    seen.add(frontend.pluginId);
    apps.push({
      pluginId: frontend.pluginId,
      name: frontend.name,
      version: frontend.version,
      iconUrl: row?.iconUrl ?? null,
      installedAtUtc: row?.installedAtUtc ?? null,
      description: frontend.description,
      url,
    });
  }

  return apps.sort(comparePluginAppInstalledAt);
}

/** 按安装或升级时间从新到旧排列应用 */
function comparePluginAppInstalledAt(left: PluginApp, right: PluginApp): number {
  const leftTime = left.installedAtUtc === null ? NaN : Date.parse(left.installedAtUtc);
  const rightTime = right.installedAtUtc === null ? NaN : Date.parse(right.installedAtUtc);
  const leftValid = Number.isFinite(leftTime);
  const rightValid = Number.isFinite(rightTime);
  if (leftValid && rightValid && leftTime !== rightTime) return rightTime - leftTime;
  if (leftValid !== rightValid) return leftValid ? -1 : 1;
  return left.pluginId < right.pluginId ? -1 : left.pluginId > right.pluginId ? 1 : 0;
}

/** 应用 iframe 刷新事件名 */
export const APP_FRAME_REFRESH_EVENT = 'furion:refresh-app-frame';

/** 请求刷新当前应用 iframe */
export function refreshAppFrame(): void {
  if (typeof window === 'undefined') return;
  window.dispatchEvent(new Event(APP_FRAME_REFRESH_EVENT));
}

/** 判断响应头是否拒绝 iframe 嵌入 */
export function isFrameDenied(headers: Pick<Headers, 'get'>): boolean {
  const xFrameOptions = (headers.get('x-frame-options') ?? '').trim().toLowerCase();
  if (xFrameOptions === 'deny') return true;
  const contentSecurityPolicy = headers.get('content-security-policy') ?? '';
  const directive = contentSecurityPolicy
    .split(';')
    .map((part) => part.trim().toLowerCase())
    .find((part) => part.startsWith('frame-ancestors'));
  if (directive === undefined) return false;
  const values = directive.slice('frame-ancestors'.length).trim().split(/\s+/);
  return values.includes("'none'") || !values.some((value) => value === "'self'" || value === '*');
}
