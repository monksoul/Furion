import { describe, expect, it } from 'vitest';
import type { AppSettings } from '@/lib/api/schemas';
import {
  MAX_APP_SETTINGS_ALIAS_LENGTH,
  MAX_APP_SETTINGS_GROUPS,
  MAX_APP_SETTINGS_GROUP_NAME_LENGTH,
  MAX_APP_SETTINGS_PINNED,
  MAX_APP_SETTINGS_PLUGINS_PER_GROUP,
  validateAppSettings,
} from '@/lib/apps-settings-validation';

function settings(partial: Partial<AppSettings>): AppSettings {
  return { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {}, ...partial };
}

function range(count: number, prefix = 'plugin-'): string[] {
  return Array.from({ length: count }, (_, index) => prefix + index);
}

describe('应用设置校验', () => {
  it('未超过上限时没有校验错误', () => {
    expect(validateAppSettings(settings({}))).toEqual([]);
    expect(
      validateAppSettings(
        settings({
          pinnedPluginIds: range(MAX_APP_SETTINGS_PINNED),
          groups: [{ name: '运维', pluginIds: range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP) }],
          ungroupedPluginIds: range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP, 'other-'),
          aliases: Object.fromEntries(range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP).map((id) => [id, 'alias'])),
        }),
      ),
    ).toEqual([]);
  });

  it('分组数量与名称按宿主上限校验', () => {
    const groups = Array.from({ length: MAX_APP_SETTINGS_GROUPS + 1 }, (_, index) => ({
      name: 'g' + index,
      pluginIds: ['p' + index],
    }));
    expect(validateAppSettings(settings({ groups }))).toContain('tooManyGroups');
    expect(validateAppSettings(settings({ groups: [{ name: '   ', pluginIds: ['a'] }] }))).toContain(
      'groupNameRequired',
    );
    expect(
      validateAppSettings(
        settings({ groups: [{ name: 'x'.repeat(MAX_APP_SETTINGS_GROUP_NAME_LENGTH + 1), pluginIds: ['a'] }] }),
      ),
    ).toContain('groupNameTooLong');
  });

  it('置顶、分组内与未归组的插件数量计入去重结果', () => {
    expect(validateAppSettings(settings({ pinnedPluginIds: [...range(MAX_APP_SETTINGS_PINNED), 'plugin-0'] }))).toEqual(
      [],
    );
    expect(validateAppSettings(settings({ pinnedPluginIds: range(MAX_APP_SETTINGS_PINNED + 1) }))).toContain(
      'tooManyPinned',
    );
    expect(
      validateAppSettings(
        settings({ groups: [{ name: '运维', pluginIds: range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP + 1) }] }),
      ),
    ).toContain('tooManyPluginsInGroup');
    expect(
      validateAppSettings(settings({ ungroupedPluginIds: range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP + 1) })),
    ).toContain('tooManyUngrouped');
  });

  it('别名按去空白后的有效条目与长度校验', () => {
    const overLong = 'x'.repeat(MAX_APP_SETTINGS_ALIAS_LENGTH + 1);
    expect(validateAppSettings(settings({ aliases: { a: ' ' + overLong } }))).toContain('aliasTooLong');
    expect(
      validateAppSettings(settings({ aliases: { a: 'x'.repeat(MAX_APP_SETTINGS_ALIAS_LENGTH), b: ' ' } })),
    ).toEqual([]);
    const aliases = Object.fromEntries(range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP + 1).map((id) => [id, '别名']));
    expect(validateAppSettings(settings({ aliases }))).toContain('tooManyAliases');
  });

  it('空分组与跨分组重复插件不干扰计数', () => {
    expect(
      validateAppSettings(
        settings({
          groups: [
            { name: '运维', pluginIds: range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP) },
            { name: '文档', pluginIds: range(MAX_APP_SETTINGS_PLUGINS_PER_GROUP) },
          ],
        }),
      ),
    ).toEqual([]);
  });
});
