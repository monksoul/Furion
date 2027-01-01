import { describe, expect, it } from 'vitest';
import { isFrameDenied, pluginApps, pluginAppUrl } from '@/lib/apps';
import type { PluginRow } from '@/lib/api/schemas';

function row(overrides: Partial<PluginRow> = {}): PluginRow {
  return {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.0.0',
    state: 'enabled',
    source: 'installed',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: '/furion/demo',
    ...overrides,
  };
}

function headers(values: Record<string, string>): Pick<Headers, 'get'> {
  return { get: (name: string) => values[name.toLowerCase()] ?? null };
}

describe('插件应用地址', () => {
  it('接受站内绝对路径与 HTTP(S) 地址', () => {
    expect(pluginAppUrl('/furion/demo')).toBe('/furion/demo');
    expect(pluginAppUrl('https://apps.example.com/demo')).toBe('https://apps.example.com/demo');
  });

  it('拒绝空值、根路径、协议相对与普通相对路径', () => {
    expect(pluginAppUrl(null)).toBeNull();
    expect(pluginAppUrl(undefined)).toBeNull();
    expect(pluginAppUrl('   ')).toBeNull();
    expect(pluginAppUrl('/')).toBeNull();
    expect(pluginAppUrl('//evil.example.com/app')).toBeNull();
    expect(pluginAppUrl('/\\evil.example.com/app')).toBeNull();
    expect(pluginAppUrl('demo/app')).toBeNull();
    expect(pluginAppUrl('javascript:alert(1)')).toBeNull();
  });
});

describe('运行中插件应用', () => {
  it('只保留已启用、可打开且有公开地址的插件', () => {
    const apps = pluginApps([
      row(),
      row({ pluginId: 'disabled', state: 'disabled' }),
      row({ pluginId: 'unaddressed', publicPath: null }),
      row({ pluginId: 'installed', state: 'installed' }),
      row({ pluginId: 'system-without-frontend', system: true }),
      row({ pluginId: 'furion-sandbox', system: true, slot: 'admin' }),
      row({ pluginId: 'furion-identity', system: true }),
    ]);

    expect(apps).toHaveLength(1);
    expect(apps[0]).toEqual({
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      iconUrl: null,
      installedAtUtc: null,
      description: null,
      url: '/furion/demo/',
    });
  });

  it('系统插件声明前端或位于根槽时可作为应用', () => {
    const apps = pluginApps(
      [
        row({ pluginId: 'system-frontend', name: 'System Frontend', system: true, publicPath: null }),
        row({ pluginId: 'root-app', name: 'Root App', system: true, slot: 'root', publicPath: '/' }),
      ],
      [
        {
          pluginId: 'system-frontend',
          version: '1.0.0',
          name: 'System Frontend',
          description: null,
          assetsBase: '/furion/system-frontend/',
          frontend: { path: 'wwwroot', entry: 'index.html', icon: null, basePath: null, cachePolicy: null },
        },
      ],
      '/furion',
    );

    expect(apps.map((app) => [app.pluginId, app.url])).toEqual([
      ['root-app', '/'],
      ['system-frontend', '/furion/system-frontend/'],
    ]);
  });

  it('根槽插件作为应用打开时使用宿主根地址', () => {
    const apps = pluginApps([
      row({
        pluginId: 'furion-marketplace',
        name: 'Furion Marketplace',
        slot: 'root',
        system: true,
        publicPath: '/',
      }),
    ]);

    expect(apps).toEqual([
      {
        pluginId: 'furion-marketplace',
        name: 'Furion Marketplace',
        version: '1.0.0',
        iconUrl: null,
        installedAtUtc: null,
        description: null,
        url: '/',
      },
    ]);
  });

  it('按安装或升级时间从新到旧排列', () => {
    const apps = pluginApps([
      row({ pluginId: 'old', installedAtUtc: '2026-01-01T00:00:00Z' }),
      row({ pluginId: 'new', installedAtUtc: '2026-02-01T00:00:00Z' }),
      row({ pluginId: 'middle', installedAtUtc: '2026-01-15T00:00:00Z' }),
    ]);

    expect(apps.map((app) => app.pluginId)).toEqual(['new', 'middle', 'old']);
  });

  it('优先使用引导载荷里的插件前端地址', () => {
    const apps = pluginApps(
      [row({ publicPath: '/' })],
      [
        {
          pluginId: 'demo',
          version: '1.0.0',
          name: 'Demo',
          description: 'Demo plugin',
          assetsBase: '/furion/demo/app',
          frontend: { path: 'wwwroot', entry: 'index.html', icon: null, basePath: 'app', cachePolicy: null },
        },
      ],
      '/furion',
    );

    expect(apps[0]?.url).toBe('/furion/demo/app/');
    expect(apps[0]?.description).toBe('Demo plugin');
  });

  it('插件有根公开地址时先走根地址，以前端资源地址兜底', () => {
    const apps = pluginApps(
      [row({ publicPath: '/furion/demo' })],
      [
        {
          pluginId: 'demo',
          version: '1.0.0',
          name: 'Demo',
          description: null,
          assetsBase: '/furion/demo/app',
          frontend: { path: 'wwwroot', entry: 'index.html', icon: null, basePath: 'app', cachePolicy: null },
        },
      ],
      '/furion',
    );

    expect(apps[0]?.url).toBe('/furion/demo/');
  });

  it('没有前端载荷时按插件槽位和 API 前缀拼地址', () => {
    const apps = pluginApps([row({ publicPath: '/' })], [], '/furion');
    expect(apps[0]?.url).toBe('/furion/demo/');
  });

  it('补充只在引导载荷中出现的插件前端', () => {
    const apps = pluginApps(
      [],
      [
        {
          pluginId: 'only-frontend',
          version: '1.0.0',
          name: 'Only Frontend',
          description: null,
          assetsBase: '/furion/only-frontend/',
          frontend: { path: 'wwwroot', entry: 'index.html', icon: null, basePath: null, cachePolicy: null },
        },
      ],
      '/furion',
    );

    expect(apps).toEqual([
      {
        pluginId: 'only-frontend',
        name: 'Only Frontend',
        version: '1.0.0',
        iconUrl: null,
        installedAtUtc: null,
        description: null,
        url: '/furion/only-frontend/',
      },
    ]);
  });

  it('没有可打开应用时返回空数组', () => {
    expect(pluginApps([])).toEqual([]);
    expect(pluginApps([row({ publicPath: null }), row({ state: 'disabled' })])).toEqual([]);
    expect(pluginApps([row({ publicPath: '/' })])).toEqual([]);
  });

  it('排除内置插件 furion-identity 与 furion-sandbox', () => {
    const apps = pluginApps([
      row({ pluginId: 'furion-identity', system: true }),
      row({ pluginId: 'furion-sandbox', system: true }),
      row({ pluginId: 'demo' }),
    ]);

    expect(apps.map((app) => app.pluginId)).toEqual(['demo']);
  });
});

describe('iframe 嵌入限制', () => {
  it('识别 X-Frame-Options 与 frame-ancestors', () => {
    expect(isFrameDenied(headers({ 'x-frame-options': 'DENY' }))).toBe(true);
    expect(isFrameDenied(headers({ 'x-frame-options': 'SAMEORIGIN' }))).toBe(false);
    expect(isFrameDenied(headers({ 'content-security-policy': "frame-ancestors 'none'" }))).toBe(true);
    expect(isFrameDenied(headers({ 'content-security-policy': "frame-ancestors 'self'" }))).toBe(false);
    expect(isFrameDenied(headers({}))).toBe(false);
  });
});
