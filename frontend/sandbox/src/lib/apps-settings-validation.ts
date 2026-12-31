import type { AppSettings } from '@/lib/api/schemas';

/** 分组数上限 */
export const MAX_APP_SETTINGS_GROUPS = 50;

/** 分组名最大字符数 */
export const MAX_APP_SETTINGS_GROUP_NAME_LENGTH = 64;

/** 别名最大字符数 */
export const MAX_APP_SETTINGS_ALIAS_LENGTH = 64;

/** 单个分组与未归组的最大插件数 */
export const MAX_APP_SETTINGS_PLUGINS_PER_GROUP = 500;

/** 置顶插件数上限 */
export const MAX_APP_SETTINGS_PINNED = 500;

/** 应用设置校验错误键 */
export type AppSettingsIssueKey =
  | 'tooManyPinned'
  | 'tooManyGroups'
  | 'groupNameRequired'
  | 'groupNameTooLong'
  | 'tooManyPluginsInGroup'
  | 'tooManyUngrouped'
  | 'tooManyAliases'
  | 'aliasTooLong';

/** 去重并丢掉空白标识 */
function distinctIds(values: readonly string[]): string[] {
  const seen = new Set<string>();
  const result: string[] = [];
  for (const value of values) {
    if (value.trim().length === 0 || seen.has(value)) continue;
    seen.add(value);
    result.push(value);
  }
  return result;
}

/** 校验将要提交的应用设置 */
export function validateAppSettings(settings: AppSettings): AppSettingsIssueKey[] {
  const issues = new Set<AppSettingsIssueKey>();

  if (distinctIds(settings.pinnedPluginIds).length > MAX_APP_SETTINGS_PINNED) {
    issues.add('tooManyPinned');
  }

  if (settings.groups.length > MAX_APP_SETTINGS_GROUPS) issues.add('tooManyGroups');

  const assigned = new Set<string>();
  for (const group of settings.groups) {
    const name = group.name.trim();
    if (name.length === 0) issues.add('groupNameRequired');
    else if (name.length > MAX_APP_SETTINGS_GROUP_NAME_LENGTH) issues.add('groupNameTooLong');
    const pluginIds = distinctIds(group.pluginIds).filter((id) => !assigned.has(id));
    for (const id of pluginIds) assigned.add(id);
    if (pluginIds.length > MAX_APP_SETTINGS_PLUGINS_PER_GROUP) issues.add('tooManyPluginsInGroup');
  }

  const ungrouped = distinctIds(settings.ungroupedPluginIds).filter((id) => !assigned.has(id));
  if (ungrouped.length > MAX_APP_SETTINGS_PLUGINS_PER_GROUP) issues.add('tooManyUngrouped');

  let aliasCount = 0;
  const aliasKeys = new Set<string>();
  for (const [rawKey, rawValue] of Object.entries(settings.aliases)) {
    const key = rawKey.trim();
    const value = rawValue.trim();
    if (key.length === 0 || value.length === 0) continue;
    if (value.length > MAX_APP_SETTINGS_ALIAS_LENGTH) issues.add('aliasTooLong');
    if (aliasKeys.has(key)) continue;
    aliasKeys.add(key);
    aliasCount += 1;
    if (aliasCount > MAX_APP_SETTINGS_PLUGINS_PER_GROUP) issues.add('tooManyAliases');
  }

  return [...issues];
}
