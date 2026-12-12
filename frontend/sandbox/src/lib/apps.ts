import type { Bootstrap, PluginRow } from '@/lib/api/schemas';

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
  /** 插件前端访问地址 */
  url: string;
}

/** 解析插件公开地址，接受站内根路径与 HTTP 地址，无有效地址时返回空 */
export function pluginAppUrl(publicPath: string | null | undefined): string | null {
  if (publicPath === null || publicPath === undefined) return null;
  const value = publicPath.trim();
  if (value.length === 0 || value === '/' || value.startsWith('//')) return null;
  if (value.startsWith('/')) return value;
  return /^https?:\/\//i.test(value) ? value : null;
}

/** 规范应用地址，目录地址补齐斜杠 */
export function normalizeAppUrl(raw: string | null | undefined): string | null {
  if (raw === null || raw === undefined) return null;
  const value = raw.trim();
  if (value.length === 0 || value === '/' || value.startsWith('//')) return null;
  if (!value.startsWith('/') && !/^https?:\/\//i.test(value)) return null;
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
    if (item.state !== 'enabled' || item.system) continue;
    const frontend = frontendById.get(item.pluginId);
    const frontendUrl = normalizeAppUrl(frontend?.assetsBase);
    const publicPath = pluginAppUrl(item.publicPath);
    let url: string | null = frontendUrl;
    if (url === null && publicPath !== null && pathIsExternal(publicPath)) url = normalizeAppUrl(publicPath);
    if (url === null && publicPath !== null) url = normalizeAppUrl(publicPath);
    if (url === null && item.slot === 'plugin' && apiPrefix !== null) url = pluginSlotUrl(apiPrefix, item.pluginId);
    if (url === null) continue;
    seen.add(item.pluginId);
    apps.push({ pluginId: item.pluginId, name: item.name, version: item.version, iconUrl: item.iconUrl, url });
  }

  for (const frontend of frontends) {
    if (seen.has(frontend.pluginId)) continue;
    const row = items.find((item) => item.pluginId === frontend.pluginId);
    if (row?.system === true) continue;
    const url = normalizeAppUrl(frontend.assetsBase);
    if (url === null) continue;
    seen.add(frontend.pluginId);
    apps.push({
      pluginId: frontend.pluginId,
      name: frontend.name,
      version: frontend.version,
      iconUrl: row?.iconUrl ?? null,
      url,
    });
  }

  return apps;
}

/** 判断地址是否为外部地址 */
function pathIsExternal(value: string): boolean {
  return /^https?:\/\//i.test(value);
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
