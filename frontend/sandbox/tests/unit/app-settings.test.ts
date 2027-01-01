import { describe, expect, it } from 'vitest';
import { EMPTY_APP_SETTINGS, menuLabel, menuSections, orderedApps, pinnedApps } from '@/hooks/use-app-settings';
import type { AppSettings } from '@/lib/api/schemas';
import type { PluginApp } from '@/lib/apps';

function app(pluginId: string): PluginApp {
  return {
    pluginId,
    name: pluginId.toUpperCase(),
    version: '1.0.0',
    iconUrl: null,
    installedAtUtc: null,
    description: null,
    url: '/' + pluginId + '/',
  };
}

function settings(partial: Partial<AppSettings>): AppSettings {
  return { ...EMPTY_APP_SETTINGS, ...partial };
}

describe('应用设置派生', () => {
  it('置顶按设置顺序且跳过已不存在的应用', () => {
    const apps = [app('a'), app('b')];
    const pinned = pinnedApps(apps, settings({ pinnedPluginIds: ['b', 'gone', 'a'] }));
    expect(pinned.map((item) => item.pluginId)).toEqual(['b', 'a']);
  });

  it('空设置时全部应用归入默认分组', () => {
    const sections = menuSections([app('a'), app('b')], EMPTY_APP_SETTINGS, '插件');
    expect(sections).toHaveLength(1);
    expect(sections[0]?.name).toBe('插件');
    expect(sections[0]?.apps.map((item) => item.pluginId)).toEqual(['a', 'b']);
  });

  it('按分组顺序输出且未归组的应用归入默认分组', () => {
    const sections = menuSections(
      [app('a'), app('b'), app('c')],
      settings({
        groups: [
          { name: '运维', pluginIds: ['c', 'b'] },
          { name: '文档', pluginIds: ['gone'] },
        ],
      }),
      '插件',
    );
    expect(sections.map((section) => section.name)).toEqual(['运维', '插件']);
    expect(sections[0]?.apps.map((item) => item.pluginId)).toEqual(['c', 'b']);
    expect(sections[1]?.apps.map((item) => item.pluginId)).toEqual(['a']);
  });

  it('未归组顺序优先于应用原始顺序', () => {
    const sections = menuSections([app('a'), app('b'), app('c')], settings({ ungroupedPluginIds: ['c', 'a'] }), '插件');
    expect(sections[0]?.apps.map((item) => item.pluginId)).toEqual(['c', 'a', 'b']);
  });

  it('未归组顺序里的插件被分组占用时让位给分组', () => {
    const sections = menuSections(
      [app('a'), app('b')],
      settings({ groups: [{ name: '运维', pluginIds: ['a'] }], ungroupedPluginIds: ['a', 'b'] }),
      '插件',
    );
    expect(sections[0]?.apps.map((item) => item.pluginId)).toEqual(['a']);
    expect(sections[1]?.apps.map((item) => item.pluginId)).toEqual(['b']);
  });

  it('有别名时菜单项显示别名', () => {
    const aliases = { a: '文档' };
    expect(menuLabel(app('a'), aliases)).toBe('文档');
    expect(menuLabel(app('b'), aliases)).toBe('B');
  });

  it('全部应用按菜单顺序输出', () => {
    const ordered = orderedApps(
      [app('a'), app('b'), app('c')],
      settings({ groups: [{ name: '运维', pluginIds: ['c'] }], ungroupedPluginIds: ['b'] }),
    );
    expect(ordered.map((item) => item.pluginId)).toEqual(['c', 'b', 'a']);
  });
});
