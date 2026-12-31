import { describe, expect, it } from 'vitest';
import { feedActionKey, resolveFeedVersionAction } from '@/lib/plugins/feed-package-actions';
import type { FeedPackage } from '@/lib/api/schemas';

function packageWith(overrides: Partial<FeedPackage>): FeedPackage {
  return {
    sourceId: 'src-1',
    sourceName: 'Local',
    pluginId: 'demo',
    name: 'Demo',
    description: null,
    author: null,
    license: null,
    tags: [],
    latestVersion: '2.0.0',
    versions: [
      {
        version: '2.0.0',
        publishedAtUtc: null,
        sha256: null,
        sizeBytes: 0,
        yanked: false,
        targetFurionVersion: null,
        signed: false,
        signer: null,
      },
      {
        version: '1.0.0',
        publishedAtUtc: null,
        sha256: null,
        sizeBytes: 0,
        yanked: false,
        targetFurionVersion: null,
        signed: false,
        signer: null,
      },
    ],
    iconUrl: null,
    homepage: null,
    company: null,
    repository: null,
    hasIcon: false,
    installed: false,
    installedVersion: null,
    upgradeAvailable: false,
    ...overrides,
  };
}

describe('插件源版本动作', () => {
  it('未安装时安装最新版本', () => {
    expect(resolveFeedVersionAction(packageWith({}), '2.0.0')).toEqual({
      mode: 'install',
      allowDowngrade: false,
      labelKey: 'install',
    });
  });

  it('已安装同一版本时没有动作', () => {
    const item = packageWith({ installed: true, installedVersion: '2.0.0' });
    expect(resolveFeedVersionAction(item, '2.0.0')).toBeNull();
  });

  it('更高版本为升级且不需要允许降级', () => {
    const item = packageWith({ installed: true, installedVersion: '1.0.0' });
    expect(resolveFeedVersionAction(item, '2.0.0')).toEqual({
      mode: 'upgrade',
      allowDowngrade: false,
      labelKey: 'upgrade',
    });
  });

  it('更低版本为降级且需要允许降级', () => {
    const item = packageWith({ installed: true, installedVersion: '2.0.0' });
    expect(resolveFeedVersionAction(item, '1.0.0')).toEqual({
      mode: 'upgrade',
      allowDowngrade: true,
      labelKey: 'downgrade',
    });
  });

  it('版本不在列表时按切换版本处理', () => {
    const item = packageWith({ installed: true, installedVersion: '9.9.9' });
    expect(resolveFeedVersionAction(item, '1.0.0')).toEqual({
      mode: 'upgrade',
      allowDowngrade: true,
      labelKey: 'switchVersion',
    });
  });

  it('动作忙碌键包含源、插件与版本', () => {
    expect(feedActionKey('src-1', 'demo', '1.0.0')).toBe('src-1:demo:1.0.0');
  });
});
